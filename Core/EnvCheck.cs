using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

public enum Level { Ok, Warn, Err, Info }

public record Item(Level Level, string Name, string Detail);

/// <summary>Port do env_check.py: o que a ferramenta precisa num PC novo e o que falta.</summary>
public static class EnvCheck
{
    public static Dictionary<string, string> GradleRequirements()
    {
        var o = new Dictionary<string, string>();
        var g = Path.Combine(AppEnv.TemplateDir, "app", "build.gradle");
        var t = File.Exists(g) ? File.ReadAllText(g) : "";
        foreach (var (key, rx) in new[] { ("ndk", @"ndkVersion\s+'([^']+)'"), ("cmake", @"cmake\s*\{[^}]*?version\s+'([^']+)'"), ("compileSdk", @"compileSdk\s+(\d+)"), ("buildTools", @"buildToolsVersion\s+'([^']+)'") })
        {
            var m = Regex.Match(t, rx, RegexOptions.Singleline);
            if (m.Success) o[key] = m.Groups[1].Value;
        }
        var w = Path.Combine(AppEnv.TemplateDir, "gradle", "wrapper", "gradle-wrapper.properties");
        if (File.Exists(w))
        {
            var m = Regex.Match(File.ReadAllText(w), @"gradle-([\d.]+)-");
            if (m.Success) o["gradle"] = m.Groups[1].Value;
        }
        return o;
    }

    public static int? JavaMajor(string java)
    {
        try
        {
            var r = Proc.Run(java, ["-version"], timeoutMs: 20000);
            var m = Regex.Match(r.Output, "version \"(\\d+)(?:\\.(\\d+))?");
            if (!m.Success) return null;
            return m.Groups[1].Value == "1" && m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : int.Parse(m.Groups[1].Value);
        }
        catch { return null; }
    }

    public static string FixKeystore(string java)
    {
        var ks = AppEnv.DebugKeystore;
        Directory.CreateDirectory(Path.GetDirectoryName(ks)!);
        var keytool = Path.Combine(Path.GetDirectoryName(java)!, "keytool.exe");
        var r = Proc.Run(keytool, ["-genkeypair", "-keystore", ks, "-storepass", "android", "-alias", "androiddebugkey", "-keypass", "android",
            "-keyalg", "RSA", "-keysize", "2048", "-validity", "10000", "-dname", "CN=Android Debug,O=Android,C=US"]);
        return r.ExitCode == 0 && File.Exists(ks) ? "criado" : "falhou: " + r.Output.Trim()[..Math.Min(200, r.Output.Trim().Length)];
    }

    public static List<Item> Check(bool fix = false)
    {
        var o = new List<Item>();
        o.Add(TemplateResource.IsPresent
            ? new(Level.Ok, "template", AppEnv.TemplateDir)
            : new(Level.Err, "template", L.S($"ausente em {AppEnv.TemplateDir}", $"missing in {AppEnv.TemplateDir}")));
        var java = AppEnv.FindJava();
        if (java == null) o.Add(new(Level.Err, "JDK", L.S("nao encontrado: use \"Configurar ambiente\" (baixa um JDK portatil) ou instale o Android Studio", "not found: use \"Set up environment\" (downloads a portable JDK) or install Android Studio")));
        else
        {
            var major = JavaMajor(java);
            var ok = major >= 17;
            o.Add(new(ok ? Level.Ok : Level.Err, "JDK", $"{java} (Java {major?.ToString() ?? "?"})" + (ok ? "" : ": precisa 17+")));
        }

        var need = GradleRequirements();
        var sdk = AppEnv.FindSdk();
        if (sdk == null) o.Add(new(Level.Err, "Android SDK", L.S("nao encontrado: use \"Configurar ambiente\" (baixa o Android SDK portatil) ou instale o Android Studio", "not found: use \"Set up environment\" (downloads a portable Android SDK) or install Android Studio")));
        else
        {
            o.Add(new(Level.Ok, "Android SDK", sdk));
            var bt = need.TryGetValue("buildTools", out var btv) ? Path.Combine(sdk, "build-tools", btv) : AppEnv.LatestBuildTools(sdk);
            var good = bt != null && File.Exists(Path.Combine(bt, "zipalign.exe")) && File.Exists(Path.Combine(bt, "apksigner.bat"));
            o.Add(new(good ? Level.Ok : Level.Err, "build-tools", good ? $"{Path.GetFileName(bt)} (zipalign + apksigner)" : L.S("ausente: use \"Configurar ambiente\"", "missing: use \"Set up environment\"")));
            var adb = File.Exists(Path.Combine(sdk, "platform-tools", "adb.exe"));
            o.Add(new(adb ? Level.Ok : Level.Err, "platform-tools (adb)", adb ? "ok" : L.S("ausente: use \"Configurar ambiente\"", "missing: use \"Set up environment\"")));
            foreach (var (key, sub, label) in new[] { ("ndk", "ndk", "NDK"), ("cmake", "cmake", "CMake") })
                if (need.TryGetValue(key, out var v))
                {
                    var present = Directory.Exists(Path.Combine(sdk, sub, v));
                    o.Add(new(present ? Level.Ok : Level.Err, $"{label} {v}", present ? "ok" : L.S($"ausente (versao {v}): use \"Configurar ambiente\"", $"missing (version {v}): use \"Set up environment\"")));
                }
            if (need.TryGetValue("compileSdk", out var cs))
            {
                var present = Directory.Exists(Path.Combine(sdk, "platforms", $"android-{cs}"));
                o.Add(new(present ? Level.Ok : Level.Err, L.S($"Plataforma android-{cs}", $"Platform android-{cs}"), present ? "ok" : L.S("ausente: use \"Configurar ambiente\"", "missing: use \"Set up environment\"")));
            }
        }

        foreach (var (rx, label) in new[] { ("apktool*.jar", "apktool"), ("baksmali*.jar", "baksmali"), ("APKEditor*.jar", "APKEditor") })
        {
            var jars = Injector.FindJars([AppEnv.ToolsDir], rx);
            if (jars.Count == 0) o.Add(new(Level.Err, label, L.S($"ausente em {AppEnv.ToolsDir} (use \"Configurar ambiente\")", $"missing in {AppEnv.ToolsDir} (use \"Set up environment\")")));
            else if (label == "apktool" && java != null) o.Add(new(Level.Ok, label, $"{AppEnv.JarVersion(java, jars[0]) ?? "?"} ({Path.GetFileName(jars[0])})"));
            else o.Add(new(Level.Ok, label, Path.GetFileName(jars[0])));
        }
        var dumper = Il2CppDump.FindDumperExe();
        o.Add(new(dumper != null ? Level.Ok : Level.Err, "Il2CppDumper (console)", dumper != null ? "ok" : L.S($"ausente em {Path.Combine(AppEnv.ToolsDir, "il2cppdumper")} (use \"Configurar ambiente\")", $"missing in {Path.Combine(AppEnv.ToolsDir, "il2cppdumper")} (use \"Set up environment\")")));

        var ks = AppEnv.DebugKeystore;
        if (File.Exists(ks)) o.Add(new(Level.Ok, "debug.keystore", ks));
        else if (fix && java != null) { var res = FixKeystore(java); o.Add(new(res == "criado" ? Level.Ok : Level.Err, "debug.keystore", $"{ks} ({res})")); }
        else o.Add(new(Level.Warn, "debug.keystore", L.S("ausente: sera criado ao verificar pelo botao da janela", "missing: it will be created when you check from the window button")));

        if (need.TryGetValue("gradle", out var gv))
        {
            var dists = Path.Combine(AppEnv.Home, ".gradle", "wrapper", "dists");
            var cached = Directory.Exists(dists) && Directory.GetDirectories(dists, $"gradle-{gv}-*").Length > 0;
            o.Add(new(cached ? Level.Ok : Level.Info, $"Gradle {gv}", cached ? L.S("em cache", "cached") : L.S("sera baixado na 1a compilacao (precisa de internet; as dependencias Maven tambem)", "will be downloaded on the first build (needs internet, as do the Maven dependencies)")));
        }
        return o;
    }
}
