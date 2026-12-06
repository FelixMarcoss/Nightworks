using ModMenuTool.Core;

/// <summary>
/// Teste REAL do setup (baixa ~1,3 GB): dotnet run -- setupreal &lt;pasta_nova&gt; &lt;template_origem&gt; --aceito-licenca
/// Ignora o JDK/SDK instalados no PC (MMT_ISOLATED) e instala tudo dentro de pasta_nova.
/// </summary>
static class SetupReal
{
    /// <summary>Assina um APK com o codigo do app, sem JAVA_HOME e sem Java no PATH: dotnet run -- signreal &lt;raiz&gt; &lt;apk&gt;</summary>
    public static int Sign(string[] a)
    {
        Environment.SetEnvironmentVariable("MMT_ROOT", Path.GetFullPath(a[1]));
        Environment.SetEnvironmentVariable("MMT_ISOLATED", "1");
        Environment.SetEnvironmentVariable("JAVA_HOME", null);
        var win = Environment.GetEnvironmentVariable("SystemRoot")!;
        Environment.SetEnvironmentVariable("PATH", Path.Combine(win, "System32") + ";" + win);
        var inj = new Injector(new Log(Console.WriteLine), CancellationToken.None);
        var tools = inj.ResolveTools(null);
        Console.WriteLine($"java={tools.Java}\nbuild-tools={tools.BuildTools}");
        var apk = Path.GetFullPath(a[2]);
        var outApk = Path.Combine(Path.GetDirectoryName(apk)!, "assinado.apk");
        inj.SignAligned(apk, outApk, tools, new InjectOptions());
        var env = new Dictionary<string, string> { ["JAVA_HOME"] = Path.GetDirectoryName(Path.GetDirectoryName(tools.Java))! };
        var v = Proc.Run(Path.Combine(tools.BuildTools!, "apksigner.bat"), ["verify", "--verbose", outApk], env: env);
        foreach (var l in v.Lines.Where(l => l.StartsWith("Verifi"))) Console.WriteLine(l);
        Console.WriteLine($"apksigner verify exit={v.ExitCode}");
        return v.ExitCode;
    }

    public static int Run(string[] a)
    {
        var root = Path.GetFullPath(a[1]);
        var template = Path.GetFullPath(a[2]);
        bool accepted = a.Contains("--aceito-licenca");
        Directory.CreateDirectory(root);
        // TEM que vir antes de qualquer uso do AppEnv
        Environment.SetEnvironmentVariable("MMT_ROOT", root);
        Environment.SetEnvironmentVariable("MMT_ISOLATED", "1");
        Environment.SetEnvironmentVariable("ANDROID_HOME", null);
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", null);

        Fs.CopyDir(template, AppEnv.TemplateDir);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        void Log(string l) => Console.WriteLine($"[{sw.Elapsed:mm\\:ss}] {l}");

        var plan = EnvSetup.Plan();
        foreach (var s in plan) Log($"plano: {s.Id}  {EnvSetup.FormatBytes(s.Bytes)}  {s.Title}");
        try { EnvSetup.RunAsync(plan, accepted, Log, CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception e) { Log("ERRO NO SETUP: " + e.Message); return 2; }

        Log("---- conferencia");
        AppEnv.ResetCache();
        var items = EnvCheck.Check();
        foreach (var i in items) Log($"{i.Level,-5} {i.Name}: {i.Detail}");
        var left = EnvSetup.Plan();
        Log($"plano depois do setup: {left.Count} passo(s) {string.Join(",", left.Select(s => s.Id))}");
        Log($"java = {AppEnv.FindJava()}");
        Log($"sdk  = {AppEnv.FindSdk()}");
        Log($"adb  = {AppEnv.FindAdb()}");
        bool ok = left.Count == 0 && !items.Any(i => i.Level == Level.Err);
        Log(ok ? "SETUP OK" : "SETUP INCOMPLETO");
        return ok ? 0 : 1;
    }
}
