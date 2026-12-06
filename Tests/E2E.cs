using System.Diagnostics;
using System.IO.Compression;
using ModMenuTool.Core;

/// <summary>Fluxo completo sem aparelho: Preparar -> Instalar (so gera o APK) -> editar Mods.h -> Atualizar.
/// dotnet run -- e2e &lt;pasta_apktool_do_jogo&gt; &lt;pasta_base_temporaria&gt;</summary>
static class E2E
{
    public static int Run(string[] a)
    {
        string game = a[1], bas = a[2];
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }
        Directory.CreateDirectory(bas);
        var p = new GamePaths(bas, "E2E Game", InputKind.Folder, game);
        var sw = Stopwatch.StartNew();
        var wf = new Workflow(l => Console.WriteLine("  | " + l), s => Console.WriteLine("[status] " + s), CancellationToken.None);

        var r1 = wf.Prepare(p);
        Console.WriteLine($"Prepare: {r1.Ok} '{r1.Status}' {sw.Elapsed.TotalSeconds:0} s"); foreach (var f in r1.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        Check(r1.Ok && p.HasProject, "Prepare criou o projeto");

        sw.Restart();
        var r2 = wf.Install(p, null, 5, false);
        Console.WriteLine($"Install: {r2.Ok} '{r2.Status}' {sw.Elapsed.TotalSeconds:0} s"); foreach (var f in r2.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        Check(r2.Ok, "Install terminou ok");
        Check(File.Exists(p.FinalApk), "APK final existe");
        Check(File.Exists(p.StateFile), "modstate.json gravado");
        if (File.Exists(p.FinalApk))
        {
            using var z = ZipFile.OpenRead(p.FinalApk);
            var names = z.Entries.Select(e => e.FullName).ToList();
            Check(names.Contains("lib/arm64-v8a/libimgui.so"), "APK tem libimgui.so");
            Check(names.Contains("lib/arm64-v8a/libshadowhook.so"), "APK tem libshadowhook.so");
            Check(names.Any(n => n.StartsWith("classes") && n.EndsWith(".dex")), "APK tem dex");
            var sdk = AppEnv.FindSdk()!; var bt = AppEnv.LatestBuildTools(sdk)!;
            var v = Proc.Run(Path.Combine(bt, "apksigner.bat"), ["verify", "--verbose", p.FinalApk]);
            Console.WriteLine("apksigner verify: exit " + v.ExitCode + " | " + string.Join(" / ", v.Lines.Where(l => l.Contains("Verifies") || l.Contains("v2") || l.Contains("v3")).Take(3)));
            Check(v.ExitCode == 0, "apksigner verify passou");
        }

        // muda so o C++ (Mods.h) e atualiza
        File.AppendAllText(p.ModsH, "\n// edicao de teste\n");
        sw.Restart();
        var r3 = wf.UpdateMods(p, null, 5);
        Console.WriteLine($"Update: {r3.Ok} '{r3.Status}' {sw.Elapsed.TotalSeconds:0} s"); foreach (var f in r3.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        Check(r3.Ok && r3.Findings.Any(f => f.Message.Contains("Mods atualizados")), "Update rapido ok");

        Console.WriteLine($"\nFALHAS: {fails}");
        return fails == 0 ? 0 : 1;
    }
}
