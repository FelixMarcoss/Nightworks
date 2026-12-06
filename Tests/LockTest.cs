using ModMenuTool.Core;

/// <summary>APK final preso por outro programa (como o MuMu faz): dotnet run -- lock</summary>
static class LockTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }

    public static int Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nw_lock_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        try
        {
            var lines = new List<string>();
            var inj = new Injector(new Log(l => lines.Add(l)), CancellationToken.None);
            var p = new GamePaths(dir, "Jogo", InputKind.None, ".");
            var normal = p.Work + "_modded_aligned.apk";

            // 1) arquivo livre: apagado e o mesmo nome e devolvido
            File.WriteAllText(normal, "antigo"); File.WriteAllText(normal + ".idsig", "x");
            Ok(inj.FreeTarget(normal) == normal && !File.Exists(normal) && !File.Exists(normal + ".idsig"), "livre: mesmo nome, antigo apagado");

            // 2) preso sem permissao de troca (como o MuMu): nome novo, com aviso dizendo quem segura
            File.WriteAllText(normal, "preso");
            using (var preso = new FileStream(normal, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                lines.Clear();
                var alt = inj.FreeTarget(normal);
                Ok(alt != normal && Path.GetFileName(alt).StartsWith("Jogo_work_modded_aligned_") && alt.EndsWith(".apk"), "preso: devolve nome com data", Path.GetFileName(alt));
                Ok(File.Exists(normal), "o arquivo preso nao foi tocado");
                Ok(lines.Any(l => l.Contains("aberto em outro programa") && l.Contains(Environment.ProcessId.ToString())), "o aviso diz quem segura (este processo)", lines.FirstOrDefault() ?? "");
                File.WriteAllText(alt, "novo"); File.SetLastWriteTimeUtc(alt, DateTime.UtcNow.AddMinutes(1));
                Ok(p.FinalApk == alt, "FinalApk aponta para o mais recente");
            }
            // 3) solto de novo: a proxima execucao volta ao nome normal e limpa o com data
            var back = inj.FreeTarget(normal);
            Ok(back == normal && !File.Exists(normal) && Directory.GetFiles(dir, "*_*.apk").Length == 0, "solto: volta ao nome normal e limpa as sobras");
            Ok(!p.AllFinalApks().Any(), "AllFinalApks vazio depois da limpeza");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }
}
