#nullable disable
using System.Text;
using System.Text.RegularExpressions;

using ModMenuTool.Core;
namespace ModMenuTool.Explorer;

/// <summary>Le o dump.cs (formato Il2CppDumper) e monta tipos + membros.</summary>
public static class ExParser
{
    private static readonly Regex ReImage = new(@"^// Image (\d+): (.+?) - (\d+)\s*$", RegexOptions.Compiled);
    private static readonly Regex ReRva = new(@"^\s*//\s*RVA: (0x[0-9A-Fa-f]+|-1)\s+Offset:", RegexOptions.Compiled);
    private static readonly Regex ReCampo = new(@";(\s*//\s*0x[0-9A-Fa-f]+)?\s*$", RegexOptions.Compiled);
    private static readonly Regex ReKind = new(@"\b(class|struct|enum|interface|delegate)\b", RegexOptions.Compiled);

    public sealed class Imagem
    {
        public int Idx;
        public string Nome = "";
        public int Start;
    }

    public static List<Imagem> LerImagens(string path, int maxLinhas = 400)
    {
        var lista = new List<Imagem>();
        int n = 0;
        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("// Image "))
            {
                var m = ReImage.Match(line);
                if (m.Success)
                    lista.Add(new Imagem { Idx = int.Parse(m.Groups[1].Value), Nome = m.Groups[2].Value, Start = int.Parse(m.Groups[3].Value) });
            }
            else if (line.Length > 0 && line[0] != '/' && !line.StartsWith("//"))
            {
                break;
            }
            if (++n > maxLinhas) break;
        }
        return lista;
    }

    public static Dados Parse(string path, IProgress<string> progresso = null, CancellationToken ct = default)
    {
        var dados = new Dados { DumpPath = path };
        var imagens = LerImagens(path);

        string ns = null;
        var hist = new string[24];
        int histN = 0;
        long linha = 0;
        bool dentro = false;
        Tipo atual = null;
        var membrosTmp = new List<Membro>();

        void Finalizar(long fim)
        {
            if (atual == null) return;
            atual.End = (int)fim;
            atual.TotalLines = atual.End - atual.Start + 1;
            foreach (var m in membrosTmp) dados.Membros.Add(m);
            membrosTmp.Clear();
            dados.Tipos.Add(atual);
            atual = null;
            dentro = false;
        }

        foreach (var line in File.ReadLines(path))
        {
            linha++;
            if ((linha & 0x3FFFF) == 0) progresso?.Report(L.S($"Lendo dump.cs... {linha / 1000:N0} mil linhas", $"Reading dump.cs... {linha / 1000:N0} thousand lines"));

            if (line.StartsWith("// Image ")) continue;

            if (line.StartsWith("// Namespace: "))
            {
                // seguranca: se um bloco nao fechou, encerra antes de comecar outro tipo
                if (dentro) Finalizar(linha - 1);
                ns = line.Substring("// Namespace: ".Length);
                Push(hist, ref histN, line);
                continue;
            }

            if (!dentro)
            {
                int p = line.LastIndexOf("// TypeDefIndex:", StringComparison.Ordinal);
                if (p >= 0 && ns != null && int.TryParse(line.AsSpan(p + 16).Trim(), out int tdi))
                {
                    var decl = LimparDecl(line[..p]);
                    var (kind, nome, baseT, ifaces) = Cabecalho(decl);
                    // volta por atributos e pela linha de namespace
                    int start = (int)linha;
                    int k = histN - 1;
                    while (k >= 0 && hist[k] != null && hist[k].StartsWith('[')) { start--; k--; }
                    if (k >= 0 && hist[k] != null && hist[k].StartsWith("// Namespace:")) start--;

                    atual = new Tipo
                    {
                        Id = dados.Tipos.Count + 1,
                        Tdi = tdi,
                        Ns = ns ?? "",
                        Kind = kind,
                        Nome = nome,
                        Base = baseT,
                        Ifaces = ifaces,
                        Start = start,
                        End = 0,
                        Gerado = PareceGerado(nome),
                        Aninhada = nome.Contains('.'),
                    };
                    dentro = true;
                    membrosTmp.Clear();
                }
            }
            else
            {
                if (line.Length > 0 && line[0] == '}')
                {
                    Finalizar(linha);
                }
                else if (line.Length >= 2 && line[0] == '{' && line[1] == '}')
                {
                    // corpo vazio inline: "{}" (ex.: class <Module>)
                    Finalizar(linha);
                }
                else if (line.Length > 1 && line[0] == '\t' && line[1] != '\t')
                {
                    var m = MembroDeLinha(line, atual.Id, (int)linha, hist, histN);
                    if (m != null)
                    {
                        membrosTmp.Add(m);
                        if (m.Kind == "field") atual.NFields++;
                        else if (m.Kind == "property") atual.NProps++;
                        else atual.NMethods++;
                    }
                }
            }

            Push(hist, ref histN, line);
        }
        if (dentro) Finalizar(linha);

        // atribui a imagem pelo TypeDefIndex
        for (int i = 0; i < dados.Tipos.Count; i++)
        {
            var t = dados.Tipos[i];
            string img = "";
            foreach (var im in imagens)
                if (t.Tdi >= im.Start) img = im.Nome;
            t.Image = img;
        }

        // assembly do jogo = Assembly-CSharp*.dll; se nao existir, a imagem 0 (convencao do Unity)
        bool temAsm = imagens.Any(i => i.Nome.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase));
        string alvo0 = imagens.Count > 0 ? imagens[0].Nome : "";
        foreach (var t in dados.Tipos)
            t.Jogo = temAsm ? t.Image.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase) : t.Image == alvo0;

        dados.Indexar();
        return dados;
    }

    private static void Push(string[] hist, ref int n, string line)
    {
        if (n < hist.Length)
        {
            hist[n] = line;
            n++;
        }
        else
        {
            Array.Copy(hist, 1, hist, 0, hist.Length - 1);
            hist[^1] = line;
        }
    }

    private static string LimparDecl(string decl)
    {
        decl = decl.Trim();
        while (decl.StartsWith('[') && decl.Contains(']'))
            decl = decl[(decl.IndexOf(']') + 1)..].Trim();
        return decl;
    }

    private static (string kind, string nome, string baseT, string ifaces) Cabecalho(string decl)
    {
        var m = ReKind.Match(decl);
        if (!m.Success) return ("", "", "", "");

        string kind = m.Groups[1].Value;
        string rest = decl[(m.Index + m.Length)..].Trim();

        var sb = new StringBuilder();
        int depth = 0;
        foreach (char ch in rest)
        {
            if (ch == '<') depth++;
            else if (ch == '>') depth--;
            if (depth == 0 && (char.IsWhiteSpace(ch) || ch == ':')) break;
            sb.Append(ch);
        }
        string nome = sb.ToString().Trim();

        string baseT = "", ifaces = "";
        int colon = rest.IndexOf(':');
        if (colon >= 0)
        {
            var resto = rest[(colon + 1)..];
            var partes = resto.Split(',');
            if (partes.Length > 0)
            {
                baseT = partes[0].Trim();
                if (baseT.StartsWith("where") || baseT.Length == 0) baseT = "";
                if (partes.Length > 1)
                    ifaces = string.Join(", ", partes.Skip(1).Select(x => x.Trim()));
            }
        }
        return (kind, nome, baseT, ifaces);
    }

    public static bool PareceGerado(string nome)
    {
        if (string.IsNullOrEmpty(nome)) return false;
        if (nome[0] == '<') return true;
        if (nome.Contains("<>c")) return true;
        if (Regex.IsMatch(nome, @"\.<[A-Za-z_0-9]+>d__")) return true;
        if (Regex.IsMatch(nome, @"^<>f__")) return true;
        return false;
    }

    private static Membro MembroDeLinha(string line, int tipoId, int linha, string[] hist, int histN)
    {
        string body = line.TrimStart('\t');
        if (body.Length == 0) return null;
        if (body.StartsWith("//") || body.StartsWith("/*") || body.StartsWith("|") ||
            body.StartsWith("[") || body.StartsWith("*") || body.StartsWith("*/"))
            return null;

        string kind;
        string nome;

        if (body.EndsWith("{ }") || (body.EndsWith(';') && body.Contains('(') && !body.Contains('=')))
        {
            // metodo concreto "... { }" ou abstrato/de interface "... ;" (sem corpo)
            kind = "method";
            int p = body.IndexOf('(');
            string cab = p > 0 ? body[..p] : body;
            nome = UltimoToken(cab);
        }
        else if (ReCampo.IsMatch(body))
        {
            // campo: "private int x; // 0x30" (o offset vem depois do ';')  |  const: "X = 0;"
            kind = "field";
            int p = body.IndexOf(';');
            string cab = p > 0 ? body[..p] : body;
            int eq = cab.IndexOf(" = ", StringComparison.Ordinal);
            nome = UltimoToken(eq > 0 ? cab[..eq] : cab);
        }
        else if (body.Contains('{') && body.Contains('}'))
        {
            kind = "property";
            int p = body.IndexOf('{');
            nome = UltimoToken(body[..p].TrimEnd());
        }
        else return null;

        string rva = "";
        if (kind == "method" && histN > 0)
        {
            var prev = hist[histN - 1];
            if (prev != null)
            {
                var m = ReRva.Match(prev);
                if (m.Success) rva = m.Groups[1].Value;
            }
        }

        return new Membro
        {
            TipoId = tipoId,
            Kind = kind,
            Nome = nome,
            Sig = body,
            Rva = rva,
            Line = linha,
            Papel = kind == "method" ? Papeis.De(nome, body) : (kind == "field" ? "campo" : "propriedade"),
        };
    }

    private static string UltimoToken(string s)
    {
        int i = s.LastIndexOfAny(new[] { ' ', '\t' });
        return (i >= 0 ? s[(i + 1)..] : s).Trim();
    }

    /// <summary>Extrai o bloco de codigo de um tipo direto do dump.</summary>
    public static string ExtrairCodigo(string dumpPath, Tipo t)
        => string.Join(Environment.NewLine, File.ReadLines(dumpPath).Skip(t.Start - 1).Take(t.End - t.Start + 1));

    /// <summary>Extrai varios blocos em uma unica passada (ordenado por linha).</summary>
    public static string ExtrairCodigo(string dumpPath, IEnumerable<Tipo> tipos)
    {
        var alvo = tipos.Where(t => t.Start > 0 && t.End >= t.Start)
                        .OrderBy(t => t.Start).ToList();
        if (alvo.Count == 0) return "";

        var sb = new StringBuilder();
        int idx = 0;
        long linha = 0;
        foreach (var line in File.ReadLines(dumpPath))
        {
            linha++;
            while (idx < alvo.Count && linha > alvo[idx].End) idx++;
            if (idx >= alvo.Count) break;
            var t = alvo[idx];
            if (linha >= t.Start && linha <= t.End)
            {
                if (linha == t.Start)
                    sb.AppendLine().AppendLine($"// ===== {t.Nome}  ({t.Dominio} / {t.Sub})  linhas {t.Start}-{t.End} =====");
                sb.AppendLine(line);
            }
        }
        return sb.ToString();
    }
}
