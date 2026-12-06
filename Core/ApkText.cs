using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

/// <summary>Funcoes puras (sem disco nem ferramentas): indices smali/dex, manifesto, smali da activity, apktool.</summary>
public static class ApkText
{
    public const string StartSmali = "invoke-static {p0}, Lorg/muffin/imgui/muffin/Muffin;->start(Landroid/content/Context;)V";
    public const string ServiceName = "org.muffin.imgui.muffin.MuffinService";
    public const string MenuPackage = "org/muffin";
    public static readonly string[] CopyPackages =
        ["org/muffin/imgui/muffin", "org/muffin/imgui/StringFog.smali", "com/github/megatronking/stringfog"];
    public static readonly string[] ModSoNames = ["libimgui.so", "libshadowhook.so"];
    public static readonly HashSet<string> ModOnlySoNames = ["libimgui.so", "libshadowhook.so", "libshadowhook_nothing.so"];
    public const string OverlayPermission = "android.permission.SYSTEM_ALERT_WINDOW";
    public static readonly Regex LogPattern =
        new(@"MUFFIN|ByNameModding|shadowhook_tag|libpairipcore|Abort message|FATAL EXCEPTION|has died");

    /// <summary>"smali" -> 1, "smali_classes3" -> 3, outro -> 0.</summary>
    public static int SmaliIndex(string name)
    {
        if (name == "smali") return 1;
        var m = Regex.Match(name, @"^smali_classes(\d+)$");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    /// <summary>"classes.dex" -> 1, "classes4.dex" -> 4, outro -> 0.</summary>
    public static int DexIndex(string name)
    {
        var m = Regex.Match(name, @"^classes(\d*)\.dex$");
        if (!m.Success) return 0;
        return m.Groups[1].Value.Length > 0 ? int.Parse(m.Groups[1].Value) : 1;
    }

    public static string SmaliDirName(int index) => index == 1 ? "smali" : $"smali_classes{index}";

    public static int[] ParseVersion(string text)
    {
        var m = Regex.Match(text, @"^\s*(\d+(?:\.\d+)*)");
        return m.Success ? m.Groups[1].Value.Split('.').Select(int.Parse).ToArray() : [];
    }

    public static int CompareVersion(int[] a, int[] b)
    {
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    /// <summary>Escolhe o apktool: mesma versao do apktool.yml > mesmo major (o mais novo) > o mais novo. -> (jar, motivo)</summary>
    public static (string? Jar, string Why) PickApktool(IReadOnlyDictionary<string, string> candidates, string? wanted)
    {
        if (candidates.Count == 0) return (null, "nenhum apktool encontrado");
        var byNewest = candidates.OrderBy(kv => ParseVersion(kv.Value), Comparer<int[]>.Create(CompareVersion)).ToList();
        if (!string.IsNullOrEmpty(wanted))
        {
            foreach (var kv in candidates) if (kv.Value == wanted) return (kv.Key, $"versao exata {kv.Value}");
            var major = ParseVersion(wanted).Take(1).ToArray();
            var same = byNewest.Where(kv => ParseVersion(kv.Value).Take(1).SequenceEqual(major)).ToList();
            if (same.Count > 0) return (same[^1].Key, $"mesmo major ({same[^1].Value}, pasta feita com {wanted})");
            return (byNewest[^1].Key, $"SEM versao {wanted.Split('.')[0]}.x; usando {byNewest[^1].Value} (o rebuild pode falhar)");
        }
        return (byNewest[^1].Key, $"mais novo ({byNewest[^1].Value})");
    }

    /// <summary>Nome da activity (ou activity-alias -> targetActivity) com MAIN + LAUNCHER.</summary>
    public static string? FindLauncherActivity(string manifest)
    {
        foreach (Match m in Regex.Matches(manifest, @"<(activity|activity-alias)\b([^>]*?)(/>|>(.*?)</\1>)", RegexOptions.Singleline))
        {
            var body = m.Groups[4].Value;
            if (body.Contains("android.intent.action.MAIN") && body.Contains("android.intent.category.LAUNCHER"))
            {
                var key = m.Groups[1].Value == "activity-alias" ? "targetActivity" : "name";
                var a = Regex.Match(m.Groups[2].Value, $"android:{key}=\"([^\"]+)\"");
                if (a.Success) return a.Groups[1].Value;
            }
        }
        return null;
    }

    public static string? ManifestPackage(string manifest)
    {
        var m = Regex.Match(manifest, "<manifest\\b[^>]*\\bpackage=\"([^\"]+)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string QualifyClass(string name, string? package)
    {
        if (name.StartsWith('.') && package != null) return package + name;
        if (!name.Contains('.') && package != null) return $"{package}.{name}";
        return name;
    }

    /// <summary>Adiciona a permissao de overlay e o service do menu. -> (texto, mudancas)</summary>
    public static (string Text, List<string> Changes) PatchManifest(string manifest, string serviceName = ServiceName)
    {
        var changes = new List<string>();
        var nl = manifest.Contains("\r\n") ? "\r\n" : "\n";
        if (!manifest.Contains(OverlayPermission))
        {
            var perm = $"    <uses-permission android:name=\"{OverlayPermission}\"/>{nl}";
            var rx = new Regex(@"(<manifest\b[^>]*>\s*?\r?\n)");
            if (!rx.IsMatch(manifest)) throw new ToolError("nao achei a tag <manifest> pra inserir a permissao.");
            manifest = rx.Replace(manifest, m => m.Groups[1].Value + perm, 1);
            changes.Add($"+ uses-permission {OverlayPermission}");
        }
        if (!manifest.Contains(serviceName))
        {
            var svc = $"        <service android:name=\"{serviceName}\" android:enabled=\"true\" " +
                      $"android:exported=\"false\" android:stopWithTask=\"true\"/>{nl}    ";
            var rx = new Regex("(</application>)");
            if (!rx.IsMatch(manifest)) throw new ToolError("nao achei </application> pra inserir o <service>.");
            manifest = rx.Replace(manifest, m => svc + m.Groups[1].Value, 1);
            changes.Add($"+ service {serviceName}");
        }
        return (manifest, changes);
    }

    /// <summary>Insere a chamada logo depois do primeiro invoke-super ...->onCreate(Bundle). Status: injected | present | no-super.</summary>
    public static (string Text, string Status) InjectStartCall(string smali, string startLine = StartSmali)
    {
        if (smali.Contains(startLine)) return (smali, "present");
        var nl = smali.Contains("\r\n") ? "\r\n" : "\n";
        var lines = smali.Split(nl).ToList();
        var rx = new Regex(@"invoke-super(/range)?\s.*->onCreate\(Landroid/os/Bundle;\)V");
        for (int i = 0; i < lines.Count; i++)
        {
            if (!rx.IsMatch(lines[i])) continue;
            var indent = Regex.Match(lines[i], @"^\s*").Value;
            lines.InsertRange(i + 1, ["", indent + startLine]);
            return (string.Join(nl, lines), "injected");
        }
        return (smali, "no-super");
    }

    public static List<string> DetectPairip(string manifest, string apkDir)
    {
        var hits = new List<string>();
        if (manifest.Contains("com.pairip.")) hits.Add("PairIP no manifest (com.pairip.*)");
        var lib = Path.Combine(apkDir, "lib");
        if (Directory.Exists(lib) && Directory.GetDirectories(lib).Any(d => File.Exists(Path.Combine(d, "libpairipcore.so"))))
            hits.Add("lib/*/libpairipcore.so");
        if (Directory.GetDirectories(apkDir).Any(d => SmaliIndex(Path.GetFileName(d)) > 0 &&
                                                       Directory.Exists(Path.Combine(d, "com", "pairip"))))
            hits.Add("smali com/pairip (SignatureCheck/VMRunner)");
        return hits;
    }

    // ---- texto: CRLF preservado, utf-8 sem BOM (apktool/smali quebram com BOM) ----
    public static string ReadText(string path) => File.ReadAllText(path, new System.Text.UTF8Encoding(false));
    public static void WriteText(string path, string text) => File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
}
