using ModMenuTool.Core;

/// <summary>Gera o dump com o Il2CppDumper da raiz (MMT_ROOT): dotnet run -- dump &lt;pasta_apktool_do_jogo&gt; &lt;pasta_base&gt;</summary>
static class DumpTest
{
    public static int Run(string[] a)
    {
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }
        var p = new GamePaths(a[2], "Dump Test", InputKind.Folder, a[1]);
        var wf = new Workflow(l => { }, s => Console.WriteLine("[status] " + s), CancellationToken.None);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = wf.Dump(p);
        Console.WriteLine($"Dump: {r.Ok} '{r.Status}' {sw.Elapsed.TotalSeconds:0} s");
        foreach (var f in r.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        Check(r.Ok && r.Dump != null && r.Dump.Count == 22694, $"dump com o dumper de {AppEnv.ToolsDir}: {r.Dump?.Count} tipos (esperado 22694)");
        Check(Directory.Exists(Path.Combine(p.DumpDir, "DummyDll")) && Directory.GetFiles(Path.Combine(p.DumpDir, "DummyDll"), "*.dll").Length > 90, "DummyDll com DLLs");
        Console.WriteLine($"\nFALHAS: {fails}");
        return fails == 0 ? 0 : 1;
    }
}
