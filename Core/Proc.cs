using System.Diagnostics;
using System.Text;

namespace ModMenuTool.Core;

/// <summary>Erro "esperado" da ferramenta (mensagem em portugues, vai direto para o painel de resultado).</summary>
public class ToolError(string message) : Exception(message);

public record ProcResult(int ExitCode, string Output)
{
    public IEnumerable<string> Lines => Output.Split('\n').Select(l => l.TrimEnd('\r'));
}

public static class Proc
{
    /// <summary>Roda um executavel com stdout+stderr juntos, sem janela. onLine recebe cada linha ao vivo.</summary>
    public static ProcResult Run(string exe, IEnumerable<string> args, string? cwd = null,
                                 IDictionary<string, string>? env = null, Action<string>? onLine = null,
                                 CancellationToken ct = default, int timeoutMs = 0, string? input = null)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = cwd ?? Environment.CurrentDirectory,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;

        var sb = new StringBuilder();
        var gate = new object();
        void Feed(string? line)
        {
            if (line == null) return;
            lock (gate) sb.AppendLine(line);
            onLine?.Invoke(line);
        }

        using var p = new Process { StartInfo = psi };
        try { p.Start(); }
        catch (Exception e) { throw new ToolError(L.S($"nao consegui executar {Path.GetFileName(exe)}: {e.Message}", $"could not run {Path.GetFileName(exe)}: {e.Message}")); }
        try { if (input != null) p.StandardInput.Write(input); p.StandardInput.Close(); } catch { /* o processo ja saiu */ }
        p.OutputDataReceived += (_, e) => Feed(e.Data);
        p.ErrorDataReceived += (_, e) => Feed(e.Data);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        using var reg = ct.Register(() => { try { p.Kill(true); } catch { /* ja terminou */ } });
        if (timeoutMs > 0)
        {
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } }
        }
        p.WaitForExit();
        p.WaitForExit(); // garante o flush dos eventos de saida
        ct.ThrowIfCancellationRequested();
        return new ProcResult(p.ExitCode, sb.ToString());
    }

    /// <summary>Como Run, mas levanta ToolError se o exit code != 0 (mostra o fim da saida).</summary>
    public static ProcResult RunChecked(string exe, IEnumerable<string> args, string? cwd = null,
                                        IDictionary<string, string>? env = null, Action<string>? onLine = null,
                                        CancellationToken ct = default)
    {
        var r = Run(exe, args, cwd, env, onLine, ct);
        if (r.ExitCode != 0)
        {
            var tail = string.Join("\n", r.Lines.Where(l => l.Trim().Length > 0).TakeLast(25));
            throw new ToolError(L.S($"{Path.GetFileName(exe)} falhou (exit {r.ExitCode}):\n{tail}", $"{Path.GetFileName(exe)} failed (exit {r.ExitCode}):\n{tail}"));
        }
        return r;
    }
}
