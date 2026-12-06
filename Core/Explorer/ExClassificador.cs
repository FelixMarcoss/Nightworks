#nullable disable
using System.Text;

namespace ModMenuTool.Explorer;

/// <summary>Classifica cada tipo em um dominio funcional (porta das regras da analise).</summary>
public static class Classificador
{
    private sealed class Resultado
    {
        public string Dominio = "OUTRO";
        public string Sub = "";
        public double Valor;
        public string Conf = "";
        public string Why = "";
    }

    public static void Classificar(Dados dados, Taxonomia tx, IProgress<string> progresso = null)
    {
        var res = new Dictionary<int, Resultado>(dados.Tipos.Count);

        // -------- passe 1: overrides + regras
        int n = 0;
        foreach (var t in dados.Tipos)
        {
            if (!t.Jogo) continue;
            if ((++n & 0x1FFF) == 0) progresso?.Report($"Classificando... {n:N0} tipos");

            if (tx.OverridePorNome.TryGetValue(t.Nome, out var ov))
            {
                res[t.Id] = new Resultado { Dominio = ov.Dominio, Sub = ov.Sub, Valor = 999, Conf = "alta", Why = "manual: " + ov.Nota };
                continue;
            }
            res[t.Id] = Pontuar(t, tx, null);
        }

        // -------- aprende base -> dominio dominante
        var baseDom = new Dictionary<string, (string dom, int cnt, int tot)>();
        var agg = new Dictionary<string, Dictionary<string, int>>();
        foreach (var t in dados.Tipos)
        {
            if (!res.TryGetValue(t.Id, out var r) || t.Kind == "enum") continue;
            var b = t.BaseSimples;
            if (string.IsNullOrEmpty(b) || b is "MonoBehaviour" or "ScriptableObject" or "object" or "ValueType") continue;
            if (!agg.TryGetValue(b, out var c)) agg[b] = c = new Dictionary<string, int>();
            c.TryGetValue(r.Dominio, out int v);
            c[r.Dominio] = v + 1;
        }
        foreach (var (b, c) in agg)
        {
            var melhor = c.OrderByDescending(kv => kv.Value).First();
            baseDom[b] = (melhor.Key, melhor.Value, c.Values.Sum());
        }

        // -------- passe 2: reclassifica o que ficou sem sinal
        foreach (var t in dados.Tipos)
        {
            if (!t.Jogo) continue;
            if (tx.OverridePorNome.ContainsKey(t.Nome)) continue;
            if (res[t.Id].Dominio == "OUTRO")
                res[t.Id] = Pontuar(t, tx, baseDom);
        }

        // -------- passe 3: herda do tipo externo (aninhados / gerados)
        var porNome = new Dictionary<string, List<Tipo>>();
        foreach (var t in dados.Tipos)
        {
            if (!porNome.TryGetValue(t.Nome, out var l)) porNome[t.Nome] = l = new List<Tipo>();
            l.Add(t);
        }

        for (int volta = 0; volta < 8; volta++)
        {
            bool mudou = false;
            foreach (var t in dados.Tipos)
            {
                if (!t.Jogo) continue;
                int dot = t.Nome.LastIndexOf('.');
                if (dot <= 0) continue;
                var pai = t.Nome[..dot];
                if (!porNome.TryGetValue(pai, out var cands)) continue;

                var lista = cands.Where(c => c.Image == t.Image).ToList();
                if (lista.Count == 0) continue;
                bool filhoEnum = t.Kind == "enum";
                lista.Sort((a, b) =>
                {
                    int c = ((a.Kind == "enum") && !filhoEnum ? 1 : 0).CompareTo((b.Kind == "enum") && !filhoEnum ? 1 : 0);
                    if (c != 0) return c;
                    c = (a.Tdi > t.Tdi ? 1 : 0).CompareTo(b.Tdi > t.Tdi ? 1 : 0);
                    if (c != 0) return c;
                    return Math.Abs(a.Tdi - t.Tdi).CompareTo(Math.Abs(b.Tdi - t.Tdi));
                });
                var paiTipo = lista[0];
                if (!res.TryGetValue(paiTipo.Id, out var rp)) continue;
                var cur = res[t.Id];
                bool herda = (cur.Dominio == "OUTRO" && rp.Dominio != "OUTRO") ||
                             ((cur.Conf is "baixa" or "") && (rp.Conf is "alta" or "media"));
                if (!herda) continue;
                res[t.Id] = new Resultado
                {
                    Dominio = rp.Dominio,
                    Sub = rp.Sub,
                    Valor = rp.Valor * 0.5,
                    Conf = "media",
                    Why = "herda de " + pai,
                };
                mudou = true;
            }
            if (!mudou) break;
        }

        // -------- passe 4: logica de feature (*Function, *Define...)
        foreach (var t in dados.Tipos)
        {
            if (!t.Jogo) continue;
            var r = res[t.Id];
            if (r.Dominio is not ("CENA" or "UTIL" or "OUTRO" or "DADOS")) continue;
            if (!TerminaComLogica(t.Nome)) continue;
            var fd = DominioDaFeature(t.Nome, tx);
            if (fd == null) continue;
            res[t.Id] = new Resultado { Dominio = fd, Sub = "Logica da feature", Valor = 100, Conf = "media", Why = "prefixo de feature" };
        }

        // -------- passe 5: evidencia nos membros
        foreach (var t in dados.Tipos)
        {
            if (!t.Jogo) continue;
            var r = res[t.Id];
            if (r.Dominio != "OUTRO") continue;
            if (!dados.MembrosPorTipo.TryGetValue(t.Id, out var mems)) continue;

            var blob = string.Join(" ", mems.Take(300).Select(m => m.Sig));
            if (blob.Length == 0) continue;

            var sc = new Dictionary<string, int>();
            foreach (var (dom, kws) in tx.Evidencia)
                foreach (var kw in kws)
                    if (blob.Contains(kw, StringComparison.Ordinal))
                    {
                        sc.TryGetValue(dom, out int v);
                        sc[dom] = v + 1;
                    }
            if (sc.Count == 0) continue;
            var ord = sc.OrderByDescending(kv => kv.Value).ToList();
            if (ord[0].Value >= 2 && (ord.Count == 1 || ord[0].Value > ord[1].Value))
                res[t.Id] = new Resultado { Dominio = ord[0].Key, Sub = "Evidencia em membros", Valor = ord[0].Value, Conf = "baixa", Why = "tipos usados nos membros" };
        }

        // -------- grava dominios, subdominios canonicos e tags
        foreach (var t in dados.Tipos)
        {
            if (!res.TryGetValue(t.Id, out var r)) continue;
            t.Dominio = r.Dominio;
            t.Sub = tx.Canonizar(r.Dominio, t.Nome, t.BaseSimples);
            t.Conf = r.Conf;
            t.Why = r.Why.Length > 160 ? r.Why[..160] : r.Why;

            var tags = new List<string>();
            foreach (var tg in tx.Tags)
                if (tg.Compilado.IsMatch(t.Nome)) tags.Add(tg.Tag);
            t.Tags = string.Join("|", tags);
        }
    }

    private static bool TerminaComLogica(string nome)
        => nome.EndsWith("Function") || nome.EndsWith("Define") || nome.EndsWith("Definition") ||
           nome.EndsWith("Constants") || nome.EndsWith("Util") || nome.EndsWith("Utility") ||
           nome.EndsWith("Helper") || nome.EndsWith("Extension");

    private static string DominioDaFeature(string nome, Taxonomia tx)
    {
        foreach (var par in tx.FeaturePrefix)
            if (par.Count >= 2 && nome.StartsWith(par[0], StringComparison.Ordinal))
                return par[1];
        return null;
    }

    private static Resultado Pontuar(Tipo t, Taxonomia tx, Dictionary<string, (string dom, int cnt, int tot)> baseDom)
    {
        var s = new Dictionary<string, double>();
        var why = new Dictionary<string, List<string>>();

        void Add(string dom, double peso, string motivo)
        {
            s.TryGetValue(dom, out double v);
            s[dom] = v + peso;
            if (!why.TryGetValue(dom, out var l)) why[dom] = l = new List<string>();
            if (l.Count < 4 && !l.Contains(motivo)) l.Add(motivo);
        }

        foreach (var r in tx.Regras)
        {
            bool hit = r.Tipo switch
            {
                "ns_prefix" => t.Ns == r.Valor || t.Ns.StartsWith(r.Valor + ".", StringComparison.Ordinal),
                "base" => t.Base == r.Valor,
                "name_suffix" => t.Nome.EndsWith(r.Valor, StringComparison.Ordinal) && t.Nome.Length > r.Valor.Length,
                "name_prefix" => t.Nome.StartsWith(r.Valor, StringComparison.Ordinal) && t.Nome.Length > r.Valor.Length,
                "name_re" => r.Regex != null && r.Regex.IsMatch(t.Nome),
                _ => false,
            };
            if (hit) Add(r.Dominio, r.Peso, string.IsNullOrEmpty(r.Nota) ? r.Sub : r.Nota);
        }

        if (s.Count == 0) return new Resultado { Dominio = "OUTRO", Sub = "Sem sinal", Valor = 0, Conf = "", Why = "nenhuma regra casou" };

        var ordenado = s.OrderByDescending(kv => kv.Value).ToList();
        var (dom, val) = (ordenado[0].Key, ordenado[0].Value);
        double segundo = ordenado.Count > 1 ? ordenado[1].Value : 0;
        double margem = val - segundo;
        string conf = (margem >= 30 || val >= 150) ? "alta" : (margem >= 12 ? "media" : "baixa");

        string motivos = string.Join("; ", why[dom]);
        if (motivos.Length > 160) motivos = motivos[..160];

        return new Resultado { Dominio = dom, Sub = "", Valor = val, Conf = conf, Why = motivos };
    }
}
