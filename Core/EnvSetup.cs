using System.IO.Compression;

namespace ModMenuTool.Core;

/// <summary>Um arquivo grande do ambiente (versao, URL e SHA-256 fixos).</summary>
public record Pkg(string Name, string Version, string Url, string Sha256, long Size);

/// <summary>
/// Setup inicial automatico: deixa o PC pronto sem o usuario instalar nada a mao. Tudo vai para a pasta do exe:
/// tools\ (apktool, baksmali, APKEditor, Il2CppDumper), env\jdk (JDK) e env\sdk (Android SDK: build-tools, adb, plataforma, NDK, CMake).
/// O JDK e as command-line tools vem com URL e SHA-256 fixos; os pacotes do SDK sao baixados e conferidos pelo proprio sdkmanager do Google.
/// </summary>
public static class EnvSetup
{
    public static readonly Pkg Jdk = new("JDK (Temurin)", "21.0.13.1+2",
        "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/OpenJDK21U-jdk_x64_windows_hotspot_21.0.13.1_2.zip",
        "bbebea1469996b276683c9299c227b294f85c847039c82633218186a4ad4fbf2", 205447663);

    public static readonly Pkg CmdTools = new("Android SDK Command-line Tools", "15859902",
        "https://dl.google.com/android/repository/commandlinetools-win-15859902_latest.zip",
        "90ae805d20434428bffcb699c290860f19bb5f66a67e6b330067e3de801fb04a", 155655386);

    public const string BuildTools = "36.0.0";
    public const string TermsUrl = "https://developer.android.com/studio/terms";
    const long NeededFreeBytes = 6_000_000_000;   // ~1,3 GB de download + descompactacao (o NDK sozinho ocupa ~3 GB)

    // tamanhos de download publicados no indice do Google (repository2-3.xml): so para informar o usuario
    static readonly Dictionary<string, long> SdkSizes = new()
    {
        ["platform-tools"] = 8_188_601, ["build-tools"] = 58_699_878, ["platforms"] = 65_878_410, ["ndk"] = 748_118_221, ["cmake"] = 20_491_843,
    };

    public record Step(string Id, string Title, string Detail, long Bytes, bool NeedsLicense = false);

    public static string SdkManager => Path.Combine(AppEnv.PortableSdkDir, "cmdline-tools", "latest", "bin", "sdkmanager.bat");

    /// <summary>Pacotes que o sdkmanager deve instalar, nas versoes que o template pede (build.gradle).</summary>
    public static List<string> SdkPackages()
    {
        var need = EnvCheck.GradleRequirements();
        var p = new List<string> { "platform-tools", $"build-tools;{need.GetValueOrDefault("buildTools", BuildTools)}", $"platforms;android-{need.GetValueOrDefault("compileSdk", "36")}" };
        p.Add($"ndk;{need.GetValueOrDefault("ndk", "28.2.13676358")}");
        p.Add($"cmake;{need.GetValueOrDefault("cmake", "3.31.6")}");
        return p;
    }

    /// <summary>O que falta neste PC, na ordem em que sera instalado. Vazio = ambiente completo.</summary>
    public static List<Step> Plan()
    {
        var steps = new List<Step>();
        foreach (var a in Downloader.Missing()) steps.Add(new("tool:" + a.Name, $"{a.Name} {a.Version}", a.Source, a.Size));

        var java = AppEnv.FindJava();
        if (java == null || !(EnvCheck.JavaMajor(java) >= 17))
            steps.Add(new("jdk", $"{Jdk.Name} {Jdk.Version}", "github.com (Adoptium)", Jdk.Size));

        var sdk = AppEnv.FindSdk();
        if (sdk == null || !AppEnv.SdkComplete(sdk))
        {
            if (!File.Exists(SdkManager)) steps.Add(new("cmdline", $"{CmdTools.Name} {CmdTools.Version}", "dl.google.com", CmdTools.Size, true));
            var pk = SdkPackages();
            long bytes = pk.Sum(x => SdkSizes.GetValueOrDefault(x.Split(';')[0], 0));
            steps.Add(new("sdk", "Android SDK: " + string.Join(", ", pk), "dl.google.com", bytes, true));
        }
        return steps;
    }

    public static string FormatBytes(long b) => b >= 1_000_000_000 ? $"{b / 1e9:0.0} GB" : $"{b / 1e6:0} MB";

    // ------------------------------------------------------------------ instalacao
    /// <summary>
    /// Executa o plano. O passo do Android SDK exige <paramref name="licenseAccepted"/> = true: o usuario precisa ter lido e aceitado
    /// os termos do Android SDK/NDK (a janela do app pede isso); sem isso nada do SDK e baixado.
    /// </summary>
    public static async Task RunAsync(IReadOnlyList<Step> plan, bool licenseAccepted, Action<string> log, CancellationToken ct)
    {
        if (plan.Count == 0) return;
        if (plan.Any(s => s.NeedsLicense) && !licenseAccepted)
            throw new ToolError(L.S($"Para baixar o Android SDK/NDK é preciso aceitar os termos de uso ({TermsUrl}). Nada foi baixado.", $"To download the Android SDK/NDK you must accept the terms of use ({TermsUrl}). Nothing was downloaded."));

        Directory.CreateDirectory(AppEnv.EnvDir);
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(AppEnv.EnvDir))!).AvailableFreeSpace;
        if (plan.Any(s => s.Id is "sdk" or "jdk") && free < NeededFreeBytes)
            throw new ToolError(L.S($"Pouco espaço em disco: há {FormatBytes(free)} livres e o setup precisa de uns {FormatBytes(NeededFreeBytes)}. Libere espaço ou mova a pasta do app.", $"Not enough disk space: {FormatBytes(free)} free and setup needs about {FormatBytes(NeededFreeBytes)}. Free up space or move the app folder."));

        var tools = Downloader.Missing();
        if (plan.Any(s => s.Id.StartsWith("tool:")) && tools.Count > 0) await Downloader.DownloadAsync(tools, log, ct);

        if (plan.Any(s => s.Id == "jdk")) await InstallJdkAsync(log, ct);
        if (plan.Any(s => s.Id == "cmdline")) await InstallCmdToolsAsync(log, ct);
        if (plan.Any(s => s.Id == "sdk")) await Task.Run(() => InstallSdkPackages(log, ct), ct);

        AppEnv.ResetCache();
        var java = AppEnv.FindJava();
        if (java != null && !File.Exists(AppEnv.DebugKeystore))
        {
            var r = EnvCheck.FixKeystore(java);
            log($"debug.keystore: {r}");
        }
        log("setup concluído.");
    }

    static async Task InstallJdkAsync(Action<string> log, CancellationToken ct)
    {
        var zip = Path.Combine(AppEnv.EnvDir, ".jdk.zip");
        try
        {
            await Downloader.DownloadFileAsync($"{Jdk.Name} {Jdk.Version}", Jdk.Url, Jdk.Sha256, Jdk.Size, zip, log, ct);
            ct.ThrowIfCancellationRequested();
            log("descompactando o JDK ...");
            await Task.Run(() => ExtractTopFolder(zip, AppEnv.PortableJdkDir, "bin/java.exe"), ct);
        }
        finally { try { File.Delete(zip); } catch { } }
        log($"  JDK -> {AppEnv.PortableJdkDir}");
    }

    static async Task InstallCmdToolsAsync(Action<string> log, CancellationToken ct)
    {
        var zip = Path.Combine(AppEnv.EnvDir, ".cmdline-tools.zip");
        try
        {
            await Downloader.DownloadFileAsync($"{CmdTools.Name} {CmdTools.Version}", CmdTools.Url, CmdTools.Sha256, CmdTools.Size, zip, log, ct);
            ct.ThrowIfCancellationRequested();
            log("descompactando as command-line tools ...");
            // o zip traz "cmdline-tools\bin\sdkmanager.bat"; o sdkmanager exige a pasta "cmdline-tools\latest"
            await Task.Run(() => ExtractTopFolder(zip, Path.Combine(AppEnv.PortableSdkDir, "cmdline-tools", "latest"), "bin/sdkmanager.bat"), ct);
        }
        finally { try { File.Delete(zip); } catch { } }
        log($"  command-line tools -> {Path.Combine(AppEnv.PortableSdkDir, "cmdline-tools", "latest")}");
    }

    /// <summary>
    /// Descompacta um zip que tem UMA pasta no topo (ex.: jdk-21.../bin/java.exe) direto em <paramref name="dest"/>, sem essa pasta.
    /// Extrai primeiro numa pasta temporaria e so troca o destino se o arquivo-prova existir (nunca deixa instalacao pela metade).
    /// </summary>
    public static void ExtractTopFolder(string zip, string dest, string proof)
    {
        var tmp = dest + ".tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Directory.CreateDirectory(tmp);
        try
        {
            ZipFile.ExtractToDirectory(zip, tmp, true);                       // valida os caminhos (sem "..\")
            var inner = Directory.GetDirectories(tmp);
            var root = inner.Length == 1 && Directory.GetFiles(tmp).Length == 0 ? inner[0] : tmp;
            if (!File.Exists(Path.Combine(root, proof.Replace('/', Path.DirectorySeparatorChar))))
                throw new ToolError(L.S($"O pacote baixado não tem {proof}; nada foi instalado.", $"The downloaded package does not contain {proof}; nothing was installed."));
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            Directory.Move(root, dest);
        }
        finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
    }

    static void InstallSdkPackages(Action<string> log, CancellationToken ct)
    {
        var java = AppEnv.FindJava() ?? throw new ToolError(L.S("O JDK não foi encontrado para rodar o sdkmanager.", "The JDK needed to run sdkmanager was not found."));
        if (!File.Exists(SdkManager)) throw new ToolError(L.S($"sdkmanager não encontrado em {SdkManager}.", $"sdkmanager not found at {SdkManager}."));
        var env = new Dictionary<string, string> { ["JAVA_HOME"] = Path.GetDirectoryName(Path.GetDirectoryName(java))! };
        var sdk = AppEnv.PortableSdkDir;
        var root = "--sdk_root=" + sdk;

        log("registrando o aceite da licença do Android SDK (você aceitou na janela) ...");
        Proc.Run(SdkManager, [root, "--licenses"], env: env, ct: ct, input: string.Concat(Enumerable.Repeat("y\n", 30)));

        var pk = SdkPackages();
        log("instalando: " + string.Join(", ", pk) + " (o NDK é grande: pode levar vários minutos) ...");
        var args = new List<string> { root, "--install" }; args.AddRange(pk);
        var last = "";
        var r = Proc.Run(SdkManager, args, env: env, ct: ct, onLine: l =>
        {
            var t = l.Trim();
            if (t.Length == 0 || t == last) return;
            last = t; log("  sdkmanager: " + t);
        });
        if (r.ExitCode != 0)
        {
            var tail = string.Join("\n", r.Lines.Where(l => l.Trim().Length > 0).TakeLast(15));
            throw new ToolError(L.S($"sdkmanager falhou (exit {r.ExitCode}):\n{tail}", $"sdkmanager failed (exit {r.ExitCode}):\n{tail}"));
        }
    }
}
