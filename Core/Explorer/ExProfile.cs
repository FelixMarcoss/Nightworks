#nullable disable
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using ModMenuTool.Core;
namespace ModMenuTool.Explorer;

/// <summary>
/// "IA uma vez por jogo": monta um perfil compacto do dump (para colar num chat de IA) e importa de volta as regras que a IA devolver.
/// O motor continua deterministico/offline; a IA so produz DADOS (regras.json), e o usuario revisa antes de importar.
/// </summary>
public static class ExProfile
{
    private static readonly Regex ReTok = new(@"[A-Z][a-z0-9]+|[A-Z]+(?![a-z])|[a-z0-9]+", RegexOptions.Compiled);
    public static readonly string[] TiposRegra = { "name_prefix", "name_suffix", "name_re", "ns_prefix", "base" };

    public static IEnumerable<string> Tokens(string nome)
    {
        var raiz = nome.Split('.')[0];
        int lt = raiz.IndexOf('<'); if (lt > 0) raiz = raiz[..lt];
        return ReTok.Matches(raiz).Select(m => m.Value).Where(t => t.Length >= 2).Distinct();
    }

    /// <summary>Cobertura: quantos % dos tipos do jogo contem ao menos uma das N palavras mais comuns.</summary>
    public static (int Distintas, Dictionary<int, double> Cobertura) Vocabulario(Dados d, params int[] ns)
    {
        var jogo = d.Tipos.Where(t => t.Jogo && !t.Gerado).ToList();
        var cont = new Dictionary<string, int>();
        foreach (var t in jogo) foreach (var k in Tokens(t.Nome)) cont[k] = cont.GetValueOrDefault(k) + 1;
        var ord = cont.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList();
        var res = new Dictionary<int, double>();
        foreach (var n in ns)
        {
            var set = ord.Take(n).ToHashSet();
            res[n] = jogo.Count == 0 ? 0 : jogo.Count(t => Tokens(t.Nome).Any(set.Contains)) / (double)jogo.Count;
        }
        return (cont.Count, res);
    }

    public static string Montar(Dados d, Taxonomia tx, string jogo, int topTokens = 250, int amostra = 120)
    {
        var jg = d.Tipos.Where(t => t.Jogo && !t.Gerado).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(L.S($"# Perfil do dump — {jogo}", $"# Dump profile — {jogo}"));
        sb.AppendLine();
        sb.AppendLine(L.S("Você é um engenheiro reverso de jogos Unity IL2CPP. Abaixo está um **resumo** do dump.cs de um jogo (só nomes: não há corpo de método).", "You are a reverse engineer of Unity IL2CPP games. Below is a **summary** of a game\'s dump.cs (names only: there are no method bodies)."));
        sb.AppendLine(L.S("Sua tarefa: devolver **regras de classificação por nome** para separar as classes do jogo em domínios funcionais.", "Your task: return **name-based classification rules** that split the game classes into functional domains."));
        sb.AppendLine(L.S("Não invente significado que os nomes não sustentam; na dúvida, use peso menor ou deixe de fora.", "Do not invent meaning the names do not support; when in doubt, use a lower weight or leave it out."));
        sb.AppendLine();
        sb.AppendLine(L.S($"Tipos do jogo: {jg.Count:N0} · métodos: {jg.Sum(t => t.NMethods):N0}", $"Game types: {jg.Count:N0} · methods: {jg.Sum(t => t.NMethods):N0}"));
        sb.AppendLine();

        sb.AppendLine(L.S("## Domínios permitidos (use estas chaves, exatamente)", "## Allowed domains (use these keys exactly)"));
        foreach (var dm in tx.Dominios.Where(x => x.Chave is not ("EXT" or "OUTRO")))
            sb.AppendLine(L.S($"- `{dm.Chave}` — {dm.Nome}: {dm.Desc}", $"- `{dm.Chave}` — {L.Domain(dm.Chave, dm.Nome)}"));
        sb.AppendLine();

        sb.AppendLine(L.S("## Namespaces mais usados (tipos)", "## Most used namespaces (types)"));
        foreach (var g in jg.Where(t => t.Ns.Length > 0).GroupBy(t => t.Ns).OrderByDescending(g => g.Count()).Take(25))
            sb.AppendLine($"- `{g.Key}` ({g.Count()})");
        sb.AppendLine();

        sb.AppendLine(L.S("## Classes-base mais usadas", "## Most used base classes"));
        foreach (var g in jg.Where(t => t.BaseSimples.Length > 0).GroupBy(t => t.BaseSimples).OrderByDescending(g => g.Count()).Take(30))
            sb.AppendLine($"- `{g.Key}` ({g.Count()})");
        sb.AppendLine();

        sb.AppendLine(L.S($"## As {topTokens} palavras mais frequentes nos nomes de classe", $"## The {topTokens} most frequent words in class names"));
        sb.AppendLine(L.S("formato: `palavra (nº de classes) → domínio hoje atribuído pelas regras atuais (% das classes com essa palavra)`", "format: `word (number of classes) → domain currently assigned by the rules (% of the classes with that word)`"));
        var porTok = new Dictionary<string, List<Tipo>>();
        foreach (var t in jg) foreach (var k in Tokens(t.Nome)) { if (!porTok.TryGetValue(k, out var l)) porTok[k] = l = new(); l.Add(t); }
        foreach (var kv in porTok.OrderByDescending(kv => kv.Value.Count).Take(topTokens))
        {
            var top = kv.Value.GroupBy(t => t.Dominio).OrderByDescending(g => g.Count()).First();
            sb.AppendLine($"- {kv.Key} ({kv.Value.Count}) → {top.Key} ({100.0 * top.Count() / kv.Value.Count:0}%)");
        }
        sb.AppendLine();

        sb.AppendLine(L.S($"## Classes que as regras atuais NÃO resolveram (amostra de {amostra}, maiores primeiro)", $"## Classes the current rules did NOT resolve (sample of {amostra}, largest first)"));
        sb.AppendLine(L.S("formato: `Classe : Base — alguns métodos`", "format: `Class : Base — a few methods`"));
        var sobras = jg.Where(t => t.Dominio == "OUTRO" || t.Conf is "" or "baixa").OrderByDescending(t => t.NMethods).Take(amostra);
        foreach (var t in sobras)
        {
            var ms = d.MembrosPorTipo.TryGetValue(t.Id, out var l)
                ? string.Join(", ", l.Where(m => m.Kind == "method" && !m.Nome.StartsWith('.') && !m.Nome.StartsWith("get_") && !m.Nome.StartsWith("set_")).Take(5).Select(m => m.Nome))
                : "";
            sb.AppendLine($"- {t.Nome} : {(t.Base.Length > 0 ? t.BaseSimples : "-")} — {ms}");
        }
        sb.AppendLine();

        sb.AppendLine(L.S("## Formato da resposta (SOMENTE um bloco JSON, sem texto fora dele)", "## Reply format (ONLY a JSON block, no text outside it)"));
        sb.AppendLine("```json");
        sb.AppendLine("{");
        sb.AppendLine("  \"regras\": [");
        sb.AppendLine("    {\"tipo\": \"name_prefix\", \"valor\": \"Battle\", \"peso\": 70, \"dominio\": \"BTL\", \"sub\": \"\", \"nota\": \"classes que começam com Battle\"}");
        sb.AppendLine("  ],");
        sb.AppendLine("  \"tags\": [ {\"tag\": \"GACHA\", \"regex\": \"Gacha|Gasha\"} ],");
        sb.AppendLine("  \"overrides\": [ {\"nome\": \"NomeExatoDaClasse\", \"dominio\": \"UTIL\", \"sub\": \"\", \"nota\": \"\"} ]");
        sb.AppendLine("}");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine(L.S("Regras: `tipo` ∈ name_prefix | name_suffix | name_re (regex .NET sobre o nome) | ns_prefix | base (nome exato da classe-base). `peso` 40–95 (95 = certeza alta). ", "Rules: `tipo` ∈ name_prefix | name_suffix | name_re (.NET regex over the name) | ns_prefix | base (exact base class name). `peso` 40–95 (95 = high certainty). Keep the JSON keys exactly as shown. "));
        sb.AppendLine(L.S("Priorize as **palavras mais frequentes** que ainda estão no domínio errado ou OUTRO, e cubra as sobras acima. Use `overrides` só para classes isoladas importantes.", "Prioritize the **most frequent words** still in the wrong domain or OUTRO, and cover the leftovers above. Use `overrides` only for important one-off classes."));
        return sb.ToString();
    }

    public sealed record ImportResult(int Regras, int Tags, int Overrides, List<string> Avisos);

    /// <summary>Valida o JSON devolvido pela IA e o ACRESCENTA ao regras.json do jogo (faz backup antes).</summary>
    public static ImportResult Importar(string resposta, ExWorkspace ws, Taxonomia tx, string slug)
    {
        int a = resposta.IndexOf('{'), b = resposta.LastIndexOf('}');
        if (a < 0 || b <= a) throw new InvalidDataException(L.S("não encontrei um bloco JSON na resposta", "I found no JSON block in the reply"));
        var novo = JsonNode.Parse(resposta[a..(b + 1)], documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject
                   ?? throw new InvalidDataException(L.S("JSON inválido", "invalid JSON"));

        ws.GarantirRegras(slug);
        var atual = JsonNode.Parse(File.ReadAllText(ws.Regras)) as JsonObject ?? throw new InvalidDataException(L.S("regras.json do jogo inválido", "the game\'s regras.json is invalid"));
        var avisos = new List<string>();

        bool DomOk(string d, string ctx)
        {
            if (!string.IsNullOrEmpty(d) && tx.PorChave.ContainsKey(d) && d is not ("EXT" or "OUTRO")) return true;
            avisos.Add(L.S($"{ctx}: domínio inexistente '{d}' (ignorado)", $"{ctx}: unknown domain '{d}' (skipped)")); return false;
        }
        string S(JsonNode n, string k) => n?[k]?.GetValue<string>()?.Trim() ?? "";

        var regras = atual["regras"] as JsonArray ?? (JsonArray)(atual["regras"] = new JsonArray());
        var existentes = regras.Select(r => $"{S(r, "tipo")}|{S(r, "valor")}|{S(r, "dominio")}").ToHashSet();
        int nr = 0;
        foreach (var r in (novo["regras"] as JsonArray) ?? new JsonArray())
        {
            string tipo = S(r, "tipo"), valor = S(r, "valor"), dom = S(r, "dominio");
            if (!TiposRegra.Contains(tipo)) { avisos.Add(L.S($"regra '{valor}': tipo inválido '{tipo}'", $"rule '{valor}': invalid type '{tipo}'")); continue; }
            if (valor.Length == 0 || valor.Length > 120) { avisos.Add(L.S("regra com valor vazio/longo demais", "rule with an empty or too long value")); continue; }
            if (!DomOk(dom, $"regra '{valor}'")) continue;
            if (tipo == "name_re")
            {
                try { _ = new Regex(valor, RegexOptions.None, TimeSpan.FromMilliseconds(200)); }
                catch (Exception ex) { avisos.Add(L.S($"regex inválida '{valor}': {ex.Message}", $"invalid regex '{valor}': {ex.Message}")); continue; }
            }
            double peso = 60; try { peso = r["peso"]?.GetValue<double>() ?? 60; } catch { }
            peso = Math.Clamp(peso, 30, 95);
            if (!existentes.Add($"{tipo}|{valor}|{dom}")) continue;
            regras.Add(new JsonObject { ["tipo"] = tipo, ["valor"] = valor, ["peso"] = peso, ["dominio"] = dom, ["sub"] = S(r, "sub"), ["nota"] = "IA: " + S(r, "nota") });
            if (++nr >= 3000) { avisos.Add(L.S("limite de 3000 regras atingido", "limit of 3000 rules reached")); break; }
        }

        var tags = atual["tags"] as JsonArray ?? (JsonArray)(atual["tags"] = new JsonArray());
        var tagsEx = tags.Select(t => S(t, "tag")).ToHashSet();
        int nt = 0;
        foreach (var t in (novo["tags"] as JsonArray) ?? new JsonArray())
        {
            string tag = S(t, "tag"), rx = S(t, "regex");
            if (tag.Length == 0 || rx.Length == 0 || tagsEx.Contains(tag)) continue;
            try { _ = new Regex(rx, RegexOptions.None, TimeSpan.FromMilliseconds(200)); } catch { avisos.Add($"tag '{tag}': regex inválida"); continue; }
            tags.Add(new JsonObject { ["tag"] = tag, ["regex"] = rx }); tagsEx.Add(tag); nt++;
        }

        var ovs = atual["overrides"] as JsonArray ?? (JsonArray)(atual["overrides"] = new JsonArray());
        var ovEx = ovs.Select(o => S(o, "nome")).ToHashSet();
        int no = 0;
        foreach (var o in (novo["overrides"] as JsonArray) ?? new JsonArray())
        {
            string nome = S(o, "nome"), dom = S(o, "dominio");
            if (nome.Length == 0 || ovEx.Contains(nome) || !DomOk(dom, $"override '{nome}'")) continue;
            ovs.Add(new JsonObject { ["nome"] = nome, ["dominio"] = dom, ["sub"] = S(o, "sub"), ["nota"] = "IA: " + S(o, "nota") }); ovEx.Add(nome); no++;
        }

        if (nr + nt + no == 0) throw new InvalidDataException("nenhuma regra válida na resposta" + (avisos.Count > 0 ? ": " + avisos[0] : ""));
        File.Copy(ws.Regras, ws.Regras + $".bak-{DateTime.Now:yyyyMMdd-HHmmss}", true);
        File.WriteAllText(ws.Regras, atual.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        return new ImportResult(nr, nt, no, avisos);
    }
}
