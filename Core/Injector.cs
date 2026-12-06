using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

/// <summary>Saida de log no mesmo formato do modinject.py (o diagnostico le estas linhas).</summary>
public class Log(Action<string> sink)
{
    public void Info(string m) => sink($"[inject] {m}");
    public void Warn(string m) => sink($"[inject] AVISO: {m}");
    public void Ok(string m) => sink($"[inject] {m}");
    public void Raw(string m) => sink(m);
    public void Indented(string m) => sink("    " + m);
}

public record InjectOptions
{
    public string? ModProject { get; init; }
    public string? ModApk { get; init; }
    public string[]? Abis { get; init; }
    public bool Build { get; init; }
    public bool Update { get; init; }
    public bool Install { get; init; }
    public string? Device { get; init; }
    public int WaitSeconds { get; init; } = 20;
    public bool Force { get; init; }
    public string KsPass { get; init; } = "android";
    public string KsAlias { get; init; } = "androiddebugkey";
}

public static class Fs
{
    public static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    public static void Move(string src, string dst)
    {
        if (Directory.Exists(src)) { Directory.CreateDirectory(Path.GetDirectoryName(dst)!); Directory.Move(src, dst); }
        else { Directory.CreateDirectory(Path.GetDirectoryName(dst)!); File.Move(src, dst, true); }
    }

    public static void DeleteDir(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(path, true);
    }
}

/// <summary>Port do modinject.py: injeta o menu (classes, .so, manifest, activity), monta, assina, instala e atualiza so as .so.</summary>
public class Injector(Log log, CancellationToken ct)
{
    // ---------------------------------------------------------------- ferramentas
    public Tools ResolveTools(string? decompiledWith)
    {
        var java = AppEnv.FindJava() ?? throw new ToolError(L.S("java nao encontrado (nem o jbr do Android Studio).", "java not found (not even Android Studio\'s jbr)."));
        var roots = new[] { AppEnv.ToolsDir };

        var versions = new Dictionary<string, string>();
        foreach (var jar in FindJars(roots, "apktool*.jar"))
        {
            var v = AppEnv.JarVersion(java, jar);
            if (v != null) { versions[jar] = v; log.Info($"  apktool encontrado: {v}  {jar}"); }
        }
        var (apktool, why) = ApkText.PickApktool(versions, decompiledWith);
        if (apktool != null) { if (why.Contains("SEM")) log.Warn($"apktool: {why}"); else log.Info($"  apktool escolhido: {why}"); }

        var baks = FindJars(roots, "baksmali*.jar");
        if (baks.Count == 0) throw new ToolError(L.S("baksmali.jar nao encontrado em tools/.", "baksmali.jar not found in tools/."));

        string? buildTools = null, platformTools = null;
        var sdk = AppEnv.FindSdk();
        if (sdk != null)
        {
            buildTools = AppEnv.LatestBuildTools(sdk);
            var pt = Path.Combine(sdk, "platform-tools");
            platformTools = Directory.Exists(pt) ? pt : null;
        }
        var ks = AppEnv.DebugKeystore;
        return new Tools(java, apktool, baks[0], buildTools, platformTools, File.Exists(ks) ? ks : null);
    }

    public static List<string> FindJars(IEnumerable<string> roots, string pattern)
    {
        var seen = new Dictionary<string, string>();
        foreach (var r in roots)
            foreach (var p in AppEnv.FindFiles(r, pattern))
                seen.TryAdd(Path.GetFullPath(p).ToLowerInvariant(), Path.GetFullPath(p));
        return seen.Values.ToList();
    }

    // ---------------------------------------------------------------- passos
    public string BuildModProject(string project, string java)
    {
        var gradlew = Path.Combine(project, "gradlew.bat");
        if (!File.Exists(gradlew)) throw new ToolError(L.S($"gradlew.bat nao encontrado em {project}", $"gradlew.bat not found in {project}"));
        var env = new Dictionary<string, string> { ["JAVA_HOME"] = Path.GetDirectoryName(Path.GetDirectoryName(java))! };
        log.Info($"gradlew assembleDebug em {project} ...");
        var r = Proc.Run(gradlew, ["assembleDebug", "--console=plain"], project, env, ct: ct);
        if (r.ExitCode != 0)
        {
            var lines = r.Lines.ToList();
            var errs = new List<string>();
            foreach (var raw in lines)
            {
                if (!Regex.IsMatch(raw, @"\.(h|hpp|cpp|java):\d+(:\d+)?: error")) continue;
                var l = Regex.Replace(raw.Replace('\\', '/'), @"^.*?/(includes|java)/", "");
                if (!errs.Contains(l)) errs.Add(l);
            }
            var detail = errs.Count > 0 ? string.Join("\n", errs.Take(12)) : string.Join("\n", lines.TakeLast(30));
            throw new ToolError(L.S($"build do menu falhou (exit {r.ExitCode}):\n{detail}", $"menu build failed (exit {r.ExitCode}):\n{detail}"));
        }
        var apk = Path.Combine(project, "app", "build", "outputs", "apk", "debug", "app-debug.apk");
        if (!File.Exists(apk)) throw new ToolError(L.S($"build terminou mas {apk} nao existe.", $"the build finished but {apk} does not exist."));
        log.Ok($"menu compilado: {apk}");
        return apk;
    }

    void Baksmali(Tools t, string dex, string outDir) =>
        Proc.RunChecked(t.Java, ["-jar", t.Baksmali, "d", dex, "-o", outDir], ct: ct);

    (string SoRoot, string Merged) ExtractMod(Tools t, string modApk, string work)
    {
        var ex = Path.Combine(work, "modapk");
        ZipFile.ExtractToDirectory(modApk, ex, true);
        var dexes = Directory.GetFiles(ex, "classes*.dex").OrderBy(p => ApkText.DexIndex(Path.GetFileName(p))).ToList();
        if (dexes.Count == 0) throw new ToolError(L.S("nenhum classes*.dex no mod.", "no classes*.dex in the mod."));
        var merged = Path.Combine(work, "merged");
        Directory.CreateDirectory(merged);
        foreach (var dx in dexes)
        {
            var o = Path.Combine(work, "modsmali", Path.GetFileNameWithoutExtension(dx));
            Baksmali(t, dx, o);
            Fs.CopyDir(o, merged);
        }
        if (!Directory.Exists(Path.Combine(merged, ApkText.MenuPackage)))
            throw new ToolError(L.S($"o dex do mod nao contem {ApkText.MenuPackage}.", $"the mod dex does not contain {ApkText.MenuPackage}."));
        return (ex, merged);
    }

    static List<string> SmaliDirs(string apkDir) =>
        Directory.GetDirectories(apkDir).Where(d => ApkText.SmaliIndex(Path.GetFileName(d)) > 0).ToList();

    void InjectClasses(string apkDir, string merged, Tools t, string work, string backup, bool force)
    {
        var smaliDirs = SmaliDirs(apkDir);
        int maxIdx = smaliDirs.Select(d => ApkText.SmaliIndex(Path.GetFileName(d))).DefaultIfEmpty(0).Max();

        foreach (var dx in Directory.GetFiles(apkDir, "classes*.dex").OrderBy(p => p))
        {
            var name = Path.GetFileName(dx);
            var chk = Path.Combine(work, "loose_" + Path.GetFileNameWithoutExtension(dx));
            Baksmali(t, dx, chk);
            if (Directory.Exists(Path.Combine(chk, ApkText.MenuPackage)))
            {
                Fs.Move(dx, Path.Combine(backup, name));
                log.Warn($"dex solto {name} era injecao antiga do menu -> backup");
            }
            else
            {
                maxIdx = Math.Max(maxIdx, ApkText.DexIndex(name));
                log.Info($"dex solto {name} mantido (ocupa o indice {ApkText.DexIndex(name)})");
            }
        }

        var existing = smaliDirs.Where(d => Directory.Exists(Path.Combine(d, ApkText.MenuPackage))).ToList();
        if (existing.Count > 0 && !force)
        {
            log.Warn($"{ApkText.MenuPackage} ja existe em {string.Join(", ", existing.Select(Path.GetFileName))}; reinjete com 'Comecar do zero'.");
            return;
        }
        foreach (var d in existing)
        {
            foreach (var pkg in new[] { ApkText.MenuPackage, "com/github/megatronking" })
            {
                var p = Path.Combine(d, pkg);
                if (Directory.Exists(p)) Fs.DeleteDir(p);
            }
            log.Info($"removida injecao anterior de {Path.GetFileName(d)}");
            if (!Directory.EnumerateFiles(d, "*.smali", SearchOption.AllDirectories).Any())
            {
                Fs.DeleteDir(d);
                maxIdx = SmaliDirs(apkDir).Select(x => ApkText.SmaliIndex(Path.GetFileName(x))).DefaultIfEmpty(0).Max();
            }
        }

        var target = Path.Combine(apkDir, ApkText.SmaliDirName(maxIdx + 1));
        log.Info($"classes do menu -> {Path.GetFileName(target)}  (jogo vai ate o indice {maxIdx})");
        foreach (var pkg in ApkText.CopyPackages)
        {
            var src = Path.Combine(merged, pkg);
            var dst = Path.Combine(target, pkg);
            if (Directory.Exists(src)) Fs.CopyDir(src, dst);
            else if (File.Exists(src)) { Directory.CreateDirectory(Path.GetDirectoryName(dst)!); File.Copy(src, dst, true); }
            else { log.Warn($"nao esta no mod (ok se o StringFog estiver desligado): {pkg}"); continue; }
            log.Info($"  + {pkg}");
        }
    }

    void InjectLibs(string apkDir, string soRoot, string[]? abis, string backup)
    {
        var lib = Path.Combine(apkDir, "lib");
        var gameAbis = new List<string>();
        if (Directory.Exists(lib))
        {
            foreach (var d in Directory.GetDirectories(lib).OrderBy(x => x))
            {
                var names = Directory.GetFiles(d).Select(Path.GetFileName).ToHashSet();
                if (names.Count > 0 && names.IsSubsetOf(ApkText.ModOnlySoNames!))
                {
                    Fs.Move(d, Path.Combine(backup, "lib_" + Path.GetFileName(d)));
                    log.Warn($"lib/{Path.GetFileName(d)} so tinha libs do mod (o jogo nao tem essa ABI) -> backup");
                    continue;
                }
                gameAbis.Add(Path.GetFileName(d));
            }
        }
        IEnumerable<string> targets = abis is { Length: > 0 } ? abis : gameAbis.Count > 0 ? gameAbis : ["arm64-v8a"];
        foreach (var abi in targets)
        {
            var src = Path.Combine(soRoot, "lib", abi);
            if (!Directory.Exists(src)) { log.Warn($"o mod nao tem .so pra {abi}; pulando."); continue; }
            if (gameAbis.Count > 0 && !gameAbis.Contains(abi)) { log.Warn($"o jogo nao tem lib/{abi}; pulando."); continue; }
            var dst = Path.Combine(apkDir, "lib", abi);
            Directory.CreateDirectory(dst);
            foreach (var so in ApkText.ModSoNames)
            {
                if (File.Exists(Path.Combine(src, so))) { File.Copy(Path.Combine(src, so), Path.Combine(dst, so), true); log.Info($".so -> lib/{abi}/{so}"); }
                else log.Warn($"o mod nao tem {so} em {abi}");
            }
        }
    }

    void InjectActivity(string apkDir, string manifest, string backup)
    {
        var name = ApkText.FindLauncherActivity(manifest);
        if (name == null) { log.Warn(L.S("nao achei a activity de LAUNCHER.", "could not find the LAUNCHER activity.")); return; }
        var cls = ApkText.QualifyClass(name, ApkText.ManifestPackage(manifest));
        var rel = Path.Combine(cls.Split('.')) + ".smali";
        var hit = SmaliDirs(apkDir).Select(d => Path.Combine(d, rel)).FirstOrDefault(File.Exists);
        if (hit == null) { log.Warn(L.S($"smali de {cls} nao encontrado.", $"smali for {cls} not found.")); return; }
        log.Info($"activity de launcher: {cls}");
        File.Copy(hit, Path.Combine(backup, Path.GetFileName(hit)), true);
        var (text, status) = ApkText.InjectStartCall(ApkText.ReadText(hit));
        switch (status)
        {
            case "present": log.Info("activity: chamada do menu ja presente."); break;
            case "no-super": log.Warn(L.S($"nenhum invoke-super onCreate em {hit}; injete manualmente.", $"no invoke-super onCreate in {hit}; inject it manually.")); break;
            default: ApkText.WriteText(hit, text); log.Ok("activity: Muffin.start injetado depois do super.onCreate."); break;
        }
    }

    // ---------------------------------------------------------------- montar / assinar
    string BuildApk(string apkDir, Tools t, InjectOptions o)
    {
        if (t.Apktool == null) throw new ToolError(L.S("apktool.jar nao encontrado em tools/.", "apktool.jar not found in tools/."));
        if (t.BuildTools == null) throw new ToolError(L.S("Android SDK build-tools nao encontrado (zipalign/apksigner).", "Android SDK build-tools not found (zipalign/apksigner)."));
        var outApk = apkDir + "_modded.apk";
        var aligned = FreeTarget(apkDir + "_modded_aligned.apk");
        log.Info("apktool b ...");
        Proc.RunChecked(t.Java, ["-jar", t.Apktool, "b", apkDir, "-o", outApk], ct: ct);
        SignAligned(outApk, aligned, t, o);
        return aligned;
    }

    /// <summary>
    /// Limpa o destino do APK final antes de gerar o novo. Se outro programa estiver com o arquivo aberto (o MuMu e outros emuladores
    /// fazem isso), o apksigner nao consegue troca-lo; entao este uso grava num nome novo, com data, em vez de falhar.
    /// </summary>
    internal string FreeTarget(string aligned)
    {
        var dir = Path.GetDirectoryName(aligned)!; var stem = Path.GetFileNameWithoutExtension(aligned);
        // sobras de execucoes anteriores que ficaram presas e agora podem sair
        foreach (var old in Directory.GetFiles(dir, stem + "_*.apk").Concat(Directory.GetFiles(dir, stem + "_*.apk.idsig")))
            try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try
        {
            foreach (var f in new[] { aligned, aligned + ".idsig" }) if (File.Exists(f)) File.Delete(f);
            return aligned;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var alt = Path.Combine(dir, $"{stem}_{DateTime.Now:yyyyMMdd_HHmmss}.apk");
            var who = FileLock.Holders(aligned);
            log.Warn(L.S($"{Path.GetFileName(aligned)} está aberto em outro programa ({(who.Count > 0 ? string.Join(", ", who) : "não identifiquei qual")}) e não pode ser trocado. " +
                         $"Vou gerar o APK deste uso como {Path.GetFileName(alt)}. Feche esse programa para voltar ao nome normal.",
                         $"{Path.GetFileName(aligned)} is open in another program ({(who.Count > 0 ? string.Join(", ", who) : "could not tell which")}) and cannot be replaced. " +
                         $"This run will create the APK as {Path.GetFileName(alt)}. Close that program to go back to the normal name."));
            return alt;
        }
    }

    internal void SignAligned(string unaligned, string aligned, Tools t, InjectOptions o)
    {
        log.Info("zipalign ...");
        Proc.RunChecked(Path.Combine(t.BuildTools!, "zipalign.exe"), ["-f", "-p", "4", unaligned, aligned], ct: ct);
        if (t.Keystore == null) { log.Warn($"sem keystore; APK alinhado mas NAO assinado: {aligned}"); return; }
        log.Info("apksigner ...");
        // apksigner.bat acha o Java por JAVA_HOME/PATH: num PC sem Java instalado so funciona se passarmos o JDK que o app usa
        var javaHome = new Dictionary<string, string> { ["JAVA_HOME"] = Path.GetDirectoryName(Path.GetDirectoryName(t.Java))! };
        Proc.RunChecked(Path.Combine(t.BuildTools!, "apksigner.bat"),
            ["sign", "--ks", t.Keystore, "--ks-pass", $"pass:{o.KsPass}", "--ks-key-alias", o.KsAlias, aligned], env: javaHome, ct: ct);
        log.Ok($"APK final assinado: {aligned}");
    }

    // ---------------------------------------------------------------- atualizacao rapida
    public static string StatePath(string apkDir) => apkDir + "_modstate.json";

    /// <summary>Hash do que vira smali/dex no jogo (Java do menu + manifest).</summary>
    public static string MenuFingerprint(string project)
    {
        var main = Path.Combine(project, "app", "src", "main");
        var files = new List<string>();
        var java = Path.Combine(main, "java");
        if (Directory.Exists(java)) files.AddRange(Directory.EnumerateFiles(java, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal));
        var mf = Path.Combine(main, "AndroidManifest.xml");
        if (File.Exists(mf)) files.Add(mf);
        using var sha = SHA1.Create();
        foreach (var f in files)
        {
            var rel = Path.GetRelativePath(project, f).Replace('\\', '/');
            var nb = Encoding.UTF8.GetBytes(rel); sha.TransformBlock(nb, 0, nb.Length, null, 0);
            var b = File.ReadAllBytes(f); sha.TransformBlock(b, 0, b.Length, null, 0);
        }
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    static void SaveState(string apkDir, string project) =>
        File.WriteAllText(StatePath(apkDir), JsonSerializer.Serialize(
            new Dictionary<string, string> { ["mod_project"] = project, ["java_hash"] = MenuFingerprint(project) },
            new JsonSerializerOptions { WriteIndented = true }));

    string UpdateApk(string apkDir, Tools t, InjectOptions o)
    {
        var t0 = DateTime.Now;
        var sf = StatePath(apkDir);
        if (!File.Exists(sf)) throw new ToolError(L.S("nao ha injecao completa anterior desta pasta: rode o passo 2 uma vez antes.", "there is no previous full injection for this folder: run step 2 once first."));
        var state = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(sf))!;
        var project = Path.GetFullPath(o.ModProject ?? state["mod_project"]);
        var modded = apkDir + "_modded.apk";
        if (!File.Exists(modded)) throw new ToolError(L.S($"{Path.GetFileName(modded)} nao existe: rode a injecao completa de novo.", $"{Path.GetFileName(modded)} does not exist: run the full injection again."));
        if (t.BuildTools == null) throw new ToolError(L.S("Android SDK build-tools nao encontrado (zipalign/apksigner).", "Android SDK build-tools not found (zipalign/apksigner)."));

        var modApk = BuildModProject(project, t.Java);
        if (MenuFingerprint(project) != state["java_hash"])
            throw new ToolError("o Java/manifest do menu mudou desde a injecao completa: a atualizacao rapida so troca as .so. " +
                                "Rode a injecao completa de novo (com --force).");

        var fresh = new Dictionary<string, byte[]>();
        using (var zm = ZipFile.OpenRead(modApk))
            foreach (var e in zm.Entries)
                if (Regex.IsMatch(e.FullName, @"^lib/[^/]+/(" + string.Join("|", ApkText.ModSoNames.Select(Regex.Escape)) + ")$"))
                {
                    using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); fresh[e.FullName] = ms.ToArray();
                }

        var tmp = apkDir + "_update.apk";
        var replaced = new List<string>();
        File.Delete(tmp);
        using (var zin = ZipFile.OpenRead(modded))
        using (var zout = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var e in zin.Entries)
            {
                byte[] data;
                if (fresh.TryGetValue(e.FullName, out var nd)) { data = nd; replaced.Add(e.FullName); }
                else { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); data = ms.ToArray(); }
                // preserva "armazenado" x "comprimido" (o zipalign -p so alinha as .so armazenadas)
                var level = e.CompressedLength == e.Length ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                var ne = zout.CreateEntry(e.FullName, level);
                ne.LastWriteTime = e.LastWriteTime;
                using var os = ne.Open(); os.Write(data, 0, data.Length);
            }
        }
        if (replaced.Count == 0)
        {
            File.Delete(tmp);
            throw new ToolError(L.S("nenhuma .so do menu encontrada dentro do APK montado; rode a injecao completa de novo.", "no menu .so found inside the built APK; run the full injection again."));
        }
        foreach (var n in replaced) log.Info($"  .so atualizada: {n}");
        var aligned = FreeTarget(apkDir + "_modded_aligned.apk");
        SignAligned(tmp, aligned, t, o);
        File.Delete(tmp);
        log.Ok($"atualizacao rapida pronta em {(DateTime.Now - t0).TotalSeconds:0} s");
        return aligned;
    }

    // ---------------------------------------------------------------- instalar / abrir / log
    bool InstallAndLaunch(string apk, string package, Tools t, string? device, int wait, string logOut)
    {
        if (t.PlatformTools == null) throw new ToolError(L.S("platform-tools (adb) nao encontrado.", "platform-tools (adb) not found."));
        var adb = Path.Combine(t.PlatformTools, "adb.exe");
        var pre = device != null ? new[] { "-s", device } : [];
        ProcResult Adb(params string[] a) => Proc.Run(adb, pre.Concat(a), ct: ct);

        log.Info($"adb install {Path.GetFileName(apk)}");
        var inst = Adb("install", "-r", apk);
        if (inst.ExitCode != 0 || inst.Output.Contains("Failure"))
        {
            var tail = inst.Output.Length > 800 ? inst.Output[^800..] : inst.Output;
            throw new ToolError(L.S($"install falhou. Se for assinatura diferente: adb uninstall {package}\n{tail}", $"install failed. If the signature differs: adb uninstall {package}\n{tail}"));
        }
        Adb("shell", "appops", "set", package, "SYSTEM_ALERT_WINDOW", "allow");
        Adb("logcat", "-c");
        Adb("shell", "monkey", "-p", package, "-c", "android.intent.category.LAUNCHER", "1");
        log.Info($"jogo aberto; aguardando {wait} s pra coletar o log ...");
        for (int i = 0; i < wait * 4; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(250); }
        var pid = Adb("shell", "pidof", package).Output.Trim();
        var logcat = Adb("logcat", "-d").Output;
        File.WriteAllText(logOut, logcat);
        foreach (var line in logcat.Split('\n').Where(l => ApkText.LogPattern.IsMatch(l)).TakeLast(30))
            log.Indented(line.TrimEnd('\r').Length > 240 ? line[..240] : line.TrimEnd('\r'));
        if (pid.Length > 0) log.Ok($"processo do jogo VIVO (pid {pid}).");
        else log.Warn("processo do jogo NAO esta rodando (crash/fechou).");
        log.Info($"log completo: {logOut}");
        return pid.Length > 0;
    }

    // ---------------------------------------------------------------- fluxo completo
    public void Run(string apkDir, InjectOptions o)
    {
        apkDir = Path.GetFullPath(apkDir).TrimEnd('\\', '/');
        var manifestPath = Path.Combine(apkDir, "AndroidManifest.xml");
        if (!File.Exists(manifestPath)) throw new ToolError($"AndroidManifest.xml nao encontrado em {apkDir} (descompilou com apktool?)");

        string? decompiledWith = null;
        var yml = Path.Combine(apkDir, "apktool.yml");
        if (File.Exists(yml))
        {
            var m = Regex.Match(ApkText.ReadText(yml), @"^version:\s*(\S+)", RegexOptions.Multiline);
            if (m.Success) decompiledWith = m.Groups[1].Value;
        }
        var t = ResolveTools(decompiledWith);
        log.Info($"java        = {t.Java}");
        log.Info($"apktool     = {t.Apktool}  (pasta descompilada com: {decompiledWith})");
        log.Info($"baksmali    = {t.Baksmali}");
        log.Info($"build-tools = {t.BuildTools}");
        log.Info($"keystore    = {t.Keystore}");
        var launchLog = apkDir + "_launch.log";

        if (o.Update)
        {
            var apk = UpdateApk(apkDir, t, o);
            if (o.Install || o.Device != null)
            {
                var pkg = ApkText.ManifestPackage(ApkText.ReadText(manifestPath)) ?? throw new ToolError("package= nao encontrado no manifest.");
                InstallAndLaunch(apk, pkg, t, o.Device, o.WaitSeconds, launchLog);
            }
            return;
        }

        var backup = Path.Combine(apkDir, $"_mod_backup_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(backup);
        File.Copy(manifestPath, Path.Combine(backup, "AndroidManifest.xml"), true);
        log.Info($"backup em {backup}");

        var manifest = ApkText.ReadText(manifestPath);
        var prot = ApkText.DetectPairip(manifest, apkDir);
        if (prot.Count > 0)
        {
            log.Raw("");
            log.Warn("ESTE JOGO TEM ANTI-TAMPER: " + string.Join("; ", prot));
            log.Warn("Re-assinado, ele fecha ao abrir ANTES do menu carregar. A injecao esta correta, mas nao contorna a protecao.");
            log.Raw("");
        }

        var modApk = o.ModProject != null ? BuildModProject(Path.GetFullPath(o.ModProject), t.Java)
                   : o.ModApk ?? throw new ToolError(L.S("informe o projeto do menu ou um APK do menu.", "provide the menu project or a menu APK."));

        var work = Path.Combine(Path.GetTempPath(), "modinject_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        try
        {
            var (soRoot, merged) = ExtractMod(t, modApk, work);
            InjectClasses(apkDir, merged, t, work, backup, o.Force);
            InjectLibs(apkDir, soRoot, o.Abis, backup);
        }
        finally { try { Fs.DeleteDir(work); } catch { /* temporario */ } }

        var (patched, changes) = ApkText.PatchManifest(manifest);
        if (changes.Count > 0)
        {
            ApkText.WriteText(manifestPath, patched);
            foreach (var c in changes) log.Info($"manifest: {c}");
        }
        else log.Info("manifest: permissao e service ja presentes");
        manifest = patched;

        InjectActivity(apkDir, manifest, backup);
        log.Ok("INJECAO CONCLUIDA.");

        if (o.Build || o.Install)
        {
            var apk = BuildApk(apkDir, t, o);
            if (o.ModProject != null) SaveState(apkDir, Path.GetFullPath(o.ModProject));
            if (o.Install)
            {
                var pkg = ApkText.ManifestPackage(manifest) ?? throw new ToolError("package= nao encontrado no manifest.");
                InstallAndLaunch(apk, pkg, t, o.Device, o.WaitSeconds, launchLog);
            }
        }
    }
}
