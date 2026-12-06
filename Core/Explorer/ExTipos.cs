#nullable disable
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ModMenuTool.Explorer;

/// <summary>
/// Navegacao entre tipos: acha, numa assinatura do dump, os nomes que sao tipos do proprio dump, e lista os subcampos de um
/// tipo (campos de instancia, inclusive herdados; ou os valores de um enum) com os offsets que o dump informa.
/// </summary>
public sealed class ExTipos
{
    /// <summary>Um nome de tipo dentro de um texto: posicao, tamanho e o tipo do dump a que ele se refere.</summary>
    public sealed record Ref(int Pos, int Len, Tipo Tipo, int Candidatos);

    /// <summary>Um subcampo. Offset nulo = o dump nao informa (tipo generico). Valor = so para constantes de enum.</summary>
    public sealed record Campo(Membro Membro, Tipo Declarado, int? Offset, string Valor);

    private static readonly ConditionalWeakTable<Dados, ExTipos> Cache = new();
    public static ExTipos De(Dados d) => Cache.GetValue(d, x => new ExTipos(x));

    private readonly Dados d;
    private readonly Dictionary<string, List<Tipo>> porNome = new(StringComparer.Ordinal);
    /// <summary>Alguns dumpers escrevem offsets de struct contando o cabecalho de objeto (0x10); outros nao. Decidido olhando o dump.</summary>
    public readonly int CabecalhoStruct;

    private ExTipos(Dados dados)
    {
        d = dados;
        foreach (var t in d.Tipos)
        {
            var k = Chave(t.Nome);
            if (!porNome.TryGetValue(k, out var l)) porNome[k] = l = new List<Tipo>(1);
            l.Add(t);
        }
        int comCabecalho = 0, sem = 0;
        foreach (var t in d.Tipos)
        {
            if (t.Kind != "struct" || EhGenerico(t.Nome)) continue;
            int min = int.MaxValue;
            foreach (var m in Membros(t))
                if (m.Kind == "field" && !EhEstatico(m.Sig) && OffsetDe(m.Sig) is { } o) min = Math.Min(min, o);
            if (min == int.MaxValue) continue;
            if (min >= 0x10) comCabecalho++; else sem++;
        }
        CabecalhoStruct = comCabecalho > sem ? 0x10 : 0;
    }

    private IEnumerable<Membro> Membros(Tipo t) => d.MembrosPorTipo.TryGetValue(t.Id, out var l) ? l : [];

    // ------------------------------------------------------------------ nomes
    /// <summary>"List&lt;int&gt;" e "List&lt;T&gt;" viram a mesma chave "List`1"; nomes gerados pelo compilador (&lt;&gt;c) ficam como estao.</summary>
    private static string Chave(string nome)
    {
        int lt = nome.IndexOf('<');
        if (lt <= 0 || nome[lt - 1] == '.' || !nome.EndsWith('>')) return nome;
        return nome[..lt] + "`" + Aridade(nome, lt);
    }

    private static int Aridade(string s, int abre)
    {
        int prof = 0, n = 1;
        for (int i = abre; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '<') prof++;
            else if (c == '>') { if (--prof == 0) break; }
            else if (c == ',' && prof == 1) n++;
        }
        return n;
    }

    private static bool EhGenerico(string nome) => Chave(nome) != nome;

    /// <summary>Escolhe o tipo certo quando o mesmo nome existe em varios namespaces: mesmo namespace, depois o jogo, depois o primeiro.</summary>
    private Tipo Escolher(string chave, Tipo dono, out int candidatos)
    {
        candidatos = 0;
        if (!porNome.TryGetValue(chave, out var l)) return null;
        candidatos = l.Count;
        if (l.Count == 1) return l[0];
        return l.FirstOrDefault(t => dono != null && t.Ns == dono.Ns && t.Image == dono.Image)
            ?? l.FirstOrDefault(t => dono != null && t.Ns == dono.Ns)
            ?? l.FirstOrDefault(t => t.Jogo) ?? l[0];
    }

    // ------------------------------------------------------------------ referencias num texto
    private static readonly Regex Nome = new(@"(?<![\w.])[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*", RegexOptions.Compiled);

    private static readonly HashSet<string> Palavras = new(StringComparer.Ordinal)
    {
        "public", "private", "protected", "internal", "static", "virtual", "override", "abstract", "sealed", "readonly", "const", "extern",
        "new", "unsafe", "class", "struct", "enum", "interface", "delegate", "ref", "out", "in", "params", "this", "volatile", "event",
        "void", "int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte", "float", "double", "bool", "char", "string",
        "object", "decimal", "get", "set", "add", "remove", "where", "true", "false", "null",
    };

    /// <summary>Todos os nomes de tipo (do dump) citados numa assinatura ou linha de codigo. Nomes de membros e parametros nao contam.</summary>
    public List<Ref> Referencias(string texto, Tipo dono)
    {
        var res = new List<Ref>();
        if (string.IsNullOrEmpty(texto)) return res;
        int fim = texto.IndexOf("//", StringComparison.Ordinal);
        if (fim < 0) fim = texto.Length;
        var codigo = texto[..fim];
        if (codigo.TrimStart().StartsWith('[')) return res;          // atributos

        foreach (Match m in Nome.Matches(codigo))
        {
            if (Palavras.Contains(m.Value)) continue;
            int depois = m.Index + m.Length;
            bool generico = depois < codigo.Length && codigo[depois] == '<';
            int j = depois;
            while (j < codigo.Length && codigo[j] == ' ') j++;
            char prox = j < codigo.Length ? codigo[j] : '\0';

            // um nome seguido de ; ( { = , ) e o nome de um membro/parametro, salvo dentro de <...> ou na lista de bases
            if (!generico)
            {
                bool dentroDeGenerico = Profundidade(codigo, m.Index) > 0;
                bool listaDeBases = ListaDeBases(codigo, m.Index);
                if (!dentroDeGenerico && !listaDeBases && prox is ';' or '(' or '{' or '=' or ',' or ')' or '\0') continue;
            }

            var chave = generico ? m.Value + "`" + Aridade(codigo, depois) : m.Value;
            var t = Escolher(chave, dono, out var n);
            if (t != null) res.Add(new Ref(m.Index, m.Length, t, n));
        }
        return res;
    }

    private static int Profundidade(string s, int ate)
    {
        int p = 0;
        for (int i = 0; i < ate; i++) { if (s[i] == '<') p++; else if (s[i] == '>' && p > 0) p--; }
        return p;
    }

    private static bool ListaDeBases(string s, int ate)
    {
        int doisPontos = s.IndexOf(" : ", StringComparison.Ordinal);
        return doisPontos >= 0 && ate > doisPontos && Regex.IsMatch(s[..doisPontos], @"\b(class|struct|interface|enum)\b");
    }

    /// <summary>O nome de tipo que esta na posicao <paramref name="indice"/> do texto (o que foi clicado), ou nulo.</summary>
    public Ref ReferenciaEm(string texto, int indice, Tipo dono)
        => Referencias(texto, dono).FirstOrDefault(r => indice >= r.Pos && indice < r.Pos + r.Len);

    // ------------------------------------------------------------------ campos
    private static readonly Regex Modificadores = new(@"^(?:(?:public|private|protected|internal|static|readonly|const|volatile|new|virtual|override|abstract|sealed|extern|unsafe|event)\s+)+", RegexOptions.Compiled);

    /// <summary>O texto do tipo de um campo ou propriedade ("private List&lt;int&gt; x; // 0x10" devolve "List&lt;int&gt;").</summary>
    public static string TextoDoTipo(Membro m)
    {
        if (m.Kind is not ("field" or "property")) return "";
        var s = m.Sig;
        int c = s.IndexOf("//", StringComparison.Ordinal);
        if (c >= 0) s = s[..c];
        int corte = s.IndexOf(m.Kind == "field" ? ';' : '{');
        if (corte >= 0) s = s[..corte];
        int ig = s.IndexOf(" = ", StringComparison.Ordinal);
        if (ig >= 0) s = s[..ig];
        s = Modificadores.Replace(s.Trim(), "");
        int nome = s.LastIndexOf(' ');
        return nome > 0 ? s[..nome].Trim() : "";
    }

    /// <summary>O tipo do dump que um campo/propriedade guarda DIRETAMENTE (arrays e ponteiros nao se abrem em linha).</summary>
    public Ref TipoDireto(Membro m, Tipo dono)
    {
        var txt = TextoDoTipo(m);
        if (txt.Length == 0 || txt.EndsWith(']') || txt.EndsWith('*')) return null;
        var t = txt.TrimEnd('?');
        // reconhece o nome inteiro (com ou sem <...>) pela mesma regra das referencias, com um nome de membro ficticio depois
        var r = Referencias(t + " x;", dono).FirstOrDefault(x => x.Pos == 0);
        if (r == null) return null;
        bool inteiro = r.Len == t.Length || (r.Len < t.Length && t[r.Len] == '<' && t.EndsWith('>'));
        return inteiro ? r : null;
    }

    public static bool EhEstatico(string sig)
    {
        var m = Modificadores.Match(sig);
        return m.Success && (m.Value.Contains("static ") || m.Value.Contains("const "));
    }

    private static readonly Regex Offset = new(@";\s*//\s*0x([0-9A-Fa-f]+)\s*$", RegexOptions.Compiled);

    public static int? OffsetDe(string sig)
    {
        var m = Offset.Match(sig);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, null, out var v) ? v : null;
    }

    /// <summary>
    /// Subcampos de um tipo. Enum: as constantes com o valor. Classe/struct: os campos de instancia, primeiro os herdados.
    /// Em struct o offset e relativo ao inicio do struct; em classe, ao inicio do objeto.
    /// </summary>
    public List<Campo> Campos(Tipo t)
    {
        var res = new List<Campo>();
        if (t.Kind == "enum")
        {
            foreach (var m in Membros(t))
            {
                if (m.Kind != "field" || !m.Sig.Contains(" const ")) continue;
                int i = m.Sig.IndexOf(" = ", StringComparison.Ordinal);
                if (i < 0) continue;
                res.Add(new Campo(m, t, null, m.Sig[(i + 3)..].Split(';')[0].Trim()));
            }
            return res;
        }

        var cadeia = new List<Tipo>();
        for (var a = t; a != null && !cadeia.Contains(a); a = Base(a)) cadeia.Insert(0, a);
        foreach (var dono in cadeia)
        {
            var campos = Membros(dono).Where(m => m.Kind == "field" && !EhEstatico(m.Sig)).ToList();
            // definicao generica: o dumper escreve 0x0 em tudo, entao o offset real e desconhecido
            bool semOffset = EhGenerico(dono.Nome) && campos.Count(m => OffsetDe(m.Sig) == 0) > 1;
            foreach (var m in campos)
            {
                int? o = semOffset ? null : OffsetDe(m.Sig);
                if (o != null && dono.Kind == "struct") o -= CabecalhoStruct;
                res.Add(new Campo(m, dono, o, ""));
            }
        }
        return res;
    }

    private Tipo Base(Tipo t)
    {
        if (t.Kind != "class" || string.IsNullOrEmpty(t.Base)) return null;
        var r = Referencias(t.Base + " x;", t).FirstOrDefault(x => x.Pos == 0);
        return r?.Tipo is { Kind: "class" } b ? b : null;
    }
}
