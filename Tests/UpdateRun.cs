using ModMenuTool.Core;

/// <summary>Atualizar mods + instalar + abrir num aparelho, igual ao botao da janela:
/// dotnet run -- update &lt;pasta_base&gt; &lt;NomeDoJogo&gt; &lt;serial_adb&gt; [segundos]</summary>
static class UpdateRun
{
    public static int Run(string[] a)
    {
        var p = new GamePaths(a[1], a[2], InputKind.None, ".");
        var wf = new Workflow(l => Console.WriteLine("  | " + l), s => Console.WriteLine("[status] " + s), CancellationToken.None);
        var r = wf.UpdateMods(p, a[3], a.Length > 4 ? int.Parse(a[4]) : 30);
        Console.WriteLine($"\nResultado: {r.Ok} '{r.Status}'");
        foreach (var f in r.Findings) Console.WriteLine($"   {f.Level}: {f.Message}");
        return r.Ok ? 0 : 1;
    }
}
