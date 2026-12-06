using ModMenuTool.Core;

/// <summary>Baixa as 4 ferramentas para uma raiz vazia (MMT_ROOT) e confere SHA-256 e a recusa de hash errado.
/// MMT_ROOT=&lt;pasta_vazia&gt; dotnet run -- download</summary>
static class Download
{
    public static int Run()
    {
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }
        Console.WriteLine("raiz de teste: " + AppEnv.Root);
        Directory.CreateDirectory(AppEnv.ToolsDir);

        Check(Downloader.Missing().Count == 4, $"raiz vazia: faltam as 4 ferramentas (faltam {Downloader.Missing().Count})");

        // hash errado tem de ser recusado e nao deixar arquivo
        var bad = Downloader.All[2] with { Sha256 = new string('0', 64) };
        try { Downloader.DownloadAsync([bad], l => Console.WriteLine("  " + l), CancellationToken.None).GetAwaiter().GetResult(); Check(false, "hash errado deveria falhar"); }
        catch (ToolError e) { Check(e.Message.Contains("NÃO confere"), "hash errado foi recusado"); }
        Check(!File.Exists(Path.Combine(AppEnv.ToolsDir, bad.Dest)) && !Directory.GetFiles(AppEnv.ToolsDir, ".*.part").Any(), "hash errado nao deixou arquivo nem .part");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Downloader.DownloadAsync(Downloader.Missing(), l => Console.WriteLine("  " + l), CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine($"download total: {sw.Elapsed.TotalSeconds:0.0} s");
        Check(Downloader.Missing().Count == 0, "depois do download nao falta nada");
        foreach (var a in Downloader.All)
        {
            var f = Path.Combine(AppEnv.ToolsDir, a.Dest);
            Check(File.Exists(f), $"{a.Name} em {a.Dest} ({(File.Exists(f) ? new FileInfo(f).Length : 0)} bytes)");
        }
        var env = EnvCheck.Check();
        foreach (var n in new[] { "apktool", "baksmali", "APKEditor", "Il2CppDumper (console)" })
            Check(env.Any(i => i.Name == n && i.Level == Level.Ok), $"EnvCheck: {n} OK");
        Console.WriteLine($"\nFALHAS: {fails}");
        return fails == 0 ? 0 : 1;
    }
}
