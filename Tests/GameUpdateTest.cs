using System.Security.Cryptography;
using ModMenuTool.Core;

/// <summary>"Jogo atualizou" numa COPIA temporaria: dotnet run -- gameupdate &lt;Projeto_Menu&gt; &lt;apk ou xapk&gt; &lt;pasta_base_temporaria_vazia&gt;</summary>
static class GameUpdateTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }
    static string Hash(string f) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)));
    static string Snapshot(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(dir, f)} {new FileInfo(f).Length} {File.GetLastWriteTimeUtc(f).Ticks}"));
    static void Put(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }

    static void CopyProject(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            if (Path.GetFileName(d) is not ("build" or ".cxx" or ".gradle" or "_backup")) CopyProject(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    public static int Run(string[] a)
    {
        string project = a[1], apk = a[2], bas = a[3];
        if (Directory.Exists(bas) && Directory.EnumerateFileSystemEntries(bas).Any()) { Console.WriteLine("a pasta temporaria precisa estar vazia"); return 2; }
        var p = new GamePaths(bas, "Legends", Helpers.ClassifyInput(apk), apk);
        CopyProject(project, p.Project);
        var log = new List<string>();
        var wf = new Workflow(l => log.Add(l), s => Console.WriteLine("[status] " + s), CancellationToken.None);

        // uma "versao antiga" falsa: pasta do jogo, copia de trabalho, APKs, dump e regras do Explorar
        Put(Path.Combine(p.Clean, "AndroidManifest.xml"), "<manifest/>"); Put(Path.Combine(p.Clean, "marca_antiga.txt"), "velho");
        Put(Path.Combine(p.Clean, "apktool.yml"), "versionInfo:\n  versionCode: 1\n  versionName: 0.0.1-antiga\n");
        Put(p.MergedApk, "apk unido antigo"); Put(Path.Combine(p.Work, "x.txt"), "copia antiga");
        Put(p.ModdedApk, "mod antigo"); Put(p.FinalApk, "mod antigo"); Put(p.StateFile, "{}");
        Put(p.DumpCs, "// dump antigo"); var rules = Path.Combine(p.DumpDir, "explorer", "regras.json"); Put(rules, "{\"minhas\":1}");
        var gc = Path.Combine(p.Includes, "GameConfig.h");
        File.WriteAllText(gc, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(gc), @"(GAME_UNITY_VERSION\s+)""[^""]*""", "$1\"2022.1.0f1\"") + "// linha que o usuario acrescentou\n");
        var vscode = Path.Combine(p.Project, ".vscode", "c_cpp_properties.json"); if (!File.Exists(vscode)) Put(vscode, "{}");
        var keep = new[] { p.ModsH, p.MenuUi, vscode, rules }.ToDictionary(f => f, Hash);

        // 1) falhas: nada pode mudar
        void MustNotChange(string what, GamePaths paths, string expect)
        {
            var before = Snapshot(bas);
            try { wf.UpdateGame(paths); Ok(false, what + ": deveria recusar"); }
            catch (ToolError e) { Ok(e.Message.Contains(expect), what + ": recusa", e.Message); }
            Ok(Snapshot(bas) == before, what + ": nenhum arquivo mudou");
        }
        var broken = Path.Combine(Path.GetTempPath(), "nw_quebrado_" + Guid.NewGuid().ToString("N")[..6] + ".apk");
        File.WriteAllText(broken, "isto nao e um apk");
        MustNotChange("APK corrompido", new GamePaths(bas, "Legends", InputKind.Apk, broken), "apktool");
        File.Delete(broken);

        var original = File.ReadAllText(gc);
        File.WriteAllText(gc, original.Replace("com.bandainamcoent.dblegends_ww", "com.outro.jogo"));
        MustNotChange("APK de outro jogo", p, "outro jogo");
        File.WriteAllText(gc, original);

        // 2) atualizacao de verdade
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = wf.UpdateGame(p);
        Console.WriteLine($"UpdateGame: {r.Ok} '{r.Status}' em {sw.Elapsed.TotalSeconds:0} s");
        foreach (var f in r.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        Ok(r.Ok, "terminou ok");
        Ok(!File.Exists(Path.Combine(p.Clean, "marca_antiga.txt")) && File.Exists(Path.Combine(p.Clean, "lib", "arm64-v8a", "libil2cpp.so")), "pasta do jogo trocada");
        Ok(p.Kind != InputKind.Bundle || new FileInfo(p.MergedApk).Length > 1_000_000, "APK unido trocado");
        Ok(!Directory.Exists(p.Work) && !File.Exists(p.ModdedApk) && !File.Exists(p.FinalApk) && !File.Exists(p.StateFile) && !p.CanUpdate, "copia de trabalho e APKs antigos removidos");
        Ok(!Directory.Exists(Workflow.UpdateStaging(p)), "pasta temporaria removida");
        foreach (var (f, h) in keep) Ok(File.Exists(f) && Hash(f) == h, "mantido igual: " + Path.GetFileName(f));
        var newGc = File.ReadAllText(gc);
        Ok(!newGc.Contains("2022.1.0f1") && newGc.Contains("// linha que o usuario acrescentou"), "GameConfig: versao Unity nova, resto preservado");
        Ok(File.ReadAllText(p.GameInfoFile).Contains(p.Clean) && !File.ReadAllText(p.GameInfoFile).Contains("_atualizando"), "GAME_INFO aponta para a pasta final");
        Ok(new FileInfo(p.DumpCs).Length > 10_000_000 && File.ReadAllText(Path.Combine(p.DumpDir, "dump_anterior.cs")) == "// dump antigo", "dump novo + dump_anterior.cs");
        Ok(Directory.GetDirectories(Path.Combine(p.Project, "_backup")).Any(d => File.Exists(Path.Combine(d, "Mods.h")) && File.Exists(Path.Combine(d, "GameConfig.h"))), "backup dos arquivos do projeto");

        // 3) o projeto atualizado ainda compila, injeta e assina (sem aparelho)
        sw.Restart();
        var inst = wf.Install(p, null, 5, false);
        Console.WriteLine($"Install: {inst.Ok} em {sw.Elapsed.TotalSeconds:0} s");
        foreach (var f in inst.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        if (!inst.Ok) foreach (var l in log.TakeLast(25)) Console.WriteLine("  | " + l);
        Ok(inst.Ok && File.Exists(p.FinalApk) && p.CanUpdate, "passo 2 gera o APK e libera o Atualizar mods");

        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }
}
