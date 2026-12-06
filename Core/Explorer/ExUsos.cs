#nullable disable
namespace ModMenuTool.Explorer;

/// <summary>
/// "Quem usa este tipo": procura, nas ASSINATURAS do dump, onde um tipo aparece (campo, propriedade, parametro, retorno, heranca).
/// Limite: o dump so tem assinaturas. Isto mostra quem GUARDA ou RECEBE o tipo; quem CHAMA um metodo so aparece no codigo nativo (libil2cpp.so).
/// </summary>
public static class ExUsos
{
    public sealed record Uso(string Como, Tipo Classe, Membro Membro, bool Herda);

    private static bool IdChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>Nome a procurar: o nome completo do tipo, sem os argumentos genericos (Foo&lt;T&gt; vira Foo).</summary>
    public static string Agulha(Tipo t)
    {
        var n = t.Nome; int lt = n.IndexOf('<');
        return lt > 0 ? n[..lt] : n;
    }

    /// <summary>Posicao da 1a ocorrencia como palavra inteira (nao dentro de Outro.Nome nem de NomeMaior), ou -1.</summary>
    public static int Achar(string texto, string agulha, int de = 0)
    {
        int i = de;
        while ((i = texto.IndexOf(agulha, i, StringComparison.Ordinal)) >= 0)
        {
            bool antes = i == 0 || !(IdChar(texto[i - 1]) || texto[i - 1] == '.');
            int fim = i + agulha.Length;
            bool depois = fim >= texto.Length || !IdChar(texto[fim]);
            if (antes && depois) return i;
            i += 1;
        }
        return -1;
    }

    public static List<Uso> Buscar(Dados d, Tipo t, CancellationToken ct = default)
    {
        var agulha = Agulha(t);
        var res = new List<Uso>();

        // heranca / interfaces
        foreach (var o in d.Tipos)
        {
            if (o.Id == t.Id) continue;
            bool naBase = o.Base.Length > 0 && Achar(o.Base, agulha) >= 0;
            bool nasIfaces = o.Ifaces.Length > 0 && Achar(o.Ifaces, agulha) >= 0;
            if (naBase || nasIfaces) res.Add(new Uso(naBase ? "herda de" : "implementa", o, null, true));
        }

        int n = 0;
        foreach (var m in d.Membros)
        {
            if ((++n & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
            if (m.TipoId == t.Id) continue;                      // o proprio tipo (constantes do enum etc.)
            var sig = m.Sig;
            if (sig.IndexOf(agulha, StringComparison.Ordinal) < 0) continue;
            int paren = m.Kind == "method" ? sig.IndexOf('(') : -1;
            int p = Achar(sig, agulha);
            if (p < 0) continue;

            string como;
            if (m.Kind == "field") como = "campo";
            else if (m.Kind == "property") como = "propriedade";
            else
            {
                bool nosArgs = false, noRetorno = false;
                for (int q = p; q >= 0; q = Achar(sig, agulha, q + 1))
                {
                    if (paren >= 0 && q > paren) nosArgs = true; else noRetorno = true;
                }
                como = nosArgs && noRetorno ? "retorno + parâmetro" : nosArgs ? "parâmetro" : "retorno";
            }
            if (!d.PorId.TryGetValue(m.TipoId, out var dono)) continue;
            res.Add(new Uso(como, dono, m, false));
        }
        return res;
    }
}
