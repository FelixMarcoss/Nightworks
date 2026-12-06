using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ModMenuTool.Core;

namespace ModMenuTool.UI;

/// <summary>Uma linha da classe que contem o termo buscado (Line = indice da linha dentro do texto da classe, 0-based).</summary>
public record MatchLine(int Line, List<Run> Runs);

/// <summary>Resultado de colorir uma classe: o documento e as linhas onde o termo buscado aparece.</summary>
public record ClassView(FlowDocument Doc, List<MatchLine> Matches, List<Run> AllHits);

/// <summary>Colore o texto do dump (classe, metodos, tipos) no estilo de um editor de codigo, nos temas claro e escuro.</summary>
public static class DumpHighlighter
{
    public const int MaxLines = 3000;   // classes enormes (List&lt;T&gt; tem 31 mil linhas) so mostram o comeco

    // paletas inspiradas no VS Code (Dark+ / Light+)
    record Palette(string Text, string Keyword, string Type, string Method, string Number, string Comment, string String,
                   string Attribute, string Rva, string Namespace, string Hit, string HitCurrent);

    static readonly Palette DarkP = new("#D4D4D4", "#569CD6", "#4EC9B0", "#DCDCAA", "#B5CEA8", "#6A9955", "#CE9178", "#8C8C8C", "#7FD4A0", "#9CDCFE",
                                        "#5B4A00", "#9A6B00");
    static readonly Palette LightP = new("#1F1F1F", "#0000FF", "#267F99", "#795E26", "#098658", "#008000", "#A31515", "#7A7A7A", "#0B7A3E", "#1F6FB5",
                                         "#FFF0A0", "#FFC83D");

    static Brush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    sealed class Brushes(Palette p)
    {
        public readonly Brush Text = B(p.Text), Keyword = B(p.Keyword), Type = B(p.Type), Method = B(p.Method), Number = B(p.Number),
            Comment = B(p.Comment), String = B(p.String), Attribute = B(p.Attribute), Rva = B(p.Rva), Namespace = B(p.Namespace),
            Hit = B(p.Hit), HitCurrent = B(p.HitCurrent);
    }

    static Brushes Current(bool dark) => dark ? DarkBrushes : LightBrushes;
    static readonly Brushes DarkBrushes = new(DarkP), LightBrushes = new(LightP);

    public static Brush HitBrush(bool dark) => Current(dark).Hit;
    public static Brush HitCurrentBrush(bool dark) => Current(dark).HitCurrent;

    // ordem importa: comentario e string primeiro; metodo (nome antes de '(') antes de tipo
    static readonly Regex Token = new(
        @"(?<comment>//[^\r\n]*)" +
        @"|(?<str>""(?:[^""\\]|\\.)*"")" +
        @"|(?<num>\b0x[0-9A-Fa-f]+\b|\b\d+(?:\.\d+)?f?\b)" +
        @"|(?<kw>\b(?:public|private|protected|internal|static|virtual|override|abstract|sealed|readonly|const|extern|new|unsafe|class|struct|enum|interface|ref|out|in|params|this|true|false|null|return|unsigned|signed)\b)" +
        @"|(?<prim>\b(?:void|int|uint|long|ulong|short|ushort|byte|sbyte|float|double|bool|char|string|object|decimal)\b)" +
        @"|(?<meth>[A-Za-z_<`.][\w<>`.]*(?=\())" +
        @"|(?<type>\b[A-Z][\w.]*(?:<[^>\r\n]*>)?(?:\[\])*(?=\s+[A-Za-z_<]))",
        RegexOptions.Compiled);

    /// <summary>Adiciona o texto; as partes que casam com o termo buscado ganham fundo de destaque e entram em <paramref name="hits"/>.</summary>
    static void Emit(InlineCollection target, string text, Brush fg, FontWeight weight, FontStyle style, string? q, List<Run>? hits, Brushes c)
    {
        int pos = 0;
        if (q != null && hits != null)
        {
            int k;
            while ((k = text.IndexOf(q, pos, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                if (k > pos) target.Add(new Run(text[pos..k]) { Foreground = fg, FontWeight = weight, FontStyle = style });
                var hit = new Run(text.Substring(k, q.Length)) { Foreground = fg, FontWeight = FontWeights.Bold, FontStyle = style, Background = c.Hit };
                target.Add(hit); hits.Add(hit);
                pos = k + q.Length;
            }
        }
        if (pos < text.Length) target.Add(new Run(pos == 0 ? text : text[pos..]) { Foreground = fg, FontWeight = weight, FontStyle = style });
    }

    static void AddRuns(InlineCollection target, string line, Brushes c, string? q, List<Run>? hits)
    {
        int pos = 0;
        foreach (Match m in Token.Matches(line))
        {
            if (m.Index > pos) Emit(target, line[pos..m.Index], c.Text, FontWeights.Normal, FontStyles.Normal, q, hits, c);
            Brush brush = c.Text; var weight = FontWeights.Normal; var style = FontStyles.Normal;
            if (m.Groups["comment"].Success)
            {
                brush = line.Contains("RVA:") || line.Contains("Offset:") ? c.Rva : c.Comment; style = FontStyles.Italic;
            }
            else if (m.Groups["str"].Success) brush = c.String;
            else if (m.Groups["num"].Success) brush = c.Number;
            else if (m.Groups["kw"].Success) brush = c.Keyword;
            else if (m.Groups["prim"].Success) brush = c.Keyword;
            else if (m.Groups["meth"].Success) { brush = c.Method; weight = FontWeights.SemiBold; }
            else if (m.Groups["type"].Success) brush = c.Type;
            Emit(target, m.Value, brush, weight, style, q, hits, c);
            pos = m.Index + m.Length;
        }
        if (pos < line.Length) Emit(target, line[pos..], c.Text, FontWeights.Normal, FontStyles.Normal, q, hits, c);
    }

    // ------------------------------------------------------------------ celulas das grades
    static readonly Regex Ident = new(@"[A-Za-z_<][\w<>`]*", RegexOptions.Compiled);

    /// <summary>
    /// Preenche uma celula de grade com o texto colorido. <paramref name="role"/>: "sig" (assinatura do dump), "method", "field",
    /// "property", "type", "keyword", "rva", "muted", "alta", "media", "baixa"; qualquer outro valor usa a cor de texto suave.
    /// </summary>
    public static void Cell(InlineCollection target, string text, string role, bool dark)
    {
        var c = Current(dark);
        target.Clear();
        if (role != "sig")
        {
            var (brush, weight) = role switch
            {
                "method" => (c.Method, FontWeights.SemiBold), "field" or "property" => (c.Namespace, FontWeights.Normal),
                "type" or "dom" => (c.Type, FontWeights.Normal), "keyword" => (c.Keyword, FontWeights.Normal), "rva" => (c.Rva, FontWeights.Normal),
                "muted" or "-" => (c.Attribute, FontWeights.Normal), "alta" => (c.Rva, FontWeights.Normal),
                "media" => (c.Method, FontWeights.Normal), "baixa" => (c.String, FontWeights.Normal), _ => (c.Text, FontWeights.Normal),
            };
            // papel e confianca sao dados em portugues (cache/regras): traduz so na exibicao
            var shown = role == "muted" ? L.Role(text) : role == "dom" ? L.Code(text) : role is "alta" or "media" or "baixa" or "-" ? L.Confidence(text) : text;
            target.Add(new Run(shown) { Foreground = brush, FontWeight = weight });
            return;
        }

        // assinatura: mesmas regras do visualizador de codigo; o que sobra (nomes de campos e parametros) fica em azul claro
        void Rest(string part)
        {
            int p = 0;
            foreach (Match id in Ident.Matches(part))
            {
                if (id.Index > p) target.Add(new Run(part[p..id.Index]) { Foreground = c.Attribute });
                target.Add(new Run(id.Value) { Foreground = c.Namespace });
                p = id.Index + id.Length;
            }
            if (p < part.Length) target.Add(new Run(part[p..]) { Foreground = c.Attribute });   // pontuacao apagada
        }
        int pos = 0;
        foreach (Match m in Token.Matches(text))
        {
            if (m.Index > pos) Rest(text[pos..m.Index]);
            var brush = m.Groups["comment"].Success ? c.Comment : m.Groups["str"].Success ? c.String : m.Groups["num"].Success ? c.Number
                : m.Groups["kw"].Success || m.Groups["prim"].Success ? c.Keyword : m.Groups["meth"].Success ? c.Method : c.Type;
            target.Add(new Run(m.Value) { Foreground = brush, FontWeight = m.Groups["meth"].Success ? FontWeights.SemiBold : FontWeights.Normal });
            pos = m.Index + m.Length;
        }
        if (pos < text.Length) Rest(text[pos..]);
    }

    /// <summary>Documento colorido do texto de uma classe do dump, com o termo <paramref name="query"/> destacado.</summary>
    public static ClassView Class(string text, bool dark, string? query = null)
    {
        var c = Current(dark);
        var q = !string.IsNullOrWhiteSpace(query) && query.Trim().Length >= 2 ? query.Trim() : null;
        var doc = NewDoc(c);
        var para = new Paragraph { Margin = new Thickness(0), LineHeight = 17 };
        var all = new List<Run>(); var matches = new List<MatchLine>();
        var lines = text.Split('\n');
        int n = Math.Min(lines.Length, MaxLines);
        for (int i = 0; i < n; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var t = line.TrimStart();
            int before = all.Count;
            if (line.StartsWith("// Namespace:") || line.StartsWith("// Dll"))
                para.Inlines.Add(new Run(line) { Foreground = c.Namespace, FontWeight = FontWeights.SemiBold });
            else if (t.StartsWith('[') && q == null) para.Inlines.Add(new Run(line) { Foreground = c.Attribute });
            else if (t.StartsWith('[')) para.Inlines.Add(new Run(line) { Foreground = c.Attribute });   // atributos nao entram na busca
            else AddRuns(para.Inlines, line, c, q, all);
            if (all.Count > before) matches.Add(new MatchLine(i, all.GetRange(before, all.Count - before)));
            if (i < n - 1) para.Inlines.Add(new LineBreak());
        }
        if (lines.Length > n)
        {
            para.Inlines.Add(new LineBreak());
            para.Inlines.Add(new Run(L.S($"… ({lines.Length - n} linhas a mais; classe muito grande: use a busca por membro ou o dumpq para o resto)", $"… ({lines.Length - n} more lines; very large class: use the member search for the rest)"))
                { Foreground = c.Comment, FontStyle = FontStyles.Italic });
        }
        doc.Blocks.Add(para);
        return new ClassView(doc, matches, all);
    }

    /// <summary>Documento colorido de um trecho C++ (o esqueleto do hook).</summary>
    public static FlowDocument Cpp(string text, bool dark)
    {
        var c = Current(dark);
        var doc = NewDoc(c);
        var para = new Paragraph { Margin = new Thickness(0), LineHeight = 17 };
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            AddRuns(para.Inlines, lines[i].TrimEnd('\r'), c, null, null);
            if (i < lines.Length - 1) para.Inlines.Add(new LineBreak());
        }
        doc.Blocks.Add(para);
        return doc;
    }

    static FlowDocument NewDoc(Brushes c) => new()
    {
        PageWidth = 6000, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Foreground = c.Text, PagePadding = new Thickness(6),
    };

    // ------------------------------------------------------------------ listas
    /// <summary>Item da lista de tipos: [C] Namespace.Nome (+ quantas linhas casam com a busca por membro).</summary>
    public static TextBlock TypeItem(string ns, string name, string kind, bool dark, int matchLines = 0)
    {
        var c = Current(dark);
        var tb = new TextBlock { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12 };
        var (letter, brush) = kind switch
        {
            "class" => ("C", c.Type), "struct" => ("S", c.Method), "enum" => ("E", c.Number), "interface" => ("I", c.Keyword), _ => ("?", c.Comment),
        };
        tb.Inlines.Add(new Run(letter + " ") { Foreground = brush, FontWeight = FontWeights.Bold });
        if (ns.Length > 0) tb.Inlines.Add(new Run(ns + ".") { Foreground = c.Namespace });
        tb.Inlines.Add(new Run(name) { Foreground = c.Text, FontWeight = FontWeights.SemiBold });
        if (matchLines > 0)
            tb.Inlines.Add(new Run($"   ·{matchLines}") { Foreground = c.Method, FontWeight = FontWeights.Bold });
        return tb;
    }

    /// <summary>Item da lista de metodos: static em palavra-chave, retorno em tipo, nome em amarelo, RVA em verde.</summary>
    public static TextBlock MethodItem(Method m, bool dark)
    {
        var c = Current(dark);
        var tb = new TextBlock { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12 };
        if (m.Static) tb.Inlines.Add(new Run("static ") { Foreground = c.Keyword });
        tb.Inlines.Add(new Run(m.Ret + " ") { Foreground = Il2CppDump.CppTypes.ContainsKey(m.Ret) ? c.Keyword : c.Type });
        tb.Inlines.Add(new Run(m.Name) { Foreground = c.Method, FontWeight = FontWeights.SemiBold });
        tb.Inlines.Add(new Run($"({m.Params.Length})") { Foreground = c.Text });
        if (m.Rva.Length > 0) tb.Inlines.Add(new Run("   " + m.Rva) { Foreground = c.Rva });
        return tb;
    }
}
