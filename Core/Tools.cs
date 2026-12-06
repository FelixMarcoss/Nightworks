using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

/// <summary>Ferramentas do pacote (tools/, template/), do ambiente portatil (env/) e do PC (JDK, Android SDK, adb).</summary>
public static class AppEnv
{
    /// <summary>Raiz do pacote: a pasta do .exe (ou a primeira acima dela que tenha template/ e tools/, para rodar do IDE).</summary>
    public static string Root { get; } = Environment.GetEnvironmentVariable("MMT_ROOT") is { Length: > 0 } r ? r : FindRoot();
    public static string ToolsDir => Path.Combine(Root, "tools");
    public static string TemplateDir => Path.Combine(Root, "template");
    public static string WorkDir => Path.Combine(Root, "work");
    public static string SettingsFile => Path.Combine(Root, "gui_settings.json");

    /// <summary>Ambiente portatil: JDK e Android SDK que o proprio app baixa (apagar a pasta env\ desinstala tudo).</summary>
    public static string EnvDir => Path.Combine(Root, "env");
    public static string PortableJdkDir => Path.Combine(EnvDir, "jdk");
    public static string PortableSdkDir => Path.Combine(EnvDir, "sdk");

    /// <summary>So para testes: MMT_ISOLATED=1 ignora o JDK/SDK instalados no PC e usa apenas o ambiente portatil.</summary>
    static bool Isolated => Environment.GetEnvironmentVariable("MMT_ISOLATED") is { Length: > 0 };

    static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        for (var x = d; x != null; x = x.Parent)
        {
            if (HasPackage(x.FullName)) return x.FullName;
            // rodando do codigo-fonte (clone do repositorio): template\ fica na raiz; tools\, env\ e work\ sao criados ali (ignorados pelo git)
            if (Directory.Exists(Path.Combine(x.FullName, "template")) && File.Exists(Path.Combine(x.FullName, "ModMenuTool.csproj"))) return x.FullName;
        }
        return d.FullName;
    }

    static bool HasPackage(string dir) =>
        Directory.Exists(Path.Combine(dir, "template")) && Directory.Exists(Path.Combine(dir, "tools"));

    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string DebugKeystore => Path.Combine(Home, ".android", "debug.keystore");

    // ---------------------------------------------------------------- JDK
    static readonly Dictionary<string, int?> JavaMajors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Esquece o que foi descoberto (depois de instalar um JDK/SDK).</summary>
    public static void ResetCache() { lock (JavaMajors) JavaMajors.Clear(); }

    static int? MajorOf(string java)
    {
        lock (JavaMajors)
        {
            if (!JavaMajors.TryGetValue(java, out var v)) JavaMajors[java] = v = EnvCheck.JavaMajor(java);
            return v;
        }
    }

    /// <summary>Primeiro java 17+ (Android Studio, JAVA_HOME, JDK portatil, PATH); se nenhum for 17+, o primeiro que existir.</summary>
    public static string? FindJava()
    {
        var cands = new List<string>();
        if (!Isolated)
        {
            var jbr = Environment.GetEnvironmentVariable("ANDROID_STUDIO_JBR");
            if (!string.IsNullOrEmpty(jbr)) cands.Add(Path.Combine(jbr, "bin", "java.exe"));
            var pf = Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files";
            cands.Add(Path.Combine(pf, "Android", "Android Studio", "jbr", "bin", "java.exe"));
            var jh = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(jh)) cands.Add(Path.Combine(jh, "bin", "java.exe"));
        }
        cands.Add(Path.Combine(PortableJdkDir, "bin", "java.exe"));
        if (!Isolated && FindOnPath("java.exe") is { } onPath) cands.Add(onPath);

        string? first = null;
        foreach (var c in cands)
        {
            if (!File.Exists(c)) continue;
            first ??= c;
            if (MajorOf(c) >= 17) return c;
        }
        return first;
    }

    public static string? FindOnPath(string exe)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { var p = Path.Combine(dir.Trim('"'), exe); if (File.Exists(p)) return p; } catch { }
        }
        return null;
    }

    // ---------------------------------------------------------------- Android SDK
    /// <summary>O SDK tem tudo o que o template precisa (build-tools, adb, plataforma, NDK e CMake nas versoes do build.gradle)?</summary>
    public static bool SdkComplete(string sdk)
    {
        var need = EnvCheck.GradleRequirements();
        var bt = LatestBuildTools(sdk);
        if (bt == null || !File.Exists(Path.Combine(bt, "zipalign.exe")) || !File.Exists(Path.Combine(bt, "apksigner.bat"))) return false;
        if (need.TryGetValue("buildTools", out var btv) && !File.Exists(Path.Combine(sdk, "build-tools", btv, "zipalign.exe"))) return false;
        if (!File.Exists(Path.Combine(sdk, "platform-tools", "adb.exe"))) return false;
        foreach (var (key, sub) in new[] { ("ndk", "ndk"), ("cmake", "cmake") })
            if (need.TryGetValue(key, out var v) && !Directory.Exists(Path.Combine(sdk, sub, v))) return false;
        if (need.TryGetValue("compileSdk", out var cs) && !Directory.Exists(Path.Combine(sdk, "platforms", $"android-{cs}"))) return false;
        return true;
    }

    /// <summary>Um SDK completo (do PC ou o portatil); senao o portatil se ja existir (e o que o app esta montando); senao o primeiro do PC.</summary>
    public static string? FindSdk()
    {
        var cands = new List<string>();
        if (!Isolated)
        {
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            foreach (var c in new[] { Environment.GetEnvironmentVariable("ANDROID_HOME"),
                                      Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                                      Path.Combine(local, "Android", "Sdk") })
                if (!string.IsNullOrEmpty(c) && Directory.Exists(c)) cands.Add(c);
        }
        if (Directory.Exists(PortableSdkDir)) cands.Add(PortableSdkDir);
        foreach (var c in cands) if (SdkComplete(c)) return c;
        if (Directory.Exists(PortableSdkDir)) return PortableSdkDir;
        return cands.FirstOrDefault();
    }

    public static string? LatestBuildTools(string sdk)
    {
        var bt = Path.Combine(sdk, "build-tools");
        if (!Directory.Exists(bt)) return null;
        return Directory.GetDirectories(bt)
            .OrderBy(d => ApkText.ParseVersion(Path.GetFileName(d)), Comparer<int[]>.Create(ApkText.CompareVersion))
            .LastOrDefault();
    }

    public static string? FindAdb()
    {
        var sdk = FindSdk();
        if (sdk != null && File.Exists(Path.Combine(sdk, "platform-tools", "adb.exe")))
            return Path.Combine(sdk, "platform-tools", "adb.exe");
        return Isolated ? null : FindOnPath("adb.exe");
    }

    public static IEnumerable<string> FindFiles(string root, string pattern) =>
        Directory.Exists(root) ? Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories) : [];

    public static string? JarVersion(string java, string jar)
    {
        var r = Proc.Run(java, ["-jar", jar, "--version"], timeoutMs: 30000);
        foreach (var l in r.Lines) if (Regex.IsMatch(l, @"^\s*\d+\.\d+")) return l.Trim();
        return null;
    }

    /// <summary>Roda o adb (stdout). Vazio se nao houver adb.</summary>
    public static string Adb(IEnumerable<string> args, int timeoutMs = 15000)
    {
        var adb = FindAdb();
        if (adb == null) return "";
        try { return Proc.Run(adb, args, timeoutMs: timeoutMs).Output; } catch { return ""; }
    }
}

public record Tools(string Java, string? Apktool, string Baksmali, string? BuildTools, string? PlatformTools, string? Keystore);
