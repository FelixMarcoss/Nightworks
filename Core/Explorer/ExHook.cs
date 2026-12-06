#nullable disable
using System.Text;
using System.Text.RegularExpressions;
using ModMenuTool.Core;

namespace ModMenuTool.Explorer;

/// <summary>Gera um hook BNM que so REGISTRA (argumentos + retorno) e chama o original: a forma segura de descobrir quando um metodo dispara.</summary>
public static class ExHook
{
    private static string Fmt(string cpp) => cpp switch
    {
        "int" or "short" or "unsigned short" or "signed char" or "unsigned char" or "bool" => "%d",
        "unsigned int" => "%u",
        "long long" => "%lld",
        "unsigned long long" => "%llu",
        "float" or "double" => "%f",
        _ => "%p",
    };

    private static string Cast(string cpp, string name) => Fmt(cpp) switch
    {
        "%p" => $"(void *){name}",
        "%d" when cpp == "bool" => $"(int){name}",
        _ => name,
    };

    /// <summary>
    /// "print" se o projeto tem a funcao print() (template atual, ou colada no Mods.h); senao "Info_Log", que todo projeto tem.
    /// Sem projeto ainda: "print", porque o proximo sera criado do template atual.
    /// </summary>
    public static string LogFunctionFor(string includes)
    {
        if (string.IsNullOrEmpty(includes) || !Directory.Exists(includes)) return "print";
        foreach (var f in new[] { "Globals.h", "ModApi.h", "Mods.h" })
        {
            var p = Path.Combine(includes, f);
            if (File.Exists(p) && Regex.IsMatch(File.ReadAllText(p), @"\bvoid\s+print\s*\(")) return "print";
        }
        return "Info_Log";
    }

    /// <summary>Devolve o texto do hook de log, ou null (com o motivo em <paramref name="motivo"/>) se o membro nao for um metodo hookavel.</summary>
    public static string Log(Tipo t, Membro m, out string motivo, string logFn = "print")
    {
        motivo = "";
        if (m.Kind != "method") { motivo = L.S("Selecione um método (não campo/propriedade).", "Select a method (not a field/property)."); return null; }
        var mm = Il2CppDump.ParseMethodLine("\t" + m.Sig, m.Rva);
        if (mm == null) { motivo = L.S("Método abstrato/de interface (sem corpo): não dá para hookar. Hooke a implementação na classe concreta.", "Abstract/interface method (no body): it cannot be hooked. Hook the implementation in the concrete class."); return null; }

        var cls = t.Nome; var ns = t.Ns;
        var ident = Regex.Replace(mm.Name, @"\W", "_"); if (ident.Length == 0) ident = "metodo";
        var ret = Il2CppDump.CppType(mm.Ret);
        var args = new List<string>(); var names = new List<string>(); var fmts = new List<string>(); var casts = new List<string>();
        if (!mm.Static) { args.Add("void *self"); names.Add("self"); fmts.Add("self=%p"); casts.Add("(void *)self"); }
        for (int i = 0; i < mm.Params.Length; i++)
        {
            var n = Regex.Replace(mm.Params[i].Name, @"\W", "_"); if (n.Length == 0) n = $"a{i}";
            var ct = Il2CppDump.CppType(mm.Params[i].Type);
            args.Add($"{ct} {n}"); names.Add(n);
            fmts.Add($"{n}={Fmt(ct.StartsWith("void") ? "void*" : ct)}");
            casts.Add(Cast(ct.StartsWith("void") ? "void*" : ct, n));
        }
        string arglist = string.Join(", ", args), calllist = string.Join(", ", names);
        string tag = $"{cls}.{mm.Name}";
        var sb = new StringBuilder();
        sb.AppendLine($"// {(ns.Length > 0 ? ns + "." : "")}{cls}::{mm.Name}   RVA {(mm.Rva.Length > 0 ? mm.Rva : "?")}   {(mm.Static ? "static" : L.S("instancia", "instance"))}");
        sb.AppendLine(L.S($"// no dump: linha {m.Line}", $"// in the dump: line {m.Line}"));
        if (cls.Contains('<') || cls.Contains('.')) sb.AppendLine(L.S("// ATENCAO: classe generica/aninhada: no BNM use o nome IL2CPP (ex.: Nome`1) ou GetInnerClass.", "// WARNING: generic/nested class: in BNM use the IL2CPP name (e.g. Name`1) or GetInnerClass."));
        if (mm.Name.StartsWith('.')) sb.AppendLine(L.S("// ATENCAO: construtor (.ctor): o BNM acha como \".ctor\".", "// WARNING: constructor (.ctor): BNM finds it as \".ctor\"."));
        sb.AppendLine(L.S("// Hook de LOG: so registra e chama o original (aparece em \"Log ao vivo\"). Objetos/strings saem como ponteiro (%p).", "// LOG hook: only logs and calls the original (shows up in \"Live log\"). Objects/strings are printed as pointers (%p)."));
        sb.AppendLine($"{ret} (*old_{ident})({arglist});");
        sb.AppendLine($"{ret} new_{ident}({arglist}) {{");
        sb.AppendLine($"    {logFn}(\"[{tag}] {string.Join(", ", fmts)}\"{(casts.Count > 0 ? ", " + string.Join(", ", casts) : "")});");
        if (ret == "void") sb.AppendLine($"    old_{ident}({calllist});");
        else
        {
            sb.AppendLine($"    {ret} r = old_{ident}({calllist});");
            sb.AppendLine($"    {logFn}(\"[{tag}] -> {Fmt(ret.StartsWith("void") ? "void*" : ret)}\", {Cast(ret.StartsWith("void") ? "void*" : ret, "r")});");
            sb.AppendLine("    return r;");
        }
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(L.S("// em ModsOnBnmLoaded():", "// inside ModsOnBnmLoaded():"));
        sb.AppendLine($"HookMethod(\"{tag}\", BNM::Class(\"{ns}\", \"{cls}\").GetMethod(\"{mm.Name}\", {mm.Params.Length}), new_{ident}, old_{ident});");
        return sb.ToString();
    }
}
