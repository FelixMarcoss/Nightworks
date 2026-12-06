using System.Diagnostics;
using ModMenuTool.Core;

/// <summary>Checagens contra um jogo real: dotnet run -- real &lt;pasta_apktool&gt; &lt;dump.cs&gt; &lt;pasta_saida_temp&gt;</summary>
static class Real
{
    public static int Run(string[] a)
    {
        string game = a[1], dumpCs = a[2], tmp = a[3];
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}"); }

        var info = NewProject.ReadGame(game);
        Console.WriteLine($"ReadGame: pkg={info.Package} unity={info.Unity} abis={string.Join(",", info.Abis)} meta={info.MetadataVer} ({info.MetadataNote}) prot={info.Protections.Count}");
        Check(info.Package.Length > 0 && info.Unity.Length > 0, "ReadGame mediu pacote e Unity");

        var outDir = Path.Combine(tmp, "Real_Menu");
        if (Directory.Exists(outDir)) Fs.DeleteDir(outDir);
        var lines = new List<string>();
        NewProject.Create(game, "Real Test", outDir, new Log(lines.Add));
        Check(File.Exists(Path.Combine(outDir, "GAME_INFO.md")), "Create gerou GAME_INFO.md");
        Check(File.Exists(Path.Combine(outDir, "app", "src", "main", "cpp", "includes", "Mods.h")), "Create copiou Mods.h");
        var parsed = Helpers.ParseGameInfo(File.ReadAllText(Path.Combine(outDir, "GAME_INFO.md")));
        Check(parsed.ContainsKey("Versao Unity") && parsed["Versao Unity"] == info.Unity, $"GAME_INFO Versao Unity = {parsed.GetValueOrDefault("Versao Unity")}");
        Check(!Directory.Exists(Path.Combine(outDir, "app", "build")), "build/ nao copiado");

        var sw = Stopwatch.StartNew();
        var ix = new Il2CppDump.DumpIndex(dumpCs);
        Console.WriteLine($"DumpIndex: {ix.Count} tipos em {sw.ElapsedMilliseconds} ms");
        Check(ix.Count > 1000, "DumpIndex achou tipos");
        Check(ix.Name.Count(n => n == "?") < ix.Count / 100, $"poucos nomes '?' ({ix.Name.Count(n => n == "?")})");
        sw.Restart(); var hits = ix.Search("application"); Console.WriteLine($"Search 'application': {hits.Count} em {sw.ElapsedMilliseconds} ms");
        Check(hits.Count > 0, "busca por nome acha algo");
        sw.Restart(); var mh = ix.Search("get_version", members: true); Console.WriteLine($"Search membros 'get_version': {mh.Count} em {sw.ElapsedMilliseconds} ms");
        Check(mh.Count > 0, "busca em membros acha algo");
        var withMethods = hits.Select(i => (i, ix.Methods(i))).FirstOrDefault(t => t.Item2.Count > 0);
        Check(withMethods.Item2 != null, "Methods() le metodos de uma classe");
        if (withMethods.Item2 != null)
        {
            var m = withMethods.Item2[0];
            Console.WriteLine("--- snippet ---\n" + Il2CppDump.BnmSnippet(ix.Ns[withMethods.i], ix.Name[withMethods.i], m));
        }
        Console.WriteLine($"\nFALHAS: {fails}");
        return fails == 0 ? 0 : 1;
    }
}
