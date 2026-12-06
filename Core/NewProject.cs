using System.Text;
using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

public record GameInfo(string Package, List<string> Abis, List<string> UnityStrings, string Unity, string UnityLib,
                       string? Metadata, int? MetadataVer, string MetadataNote, List<string> Protections);

/// <summary>Port do new_project.py: mede o jogo e gera o projeto do menu a partir de template/.</summary>
public static class NewProject
{
    public static readonly string[] SupportedAbis = ["armeabi-v7a", "arm64-v8a"];
    public const uint MetadataMagic = 0xFAB11BAF;
    static readonly string[] CopyIgnoreDirs = ["build", ".cxx", ".gradle", ".idea"];

    // sem \b: a versao pode vir colada em letras (ex.: "2019.4.40f1c1" das builds chinesas)
    static readonly Regex UnityVersionRe = new(
        @"(?<![0-9.])((?:20[1-3][0-9]|[56]0{3}|5)\.[0-9]{1,2}\.[0-9]{1,3})([abfp])([0-9]{1,2})(?![0-9])", RegexOptions.Compiled);

    // ---------------------------------------------------------------- funcoes puras
    public static List<string> UnityVersionsIn(byte[] blob)
    {
        // Latin1 mapeia 1 byte -> 1 char, entao o regex roda direto sobre o binario
        var text = Encoding.Latin1.GetString(blob);
        var found = new Dictionary<string, int>();
        foreach (Match m in UnityVersionRe.Matches(text)) found[m.Value] = found.GetValueOrDefault(m.Value) + 1;
        return found.OrderByDescending(kv => kv.Value).ThenByDescending(kv => SplitUnity(kv.Key).Item1)
                    .ThenByDescending(kv => SplitUnity(kv.Key).Item2).ThenByDescending(kv => SplitUnity(kv.Key).Item3)
                    .Select(kv => kv.Key).ToList();
    }

    public static (int, int, int) SplitUnity(string version)
    {
        var m = Regex.Match(version, @"(\d+)\.(\d+)\.(\d+)");
        if (!m.Success) throw new ToolError($"versao Unity invalida: {version}");
        return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
    }

    /// <summary>Versao Unity -> (UNITY_VER, UNITY_PATCH_VER, observacao), pela tabela do GlobalSettings.hpp do BNM.</summary>
    public static (int Code, int Patch, string Note) UnityVerCode(string version)
    {
        var (major, minor, patch) = SplitUnity(version);
        var note = "tabela do GlobalSettings.hpp";
        int code;
        if (major == 5)
        {
            if (minor != 6) throw new ToolError($"Unity {version}: o BNM so suporta 5.6.x na serie 5.");
            code = 56;
        }
        else if (major == 2017) code = minor == 1 ? 171 : 172;
        else if (major == 2018) code = minor switch { 1 => 181, 2 => 182, _ => 183 };
        else if (major == 2019) code = minor <= 2 ? 191 : minor == 3 ? 193 : 194;
        else if (major == 2020) code = minor == 1 ? 201 : (minor == 2 || patch <= 19) ? 202 : 203;
        else if (major == 2021)
        {
            code = minor switch { 1 => 211, 2 => 212, _ => 213 };
            if (minor == 1) note += "; 2021.1 usa UNITY_PATCH_VER (>=24 muda o layout)";
        }
        else if (major == 2022) code = minor == 1 ? 221 : 222;
        else if (major == 2023) code = minor == 1 ? 231 : 232;
        else if (major >= 6000)
        {
            code = 232;
            note = "Unity 6 (6000.x) e da linha 2023.3 -> 232, o maior valor deste BNM ('2023.2.x+'). Confirme nos logs ByNameModding que o BNM carregou.";
        }
        else throw new ToolError($"Unity {version}: fora da tabela do BNM (5.6 a 2023.2+/6000).");
        return (code, patch, note);
    }

    public static string ApplyUnityVer(string settings, int code, int patch)
    {
        var lines = settings.Split('\n');
        int target = -1;
        var rx = new Regex(@"^(\s*)(//\s*)?#define UNITY_VER (\d+)\b(.*)$");
        for (int i = 0; i < lines.Length; i++)
        {
            var m = rx.Match(lines[i].TrimEnd('\r'));
            if (!m.Success) continue;
            var cr = lines[i].EndsWith('\r') ? "\r" : "";
            var (indent, num, rest) = (m.Groups[1].Value, m.Groups[3].Value, m.Groups[4].Value);
            if (int.Parse(num) == code) { lines[i] = $"{indent}#define UNITY_VER {num}{rest}{cr}"; target = i; }
            else lines[i] = $"{indent}//#define UNITY_VER {num}{rest}{cr}";
        }
        if (target < 0) throw new ToolError($"UNITY_VER {code} nao existe no GlobalSettings.hpp deste BNM.");
        var text = string.Join("\n", lines);
        var prx = new Regex(@"^(\s*#define UNITY_PATCH_VER )\d+", RegexOptions.Multiline);
        if (!prx.IsMatch(text)) throw new ToolError("UNITY_PATCH_VER nao encontrado no GlobalSettings.hpp.");
        return prx.Replace(text, m => m.Groups[1].Value + patch, 1);
    }

    public static string ApplyAbiFilters(string gradle, IEnumerable<string> abis)
    {
        var rx = new Regex(@"(abiFilters\s+)[^\r\n]+");
        if (!rx.IsMatch(gradle)) throw new ToolError("abiFilters nao encontrado no app/build.gradle do template.");
        var value = string.Join(", ", abis.Select(a => $"'{a}'"));
        return rx.Replace(gradle, m => m.Groups[1].Value + value, 1);
    }

    public static string ApplyRootName(string settingsGradle, string name)
    {
        var rx = new Regex("rootProject\\.name\\s*=\\s*\"[^\"]*\"");
        if (!rx.IsMatch(settingsGradle)) throw new ToolError("rootProject.name nao encontrado no settings.gradle do template.");
        return rx.Replace(settingsGradle, $"rootProject.name = \"{name}\"");
    }

    public static string XmlEscape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("'", "\\'");

    public static string ApplyAppName(string stringsXml, string label)
    {
        var rx = new Regex("(<string name=\"app_name\">)[^<]*(</string>)");
        if (!rx.IsMatch(stringsXml)) throw new ToolError("app_name nao encontrado no strings.xml do template.");
        return rx.Replace(stringsXml, m => m.Groups[1].Value + XmlEscape(label) + m.Groups[2].Value, 1);
    }

    public static string CString(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    public static string RenderGameConfig(string name, string package, string unity) =>
        "//\n// GameConfig.h - identidade do jogo alvo. GERADO pela ferramenta (pode editar a mao).\n" +
        "//======================================================================================================================\n" +
        "#pragma once\n\n" +
        $"#define GAME_NAME          {CString(name)}\n" +
        $"#define GAME_PACKAGE       {CString(package)}\n" +
        $"#define GAME_UNITY_VERSION {CString(unity)}\n" +
        "#define GAME_MENU_TITLE    GAME_NAME \" - Mod Menu\"\n";

    public static string SdkDirProperty(string sdk) => "sdk.dir=" + sdk.Replace("\\", "\\\\").Replace(":", "\\:") + "\n";

    public static string Slugify(string name)
    {
        var s = Regex.Replace(name, "[^A-Za-z0-9]+", "_").Trim('_');
        return s.Length > 0 ? s : "game";
    }

    public static (int? Version, string Note) MetadataVersion(byte[] head)
    {
        if (head.Length < 8) return (null, "arquivo curto demais");
        var magic = BitConverter.ToUInt32(head, 0);
        if (magic != MetadataMagic)
            return (null, $"magic 0x{magic:X8} != 0x{MetadataMagic:X8} (criptografado/ofuscado: Il2CppDumper direto nao vai ler)");
        return (BitConverter.ToInt32(head, 4), "ok");
    }

    // ---------------------------------------------------------------- leitura do jogo
    public static GameInfo ReadGame(string apkDir)
    {
        var manifestPath = Path.Combine(apkDir, "AndroidManifest.xml");
        if (!File.Exists(manifestPath)) throw new ToolError($"AndroidManifest.xml nao encontrado em {apkDir} (descompilou com apktool?)");
        var manifest = ApkText.ReadText(manifestPath);
        var package = ApkText.ManifestPackage(manifest) ?? "";

        var lib = Path.Combine(apkDir, "lib");
        var abis = Directory.Exists(lib)
            ? Directory.GetDirectories(lib).Where(d => File.Exists(Path.Combine(d, "libunity.so"))).Select(Path.GetFileName!).OrderBy(x => x).ToList()
            : [];
        if (abis.Count == 0) throw new ToolError("nenhum lib/<abi>/libunity.so: isso e um jogo Unity? (ou foi descompilado com -r/-s?)");
        var usable = SupportedAbis.Where(a => abis.Contains(a)).ToList();
        if (usable.Count == 0) throw new ToolError($"o jogo so tem [{string.Join(", ", abis)}]; a ShadowHook so suporta [{string.Join(", ", SupportedAbis)}].");

        var unityLib = Path.Combine(lib, usable[^1], "libunity.so");
        var strings = UnityVersionsIn(File.ReadAllBytes(unityLib));
        if (strings.Count == 0) throw new ToolError($"nenhuma versao Unity encontrada em {unityLib}.");

        var meta = Path.Combine(apkDir, "assets", "bin", "Data", "Managed", "Metadata", "global-metadata.dat");
        int? mver; string mnote;
        if (File.Exists(meta))
        {
            var head = new byte[8];
            using (var f = File.OpenRead(meta)) _ = f.Read(head, 0, 8);
            (mver, mnote) = MetadataVersion(head);
        }
        else (mver, mnote) = (null, "global-metadata.dat nao esta no caminho padrao (pode estar renomeado/embutido)");

        return new GameInfo(package, usable, strings, strings[0], unityLib, File.Exists(meta) ? meta : null, mver, mnote,
                            ApkText.DetectPairip(manifest, apkDir));
    }

    public static string RenderGameInfo(string name, string apkDir, GameInfo i, int code, int patch, string note)
    {
        var prot = i.Protections.Count > 0
            ? "**SIM**: " + string.Join("; ", i.Protections) + ". Re-assinado, o jogo fecha antes do menu carregar; este template nao contorna."
            : "nao detectado";
        var others = i.UnityStrings.Count > 1 ? string.Join(", ", i.UnityStrings.Skip(1).Select(s => $"`{s}`")) : "-";
        var rel = Path.GetRelativePath(apkDir, i.UnityLib).Replace('\\', '/');
        return $"""
            # {name} - dados medidos pela ferramenta

            | Item | Valor | Origem |
            |---|---|---|
            | Pasta do jogo | `{apkDir}` | argumento |
            | Pacote | `{(i.Package.Length > 0 ? i.Package : "(nao encontrado)")}` | AndroidManifest.xml |
            | ABIs usadas | {string.Join(", ", i.Abis)} | `lib/*/libunity.so` ∩ ABIs da ShadowHook |
            | Versao Unity | `{i.Unity}` | string em `{rel}` |
            | Outras strings de versao | {others} | mesmo arquivo |
            | `UNITY_VER` / `UNITY_PATCH_VER` | {code} / {patch} | {note} |
            | global-metadata.dat | versao {(i.MetadataVer?.ToString() ?? "?")} ({i.MetadataNote}) | primeiros 8 bytes |
            | Anti-tamper | {prot} | manifest / lib / smali |

            ## Proximos passos
            1. Gere o dump na aba Dump (libil2cpp.so + global-metadata.dat desta pasta).
            2. Mods (BNM, estilo LGL) em `app/src/main/cpp/includes/Mods.h`, com nomes do dump; aparencia do menu em `MenuUI.h`.
            3. Instale pelo passo 2 e use **Atualizar mods** a cada mudanca de codigo.
            4. Confira no log: `BNM pronto`, `Alvo ...: hook OK`, sem `ShadowHook init falhou` / `Input hook failed`.

            """.Replace("\r\n", "\n");
    }

    // ---------------------------------------------------------------- gerar o projeto
    public static void Create(string apkDir, string name, string outDir, Log log, string? forceUnity = null)
    {
        apkDir = Path.GetFullPath(apkDir);
        var template = AppEnv.TemplateDir;
        if (!File.Exists(Path.Combine(template, "app", "src", "main", "cpp", "includes", "GameConfig.h")))
            throw new ToolError($"template invalido: {template}");
        outDir = Path.GetFullPath(outDir);
        Directory.CreateDirectory(Path.GetDirectoryName(outDir)!);
        if (Directory.Exists(outDir)) throw new ToolError($"{outDir} ja existe; escolha outro nome ou apague a pasta antiga.");

        var info = ReadGame(apkDir);
        if (forceUnity != null) info = info with { Unity = forceUnity };
        var (code, patch, note) = UnityVerCode(info.Unity);

        log.Info($"jogo        = {name}  ({info.Package})");
        log.Info($"Unity       = {info.Unity}  -> UNITY_VER {code}, UNITY_PATCH_VER {patch}");
        if (info.UnityStrings.Count > 1) log.Info($"  (outras strings no libunity.so: {string.Join(", ", info.UnityStrings.Skip(1))})");
        log.Info($"ABIs        = {string.Join(", ", info.Abis)}");
        log.Info(info.MetadataVer != null ? $"metadata    = v{info.MetadataVer}  ({info.MetadataNote})" : $"metadata    = ? ({info.MetadataNote})");
        if (info.Protections.Count > 0) log.Warn("ANTI-TAMPER: " + string.Join("; ", info.Protections));

        CopyTemplate(template, outDir);
        try
        {
            var cpp = Path.Combine(outDir, "app", "src", "main", "cpp");
            var gs = Path.Combine(cpp, "third_party", "ByNameModding", "include", "BNM", "UserSettings", "GlobalSettings.hpp");
            ApkText.WriteText(gs, ApplyUnityVer(ApkText.ReadText(gs), code, patch));
            ApkText.WriteText(Path.Combine(cpp, "includes", "GameConfig.h"), RenderGameConfig(name, info.Package, info.Unity));
            var bg = Path.Combine(outDir, "app", "build.gradle");
            ApkText.WriteText(bg, ApplyAbiFilters(ApkText.ReadText(bg), info.Abis));
            var sg = Path.Combine(outDir, "settings.gradle");
            ApkText.WriteText(sg, ApplyRootName(ApkText.ReadText(sg), $"{name} Menu"));
            var sx = Path.Combine(outDir, "app", "src", "main", "res", "values", "strings.xml");
            ApkText.WriteText(sx, ApplyAppName(ApkText.ReadText(sx), $"{name} Menu"));
            var sdk = AppEnv.FindSdk();
            if (sdk != null) ApkText.WriteText(Path.Combine(outDir, "local.properties"), SdkDirProperty(sdk));
            else log.Warn("Android SDK nao encontrado; crie local.properties com sdk.dir=... ou abra no Android Studio.");
            ApkText.WriteText(Path.Combine(outDir, "GAME_INFO.md"), RenderGameInfo(name, apkDir, info, code, patch, note));
        }
        catch { Fs.DeleteDir(outDir); throw; }

        log.Ok($"projeto criado: {outDir}");
        log.Info("proximo: escreva os seus mods em app/src/main/cpp/includes/Mods.h (veja GAME_INFO.md)");
    }

    static void CopyTemplate(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
        {
            var n = Path.GetFileName(f);
            if (n == "local.properties" || n.EndsWith(".iml")) continue;
            File.Copy(f, Path.Combine(dst, n), true);
        }
        foreach (var d in Directory.GetDirectories(src))
        {
            if (CopyIgnoreDirs.Contains(Path.GetFileName(d))) continue;
            CopyTemplate(d, Path.Combine(dst, Path.GetFileName(d)));
        }
    }
}
