using System.Diagnostics;
using ModMenuTool.Core;

/// <summary>Restaurar Mods.h/MenuUI.h num projeto ANTIGO (copia) e compilar:
/// dotnet run -- restore &lt;pasta_do_projeto_Menu_antigo&gt; &lt;pasta_temporaria&gt;</summary>
static class Restore
{
    static void Copy(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            if (!new[] { "build", ".cxx", ".gradle", "_backup" }.Contains(Path.GetFileName(d))) Copy(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    public static int Run(string[] a)
    {
        string src = a[1], tmp = a[2];
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }

        var slug = Path.GetFileName(src.TrimEnd('\\', '/'));
        var proj = Path.Combine(tmp, slug);
        if (Directory.Exists(proj)) Fs.DeleteDir(proj);
        Copy(src, proj);
        var p = new GamePaths(tmp, slug[..^5], InputKind.None, ".");
        Check(p.HasProject, "projeto copiado");
        var oldMods = File.ReadAllText(p.ModsH); var oldUi = File.ReadAllText(p.MenuUi);
        Check(oldMods.Contains("MODS_EXAMPLE"), "o projeto copiado e do template ANTIGO (tem MODS_EXAMPLE)");

        var backup = ProjectFiles.RestoreDefaults(p);
        var tpl = Path.Combine(AppEnv.TemplateDir, "app", "src", "main", "cpp", "includes");
        Check(File.ReadAllText(p.ModsH) == File.ReadAllText(Path.Combine(tpl, "Mods.h")), "Mods.h = template atual");
        Check(File.ReadAllText(p.MenuUi) == File.ReadAllText(Path.Combine(tpl, "MenuUI.h")), "MenuUI.h = template atual");
        Check(!File.ReadAllText(p.ModsH).Contains("MODS_EXAMPLE") && File.ReadAllText(p.ModsH).Contains("ExemploClasse"), "Mods.h novo (sem MODS_EXAMPLE, com exemplos genericos)");
        Check(File.ReadAllText(Path.Combine(backup, "Mods.h")) == oldMods, "backup do Mods.h antigo intacto");
        Check(File.ReadAllText(Path.Combine(backup, "MenuUI.h")) == oldUi, "backup do MenuUI.h antigo intacto");
        Console.WriteLine("backup: " + backup);

        var sw = Stopwatch.StartNew();
        try
        {
            var java = AppEnv.FindJava()!;
            var apk = new Injector(new Log(Console.WriteLine), CancellationToken.None).BuildModProject(proj, java);
            Check(File.Exists(apk), $"projeto antigo + arquivos novos COMPILA ({sw.Elapsed.TotalSeconds:0} s)");
        }
        catch (ToolError e) { Check(false, "compilacao falhou:\n" + e.Message); }

        Console.WriteLine($"\nFALHAS: {fails}");
        return fails == 0 ? 0 : 1;
    }
}
