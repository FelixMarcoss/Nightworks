using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

public enum InputKind { None, Folder, Apk, Bundle }

public record Device(string Serial, string State, string Model)
{
    public string Label => $"{(Model.Length > 0 ? Model : "dispositivo")} ({Serial})";
}

public record Finding(Level Level, string Message);

/// <summary>Caminhos derivados de (pasta de trabalho, nome do jogo): o mesmo layout do pacote Python.</summary>
public class GamePaths(string baseDir, string name, InputKind kind, string source)
{
    public string Base { get; } = baseDir;
    public string Name { get; } = name;
    public string Slug { get; } = NewProject.Slugify(name);
    public InputKind Kind { get; } = kind;
    public string Source { get; } = source;

    public string Clean => Kind == InputKind.Folder ? Source : Path.Combine(Base, Slug);
    public string MergedApk => Path.Combine(Base, $"{Slug}_merged.apk");
    public string Project => Path.Combine(Base, $"{Slug}_Menu");
    public string Work => Path.Combine(Base, $"{Slug}_work");
    /// <summary>O APK final mais recente: o nome normal, ou o com data quando outro programa (emulador) estava segurando o normal.</summary>
    public string FinalApk
    {
        get
        {
            var normal = Work + "_modded_aligned.apk";
            var dir = Path.GetDirectoryName(normal)!; var stem = Path.GetFileNameWithoutExtension(normal);
            try
            {
                var newest = Directory.Exists(dir) ? Directory.GetFiles(dir, stem + "*.apk").Where(f => f.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
                return newest ?? normal;
            }
            catch (IOException) { return normal; }
        }
    }
    /// <summary>Todos os APKs finais (normal e com data) e os .idsig deles.</summary>
    public IEnumerable<string> AllFinalApks()
    {
        var normal = Work + "_modded_aligned.apk";
        var dir = Path.GetDirectoryName(normal)!; var stem = Path.GetFileNameWithoutExtension(normal);
        return Directory.Exists(dir) ? Directory.GetFiles(dir, stem + "*.apk").Concat(Directory.GetFiles(dir, stem + "*.apk.idsig")) : [];
    }
    public string ModdedApk => Work + "_modded.apk";
    public string StateFile => Work + "_modstate.json";
    public string LaunchLog => Work + "_launch.log";
    public string Includes => Path.Combine(Project, "app", "src", "main", "cpp", "includes");
    public string ModsH => Path.Combine(Includes, "Mods.h");
    public string MenuUi => Path.Combine(Includes, "MenuUI.h");
    public string DumpDir => Path.Combine(Base, $"{Slug}_dump");
    public string DumpCs => Path.Combine(DumpDir, "dump.cs");
    public string GameInfoFile => Path.Combine(Project, "GAME_INFO.md");
    public bool HasProject => File.Exists(GameInfoFile);
    public bool CanUpdate => File.Exists(StateFile) && File.Exists(ModdedApk);
}

public record Settings
{
    public string Input { get; set; } = "";
    public string Name { get; set; } = "";
    public string Base { get; set; } = AppEnv.WorkDir;
    public int Wait { get; set; } = 25;
    public bool Dark { get; set; } = true;
    /// <summary>"pt", "en" ou vazio (segue o idioma do Windows).</summary>
    public string Lang { get; set; } = "";

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppEnv.SettingsFile)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try { File.WriteAllText(AppEnv.SettingsFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch { /* pasta somente leitura: sem persistencia */ }
    }
}

public static class Helpers
{
    static readonly HashSet<string> BundleExts = [".xapk", ".apks", ".apkm"];

    /// <summary>Folder | Apk | Bundle, ou ToolError. Com existsOnly=false aceita um caminho que sumiu (so pela extensao).</summary>
    public static InputKind ClassifyInput(string path)
    {
        if (Directory.Exists(path))
            return File.Exists(Path.Combine(path, "AndroidManifest.xml")) ? InputKind.Folder
                : throw new ToolError(L.S("essa pasta nao tem AndroidManifest.xml (nao e uma pasta descompilada com apktool).", "this folder has no AndroidManifest.xml (it was not decompiled with apktool)."));
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".apk") return InputKind.Apk;
        if (BundleExts.Contains(ext)) return InputKind.Bundle;
        throw new ToolError(L.S($"formato nao suportado: {(ext.Length > 0 ? ext : "(sem extensao)")}. Use .apk, .xapk, .apks, .apkm ou uma pasta.", $"unsupported format: {(ext.Length > 0 ? ext : "(no extension)")}. Use .apk, .xapk, .apks, .apkm or a folder."));
    }

    /// <summary>"DRAGON+BALL+LEGENDS_6.32.0_APKPure.xapk" -> "DRAGON BALL LEGENDS".</summary>
    public static string GuessGameName(string path)
    {
        var stem = Directory.Exists(path) ? Path.GetFileName(path.TrimEnd('\\', '/')) : Path.GetFileNameWithoutExtension(path);
        string[] junk = ["apkpure", "apk", "xapk", "apkmirror", "modded", "mod", "base"];
        var kept = Regex.Split(stem, @"[\s_\-\.+]+").Where(t => t.Length > 0)
            .Where(t => !junk.Contains(t.ToLowerInvariant()) && !Regex.IsMatch(t, @"^v?\d+$", RegexOptions.IgnoreCase));
        var s = string.Join(" ", kept);
        return s.Length > 0 ? s : stem;
    }

    public static List<Device> ParseAdbDevices(string text)
    {
        var res = new List<Device>();
        foreach (var line in text.Split('\n').Skip(1))
        {
            var p = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;
            var model = p.Skip(2).Where(x => x.StartsWith("model:")).Select(x => x[6..]).FirstOrDefault() ?? "";
            res.Add(new Device(p[0], p[1], model));
        }
        return res;
    }

    public static (Level, string) DeviceKind(string serial, string abilist)
    {
        var first = (abilist.Split(',')[0]).Trim();
        if (serial.StartsWith("emulator-"))
            return (Level.Warn, L.S("Emulador do Android Studio (x86 + traducao ARM): menu, toque e BNM funcionam; os HOOKS dependem da ShadowHook iniciar aqui (descomente a aba BNM no MenuUI.h para conferir a ShadowHook).", "Android Studio emulator (x86 + ARM translation): menu, touch and BNM work; HOOKS depend on ShadowHook starting here (uncomment the BNM tab in MenuUI.h to check ShadowHook)."));
        if (first.StartsWith("x86"))
            return (Level.Ok, L.S("Emulador x86 com traducao ARM (ex.: MuMu): menu, toque via Java, BNM e hooks funcionam.", "x86 emulator with ARM translation (e.g. MuMu): menu, Java touch, BNM and hooks work."));
        if (first.StartsWith("arm64")) return (Level.Ok, L.S("Celular arm64: ideal, os hooks do BNM funcionam.", "arm64 phone: ideal, BNM hooks work."));
        return (Level.Warn, L.S($"ABI '{(first.Length > 0 ? first : "desconhecida")}': so arm64-v8a e armeabi-v7a sao suportadas.", $"ABI '{(first.Length > 0 ? first : "unknown")}': only arm64-v8a and armeabi-v7a are supported."));
    }

    /// <summary>Tabela do GAME_INFO.md -> {"Pacote": ..., "Versao Unity": ...}.</summary>
    public static Dictionary<string, string> ParseGameInfo(string text)
    {
        var info = new Dictionary<string, string>();
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (!line.StartsWith('|') || line.StartsWith("|---")) continue;
            var cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            if (cells.Length >= 2 && cells[0] != "Item" && cells[0] != "") info[cells[0].Replace("`", "")] = cells[1].Trim('`');
        }
        return info;
    }

    /// <summary>Slugs dos projetos ja gerados em `baseDir` (&lt;slug&gt;_Menu com GAME_INFO.md), o mais recente primeiro.</summary>
    public static List<string> FindProjects(string baseDir)
    {
        if (!Directory.Exists(baseDir)) return [];
        DateTime Key(string dir)
        {
            var st = dir[..^5] + "_work_modstate.json";
            return File.Exists(st) ? File.GetLastWriteTime(st).AddYears(100) : File.GetLastWriteTime(Path.Combine(dir, "GAME_INFO.md"));
        }
        return Directory.GetDirectories(baseDir, "*_Menu").Where(d => File.Exists(Path.Combine(d, "GAME_INFO.md")))
            .OrderByDescending(Key).Select(d => Path.GetFileName(d)[..^5]).ToList();
    }
}

/// <summary>Le o log do injetor/aparelho e devolve mensagens em portugues para o painel de resultado.</summary>
public static class Diagnose
{
    static readonly Regex ModLine = new(@"MOD (.+?) \| (\S+) \| (HOOK OK|RESOLVIDO|CLASSE\?|METODO\?|FALHOU|AGUARDANDO)\s*(.*?)(?: \(rva (0x[0-9a-f]+)\))?\s*$");

    public static List<Finding> Run(IList<string> lines)
    {
        var text = string.Join("\n", lines);
        var o = new List<Finding>();

        for (int i = 0; i < lines.Count; i++)
        {
            var idx = lines[i].IndexOf("ERRO:", StringComparison.Ordinal);
            if (idx < 0) continue;
            o.Add(new(Level.Err, lines[i][(idx + 5)..].Trim()));
            foreach (var extra in lines.Skip(i + 1).Take(8))
            {
                var m = Regex.Match(extra, @"\s*(\w+\.(?:h|hpp|cpp|java)):(\d+)(?::\d+)?: error: (.*)");
                if (m.Success) o.Add(new(Level.Err, L.S($"{m.Groups[1].Value} linha {m.Groups[2].Value}: {m.Groups[3].Value}", $"{m.Groups[1].Value} line {m.Groups[2].Value}: {m.Groups[3].Value}")));
            }
            break;
        }
        if (text.Contains("mudou desde a injecao completa"))
            o.Add(new(Level.Info, L.S("Foi o Java do menu que mudou (nao so o C++). Use '2. Instalar no aparelho' com 'Comecar do zero'.", "The menu's Java changed (not just the C++). Use '2. Install on device' with 'Start from scratch'.")));
        var fast = Regex.Match(text, @"atualizacao rapida pronta em (\d+) s");
        if (fast.Success) o.Add(new(Level.Ok, L.S($"Mods atualizados em {fast.Groups[1].Value} s (so a .so foi trocada).", $"Mods updated in {fast.Groups[1].Value} s (only the .so was swapped).")));
        if (text.Contains("APK final assinado")) o.Add(new(Level.Ok, L.S("APK modificado gerado e assinado.", "Modified APK built and signed.")));

        if (text.Contains("libpairipcore") && text.Contains("Abort message"))
            o.Add(new(Level.Err, L.S("O jogo fechou por causa do PairIP (anti-tamper do Google Play), antes do menu carregar. Este fluxo nao funciona para esse jogo.", "The game closed because of PairIP (Google Play anti-tamper) before the menu loaded. This workflow does not work for this game.")));
        else if (text.Contains("NAO esta rodando"))
            o.Add(new(Level.Err, L.S("O jogo fechou ao abrir. Procure 'Fatal signal' ou 'Abort message' no log.", "The game closed on launch. Look for 'Fatal signal' or 'Abort message' in the log.")));
        if (text.Contains("processo do jogo VIVO")) o.Add(new(Level.Ok, L.S("O jogo abriu com o menu injetado.", "The game started with the injected menu.")));

        var sh = Regex.Match(text, @"shadowhook version ([0-9.]+).*?(?:init-errno|return): (-?\d+)", RegexOptions.Singleline);
        if (text.Contains("ShadowHook init falhou"))
            o.Add(new(Level.Warn, L.S("ShadowHook nao iniciou neste aparelho", "ShadowHook did not start on this device") + (sh.Success ? $" (ShadowHook {sh.Groups[1].Value}, errno {sh.Groups[2].Value})" : "") +
                L.S(": hooks desligados. Menu, toque e BNM (ler/chamar metodos) seguem funcionando.", ": hooks disabled. Menu, touch and BNM (reading/calling methods) still work.")));
        else if (sh.Success && sh.Groups[2].Value == "0") o.Add(new(Level.Ok, L.S($"ShadowHook {sh.Groups[1].Value} iniciou: hooks ativos.", $"ShadowHook {sh.Groups[1].Value} started: hooks active.")));
        var nb = Regex.Match(text, @"Native bridge '([^']+)'");
        if (nb.Success) o.Add(new(Level.Info, L.S($"Traducao ARM ({nb.Groups[1].Value}): toque do menu via Java (TouchBridge).", $"ARM translation ({nb.Groups[1].Value}): menu touch through Java (TouchBridge).")));
        var ready = Regex.Match(text, @"BNM pronto \((carga [^)]*)\)");
        if (ready.Success) o.Add(new(Level.Ok, L.S($"BNM pronto ({ready.Groups[1].Value}).", $"BNM ready ({ready.Groups[1].Value}).")));
        var self = Regex.Match(text, @"BNM autoteste: OK \| produto='(.*?)' versao='(.*?)' unity='(.*?)'");
        if (self.Success && self.Groups[2].Value == "resolvido") o.Add(new(Level.Ok, L.S("BNM funcionando: UnityEngine.Application encontrada (o autoteste so resolve, nao executa nada do jogo).", "BNM working: UnityEngine.Application found (the self-test only resolves it, it runs nothing in the game).")));
        else if (self.Success) o.Add(new(Level.Ok, L.S($"BNM leu o jogo: versao {self.Groups[2].Value}, Unity {self.Groups[3].Value}.", $"BNM read the game: version {self.Groups[2].Value}, Unity {self.Groups[3].Value}.")));
        else if (text.Contains("BNM autoteste: FALHOU")) o.Add(new(Level.Err, L.S("Autoteste do BNM falhou: confira o UNITY_VER (GAME_INFO.md).", "BNM self-test failed: check UNITY_VER (GAME_INFO.md).")));
        if (text.Contains("BNM:") && text.Contains("nao iniciou")) o.Add(new(Level.Err, L.S("O BNM nao conseguiu carregar: o IL2CPP nao iniciou a tempo.", "BNM could not load: IL2CPP did not start in time.")));

        var seen = new HashSet<string>();
        foreach (var l in lines)
        {
            var m = ModLine.Match(l);
            if (!m.Success) continue;
            string mod = m.Groups[1].Value, target = m.Groups[2].Value, state = m.Groups[3].Value, detail = m.Groups[4].Value, rva = m.Groups[5].Value;
            if (!seen.Add($"{mod}|{target}|{state}")) continue;
            switch (state)
            {
                case "HOOK OK": o.Add(new(Level.Ok, L.S($"Hook ativo: {target}", $"Hook active: {target}"))); break;
                case "RESOLVIDO": o.Add(new(Level.Info, L.S("Metodo achado: ", "Method found: ") + target + (rva.Length > 0 ? $" (RVA {rva})" : "") + L.S(". Sem motor de hook neste aparelho.", ". No hook engine on this device."))); break;
                case "CLASSE?": o.Add(new(Level.Warn, L.S($"{target}: classe nao encontrada (confira namespace e nome no dump).", $"{target}: class not found (check the namespace and name in the dump)."))); break;
                case "METODO?": o.Add(new(Level.Warn, L.S($"{target}: metodo nao encontrado (nome/parametros errados, ou o jogo o removeu por stripping).", $"{target}: method not found (wrong name/parameters, or the game removed it by stripping)."))); break;
                case "FALHOU": o.Add(new(Level.Err, L.S($"{target}: o ShadowHook recusou o hook ({detail}).", $"{target}: ShadowHook rejected the hook ({detail})."))); break;
            }
        }
        return o;
    }
}
