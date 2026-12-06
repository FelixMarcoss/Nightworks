using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

public record Method(string Name, string Ret, (string Type, string Name)[] Params, bool Static, string Rva, string Line);

/// <summary>Port do il2cpp_dump.py: gera o dump (Il2CppDumper de console) e navega o dump.cs sem carregar tudo em widgets.</summary>
public static class Il2CppDump
{
    static readonly byte[] MetadataMagicBytes = [0xAF, 0x1B, 0xB1, 0xFA];

    // ---------------------------------------------------------------- entradas do jogo
    public static (string? So, string? Meta) FindGameFiles(string cleanDir)
    {
        string? so = null;
        foreach (var abi in new[] { "arm64-v8a", "armeabi-v7a" })
        {
            var c = Path.Combine(cleanDir, "lib", abi, "libil2cpp.so");
            if (File.Exists(c)) { so = c; break; }
        }
        var meta = Path.Combine(cleanDir, "assets", "bin", "Data", "Managed", "Metadata", "global-metadata.dat");
        if (!File.Exists(meta))
        {
            var assets = Path.Combine(cleanDir, "assets");
            meta = Directory.Exists(assets)
                ? Directory.EnumerateFiles(assets, "global-metadata.dat", SearchOption.AllDirectories).OrderBy(x => x).FirstOrDefault() ?? ""
                : "";
        }
        return (so, meta.Length > 0 ? meta : null);
    }

    public static bool MetadataIsPlain(string meta)
    {
        var b = new byte[4];
        using var f = File.OpenRead(meta);
        return f.Read(b, 0, 4) == 4 && b.AsSpan().SequenceEqual(MetadataMagicBytes);
    }

    // ---------------------------------------------------------------- Il2CppDumper (console)
    public static string? FindDumperExe()
    {
        var c = Path.Combine(AppEnv.ToolsDir, "il2cppdumper", "Il2CppDumper.exe");
        if (File.Exists(c)) return c;
        return AppEnv.FindFiles(AppEnv.ToolsDir, "Il2CppDumper.exe").FirstOrDefault();
    }

    /// <summary>Ajusta o config.json ao lado do exe (sem esperar tecla; gera dump.cs e a pasta DummyDll para o dnSpy).</summary>
    public static void PrepareDumper(string exe)
    {
        var cfg = Path.Combine(Path.GetDirectoryName(exe)!, "config.json");
        var node = File.Exists(cfg) ? JsonNode.Parse(File.ReadAllText(cfg))!.AsObject() : new JsonObject();
        foreach (var (k, v) in new (string, bool)[] {
            ("RequireAnyKey", false), ("GenerateDummyDll", true), ("GenerateStruct", false), ("DumpMethod", true),
            ("DumpField", true), ("DumpProperty", true), ("DumpAttribute", true), ("DumpFieldOffset", true),
            ("DumpMethodOffset", true), ("DumpTypeDefIndex", true) })
            node[k] = v;
        File.WriteAllText(cfg, node.ToJsonString(new() { WriteIndented = true }));
    }

    public static (int Exit, string DumpCs) RunDumper(string exe, string so, string meta, string outDir, Action<string> onLine, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        onLine($"$ \"{exe}\" \"{so}\" \"{meta}\" \"{outDir}\"");
        var r = Proc.Run(exe, [so, meta, outDir], Path.GetDirectoryName(exe), onLine: onLine, ct: ct);
        return (r.ExitCode, Path.Combine(outDir, "dump.cs"));
    }

    // ---------------------------------------------------------------- dump.cs
    static readonly Regex KindRe = new(@"\b(class|struct|enum|interface)\s+([^\s:{]+)", RegexOptions.Compiled);
    static readonly HashSet<string> Modifiers = ["public", "private", "protected", "internal", "static", "virtual", "override",
        "abstract", "sealed", "extern", "new", "readonly", "unsafe", "async", "partial"];

    public static List<string> SplitTopLevel(string s)
    {
        var res = new List<string>(); int depth = 0; var cur = new StringBuilder();
        foreach (var ch in s)
        {
            if (ch is '<' or '(') depth++; else if (ch is '>' or ')') depth--;
            if (ch == ',' && depth == 0) { res.Add(cur.ToString().Trim()); cur.Clear(); }
            else cur.Append(ch);
        }
        if (cur.ToString().Trim().Length > 0) res.Add(cur.ToString().Trim());
        return res;
    }

    public static Method? ParseMethodLine(string line, string rva = "")
    {
        var m = Regex.Match(line, @"^\t(.*?)\((.*)\) \{ \}\s*$");
        if (!m.Success) return null;
        string head = m.Groups[1].Value, args = m.Groups[2].Value;
        int sp = head.LastIndexOf(' ');
        if (sp < 0) return null;
        string before = head[..sp], name = head[(sp + 1)..];
        var toks = before.Split(' ').ToList();
        bool isStatic = toks.Contains("static");
        while (toks.Count > 0 && Modifiers.Contains(toks[0])) toks.RemoveAt(0);
        var ret = toks.Count > 0 ? string.Join(" ", toks) : "void";
        var ps = new List<(string, string)>();
        foreach (var a0 in SplitTopLevel(args))
        {
            var a = a0.Split('=')[0].Trim();
            int i = a.LastIndexOf(' ');
            ps.Add(i >= 0 ? (a[..i], a[(i + 1)..]) : (a, "arg"));
        }
        return new Method(name, ret, ps.ToArray(), isStatic, rva, line.Trim());
    }

    /// <summary>Indice de um dump.cs: guarda so as posicoes; o texto de cada classe e lido sob demanda.</summary>
    public class DumpIndex
    {
        static readonly byte[] NsMark = Encoding.ASCII.GetBytes("\n// Namespace: ");
        static readonly byte[] DeclMark = Encoding.ASCII.GetBytes(" // TypeDefIndex: ");
        readonly byte[] data;
        byte[]? lower;
        public readonly List<int> Starts = [];
        public readonly List<string> Ns = [], Name = [], Kind = [];
        readonly List<string> keys = [];
        public string Path { get; }
        public int Count => Starts.Count;

        public DumpIndex(string path)
        {
            Path = path;
            data = File.ReadAllBytes(path);
            int pos = 0;
            while (true)
            {
                int k = data.AsSpan(pos).IndexOf(NsMark);
                if (k < 0) break;
                Starts.Add(pos + k + 1);   // +1: pula o \n
                pos += k + 1;
            }
            for (int n = 0; n < Starts.Count; n++)
            {
                int s = Starts[n], end = n + 1 < Starts.Count ? Starts[n + 1] : data.Length;
                int e = data.AsSpan(s).IndexOf((byte)'\n'); e = e < 0 ? data.Length : s + e;
                Ns.Add(Encoding.UTF8.GetString(data, s + 14, Math.Max(0, e - s - 14)).Trim());
                var (nm, kd) = ReadDeclName(e, Math.Min(e + 60000, end));
                Name.Add(nm); Kind.Add(kd);
            }
            for (int n = 0; n < Starts.Count; n++) keys.Add((Ns[n].Length > 0 ? $"{Ns[n]}.{Name[n]}" : Name[n]).ToLowerInvariant());
        }

        /// <summary>A declaracao termina sempre em "// TypeDefIndex: N" (as linhas de [atributo] acima podem ser enormes).</summary>
        (string Name, string Kind) ReadDeclName(int from, int limit)
        {
            int p = from;
            while (p < limit)
            {
                int k = data.AsSpan(p, limit - p).IndexOf(DeclMark);
                if (k < 0) break;
                int at = p + k;
                int ls = at; while (ls > from && data[ls - 1] != '\n') ls--;
                if (ls < at && data[ls] != (byte)'[' && data[ls] != (byte)'\n')
                {
                    var decl = Encoding.UTF8.GetString(data, ls, at - ls);
                    var km = KindRe.Match(decl);
                    return km.Success ? (km.Groups[2].Value, km.Groups[1].Value) : (decl.Trim().Length > 0 ? decl.Trim() : "?", "?");
                }
                p = at + DeclMark.Length;
            }
            return ("?", "?");
        }

        /// <summary>Numero (1-based) da linha de dump.cs em que a classe i comeca ("// Namespace:").</summary>
        public int StartLine(int i) => data.AsSpan(0, Starts[i]).Count((byte)'\n') + 1;

        /// <summary>Em quantas linhas da classe i o texto aparece (sem diferenciar maiusculas).</summary>
        public int CountLines(int i, string query)
        {
            lower ??= data.Select(b => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b).ToArray();
            var needle = System.Text.Encoding.UTF8.GetBytes(query.Trim().ToLowerInvariant());
            if (needle.Length == 0) return 0;
            int end = i + 1 < Starts.Count ? Starts[i + 1] : data.Length, pos = Starts[i], lines = 0, lastLine = -1;
            while (pos < end)
            {
                int k = lower.AsSpan(pos, end - pos).IndexOf(needle);
                if (k < 0) break;
                int at = pos + k;
                int ls = Array.LastIndexOf(data, (byte)'\n', at) + 1;
                if (ls != lastLine) { lines++; lastLine = ls; }
                pos = at + needle.Length;
            }
            return lines;
        }

        public string FullName(int i) => Ns[i].Length > 0 ? $"{Ns[i]}.{Name[i]}" : Name[i];

        public List<int> Search(string query, bool members = false, int limit = 400)
        {
            var q = query.Trim().ToLowerInvariant();
            if (q.Length == 0) return Enumerable.Range(0, Math.Min(limit, Count)).ToList();
            var hits = new List<int>();
            for (int i = 0; i < keys.Count; i++) if (keys[i].Contains(q)) hits.Add(i);
            if (members)
            {
                lower ??= data.Select(b => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b).ToArray();
                var needle = Encoding.UTF8.GetBytes(q);
                var seen = hits.ToHashSet();
                int pos = 0;
                while (pos < lower.Length)
                {
                    int k = lower.AsSpan(pos).IndexOf(needle);
                    if (k < 0) break;
                    int at = pos + k;
                    int idx = Starts.BinarySearch(at); if (idx < 0) idx = ~idx - 1;
                    if (idx >= 0 && seen.Add(idx)) hits.Add(idx);
                    if (hits.Count >= limit * 4) break;
                    pos = at + 1;
                }
            }
            return hits.Take(limit).ToList();
        }

        public string Text(int i)
        {
            int end = i + 1 < Starts.Count ? Starts[i + 1] : data.Length;
            return Encoding.UTF8.GetString(data, Starts[i], end - Starts[i]).Trim('\n');
        }

        public List<Method> Methods(int i)
        {
            var res = new List<Method>(); var rva = "";
            foreach (var raw in Text(i).Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                var rm = Regex.Match(line, @"^\t// RVA: (0x[0-9A-Fa-f]+)");
                if (rm.Success) { rva = rm.Groups[1].Value; continue; }
                var m = ParseMethodLine(line, rva);
                if (m != null) { res.Add(m); rva = ""; }
            }
            return res;
        }
    }

    // ---------------------------------------------------------------- esqueleto de hook BNM
    public static readonly Dictionary<string, string> CppTypes = new()
    {
        ["void"] = "void", ["int"] = "int", ["uint"] = "unsigned int", ["short"] = "short", ["ushort"] = "unsigned short",
        ["long"] = "long long", ["ulong"] = "unsigned long long", ["byte"] = "unsigned char", ["sbyte"] = "signed char",
        ["float"] = "float", ["double"] = "double", ["bool"] = "bool", ["char"] = "unsigned short",
    };

    public static string CppType(string cs)
    {
        cs = cs.Replace("ref ", "").Replace("out ", "").Replace("in ", "").Replace("params ", "").Trim();
        return CppTypes.TryGetValue(cs, out var t) ? t : $"void * /*{cs}*/";
    }

    /// <summary>Bloco de 3 partes (old_/new_/HookMethod) no mesmo formato do Mods.h do template.</summary>
    public static string BnmSnippet(string ns, string cls, Method m)
    {
        var ident = Regex.Replace(m.Name, @"\W", "_"); if (ident.Length == 0) ident = "metodo";
        var ret = CppType(m.Ret);
        var args = new List<string>(); var names = new List<string>();
        if (!m.Static) { args.Add("void *self"); names.Add("self"); }
        for (int i = 0; i < m.Params.Length; i++)
        {
            var n = Regex.Replace(m.Params[i].Name, @"\W", "_"); if (n.Length == 0) n = $"a{i}";
            args.Add($"{CppType(m.Params[i].Type)} {n}"); names.Add(n);
        }
        string arglist = string.Join(", ", args), calllist = string.Join(", ", names);
        var body = ret != "void" ? $"return old_{ident}({calllist});" : $"old_{ident}({calllist});";
        var note = "";
        if (cls.Contains('<') || cls.Contains('.')) note = "// ATENCAO: classe generica/aninhada: no BNM use o nome IL2CPP (ex.: Nome`1) ou GetInnerClass.\n";
        if (m.Name.StartsWith('.')) note += "// ATENCAO: construtor (.ctor): o BNM acha como \".ctor\".\n";
        return $"// {(ns.Length > 0 ? ns + "." : "")}{cls}::{m.Name}   RVA {(m.Rva.Length > 0 ? m.Rva : "?")}   {(m.Static ? "static" : "instancia")}\n" +
               $"// no jogo: {m.Line}\n{note}" +
               $"{ret} (*old_{ident})({arglist});\n" +
               $"{ret} new_{ident}({arglist}) {{\n    {body}   // troque pela sua logica (desligado => devolva o original)\n}}\n\n" +
               "// em ModsOnBnmLoaded():\n" +
               $"HookMethod(\"{cls}.{m.Name}\", BNM::Class(\"{ns}\", \"{cls}\").GetMethod(\"{m.Name}\", {m.Params.Length}), new_{ident}, old_{ident});\n";
    }
}
