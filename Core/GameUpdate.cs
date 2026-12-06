using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

/// <summary>
/// "Jogo atualizou": troca os dados do jogo NA MESMA pasta de trabalho. A versao nova e montada numa pasta temporaria e
/// so substitui a antiga quando tudo deu certo. Mods.h, MenuUI.h, .vscode e as regras do Explorar ficam como estao.
/// </summary>
public partial class Workflow
{
    const string Cpp = "app/src/main/cpp";

    public static string UpdateStaging(GamePaths p) => Path.Combine(p.Base, $"{p.Slug}_atualizando");

    public TaskResult UpdateGame(GamePaths p)
    {
        var log = MakeLog();
        if (!p.HasProject) throw new ToolError(L.S("não há projeto deste jogo nesta pasta de trabalho. Use o passo 1.", "there is no project for this game in this working folder. Use step 1."));
        if (p.Kind == InputKind.None || (!File.Exists(p.Source) && !Directory.Exists(p.Source)))
            throw new ToolError(L.S("escolha o APK/XAPK novo antes de atualizar.", "choose the new APK/XAPK before updating."));
        var java = AppEnv.FindJava() ?? throw new ToolError(L.S("java nao encontrado.", "java not found."));

        var staging = UpdateStaging(p);
        var retiredDir = Path.Combine(staging, "antigo");
        if (Directory.Exists(retiredDir))
            throw new ToolError(L.S($"sobrou uma atualização interrompida com arquivos antigos em {retiredDir}. Confira e apague essa pasta antes de continuar.",
                $"an interrupted update left old files in {retiredDir}. Check and delete that folder before continuing."));
        Fs.DeleteDir(staging);
        Directory.CreateDirectory(staging);
        bool folder = p.Kind == InputKind.Folder;
        bool keepStaging = false;
        try
        {
            // 1) montar a versao nova, sem tocar em nada do que existe
            string newMerged = Path.Combine(staging, "merged.apk");
            string newClean = folder ? p.Source : Path.Combine(staging, "jogo");
            if (!folder)
            {
                var source = p.Source;
                if (p.Kind == InputKind.Bundle)
                {
                    var editor = Injector.FindJars([AppEnv.ToolsDir], "APKEditor*.jar").FirstOrDefault()
                                 ?? throw new ToolError(L.S("APKEditor.jar nao encontrado em tools/.", "APKEditor.jar not found in tools/."));
                    status(L.S("Unindo os APKs divididos da versão nova (pode demorar)…", "Merging the new version's split APKs (may take a while)…"));
                    var r = Proc.Run(java, ["-jar", editor, "m", "-i", p.Source, "-o", newMerged, "-f"], onLine: Emit, ct: ct);
                    if (r.ExitCode != 0 || !File.Exists(newMerged)) throw new ToolError(L.S("falhou ao unir o XAPK/APKS (veja o log). Nada foi alterado.", "failed to merge the XAPK/APKS (see the log). Nothing was changed."));
                    source = newMerged;
                }
                var versions = new Dictionary<string, string>();
                foreach (var j in Injector.FindJars([AppEnv.ToolsDir], "apktool*.jar"))
                    if (AppEnv.JarVersion(java, j) is { } v) versions[j] = v;
                var (apktool, why) = ApkText.PickApktool(versions, null);
                if (apktool == null) throw new ToolError(L.S("apktool.jar nao encontrado em tools/.", "apktool.jar not found in tools/."));
                status(L.S("Descompilando a versão nova (pode demorar)…", "Decompiling the new version (may take a while)…"));
                Emit($"apktool: {why}");
                var d = Proc.Run(java, ["-jar", apktool, "d", source, "-o", newClean, "-f"], onLine: Emit, ct: ct);
                if (d.ExitCode != 0) throw new ToolError(L.S("apktool falhou ao descompilar (veja o log). Nada foi alterado.", "apktool failed to decompile (see the log). Nothing was changed."));
            }

            // 2) conferir que e o mesmo jogo e preparar os arquivos do projeto (ainda sem gravar)
            var info = NewProject.ReadGame(newClean);
            var gameConfig = ProjectFile(p, Cpp + "/includes/GameConfig.h");
            var oldPackage = Define(gameConfig.Text, "GAME_PACKAGE");
            if (!string.IsNullOrEmpty(oldPackage) && oldPackage != info.Package)
                throw new ToolError(L.S($"este APK é de outro jogo: o projeto é de {oldPackage} e o arquivo é de {info.Package}. Nada foi alterado.",
                    $"this APK is a different game: the project is for {oldPackage} and the file is {info.Package}. Nothing was changed."));
            var oldUnity = Define(gameConfig.Text, "GAME_UNITY_VERSION");
            var oldVersion = folder ? null : VersionName(p.Clean);
            var newVersion = VersionName(newClean);
            bool sameCode = !folder && SameFile(MainLib(p.Clean, info), MainLib(newClean, info));

            var (code, patch, note) = NewProject.UnityVerCode(info.Unity);
            var settings = ProjectFile(p, Cpp + "/third_party/ByNameModding/include/BNM/UserSettings/GlobalSettings.hpp");
            var gradle = ProjectFile(p, "app/build.gradle");
            var finalInfo = info with { UnityLib = Path.Combine(p.Clean, Path.GetRelativePath(newClean, info.UnityLib)) };
            var writes = new List<(string Path, string Text)>
            {
                (settings.Path, NewProject.ApplyUnityVer(settings.Text, code, patch)),
                (gameConfig.Path, SetDefine(gameConfig.Text, "GAME_UNITY_VERSION", info.Unity)),
                (gradle.Path, NewProject.ApplyAbiFilters(gradle.Text, info.Abis)),
                (p.GameInfoFile, NewProject.RenderGameInfo(p.Name, p.Clean, finalInfo, code, patch, note)),
            };
            ct.ThrowIfCancellationRequested();

            // 3) a partir daqui substitui. Primeiro desliga o "Atualizar mods", que usaria o APK da versao antiga.
            status(L.S("Substituindo pela versão nova…", "Replacing with the new version…"));
            var backup = Path.Combine(p.Project, "_backup", DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_jogo_atualizado");
            Directory.CreateDirectory(backup);
            foreach (var f in writes.Select(w => w.Path).Append(p.ModsH).Append(p.MenuUi))
                if (File.Exists(f)) File.Copy(f, Path.Combine(backup, Path.GetFileName(f)), true);

            if (!folder)
            {
                Directory.CreateDirectory(retiredDir);
                var swaps = new List<(string New, string Current, string Retired)> { (newClean, p.Clean, Path.Combine(retiredDir, "jogo")) };
                if (p.Kind == InputKind.Bundle) swaps.Add((newMerged, p.MergedApk, Path.Combine(retiredDir, "merged.apk")));
                var done = new List<(string From, string To)>();
                try
                {
                    foreach (var s in swaps)
                    {
                        if (Directory.Exists(s.Current) || File.Exists(s.Current)) { Fs.Move(s.Current, s.Retired); done.Add((s.Current, s.Retired)); }
                        Fs.Move(s.New, s.Current); done.Add((s.New, s.Current));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    try { for (int i = done.Count - 1; i >= 0; i--) Fs.Move(done[i].To, done[i].From); }
                    catch { keepStaging = true; }
                    throw new ToolError(L.S($"não consegui substituir os arquivos (feche o que estiver usando a pasta do jogo: Explorer, editor, dnSpy). {(keepStaging ? "Os arquivos antigos estão em " + retiredDir : "Nada foi alterado.")} Detalhe: {e.Message}",
                        $"could not replace the files (close whatever is using the game folder: Explorer, editor, dnSpy). {(keepStaging ? "The old files are in " + retiredDir : "Nothing was changed.")} Detail: {e.Message}"));
                }
            }
            if (File.Exists(p.StateFile)) File.Delete(p.StateFile);
            foreach (var w in writes) ApkText.WriteText(w.Path, w.Text);

            var f2 = new List<Finding>();
            try
            {
                Fs.DeleteDir(p.Work);
                foreach (var f in p.AllFinalApks().Append(p.ModdedApk)) if (File.Exists(f)) File.Delete(f);
                // um XAPK unido antigo seria reaproveitado depois; com APK simples ele nao serve mais
                if (p.Kind == InputKind.Apk && File.Exists(p.MergedApk) && !SamePath(p.MergedApk, p.Source)) File.Delete(p.MergedApk);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                f2.Add(new(Level.Err, L.S($"Não consegui apagar a cópia de trabalho antiga ({e.Message}). No passo 2, marque 'Começar do zero'.",
                    $"Could not delete the old working copy ({e.Message}). In step 2, check 'Start from scratch'.")));
            }
            log.Ok(L.S($"jogo atualizado na mesma pasta; arquivos do projeto anteriores em {backup}", $"game updated in the same folder; previous project files in {backup}"));

            // 4) dump novo; o anterior fica guardado para comparar offsets
            var previousDump = Path.Combine(p.DumpDir, "dump_anterior.cs");
            bool hadDump = File.Exists(p.DumpCs);
            if (hadDump) File.Move(p.DumpCs, previousDump, true);
            Il2CppDump.DumpIndex? index = null;
            try
            {
                var dump = Dump(p);
                index = dump.Dump;
                f2.AddRange(dump.Findings);
            }
            catch (ToolError e)
            {
                f2.Add(new(Level.Warn, L.S($"O dump novo falhou: {e.Message}", $"The new dump failed: {e.Message}") +
                    (hadDump ? L.S($" O da versão anterior está em {previousDump}.", $" The previous version's dump is in {previousDump}.") : "")));
            }

            var head = new List<Finding> { new(Level.Ok, L.S($"Jogo atualizado: versão {oldVersion ?? "?"} → {newVersion ?? "?"}, Unity {oldUnity ?? "?"} → {info.Unity}.",
                $"Game updated: version {oldVersion ?? "?"} → {newVersion ?? "?"}, Unity {oldUnity ?? "?"} → {info.Unity}.")) };
            if (sameCode) head.Add(new(Level.Warn, L.S("O código do jogo (libil2cpp.so) é igual ao anterior: confira se escolheu mesmo o arquivo novo.",
                "The game code (libil2cpp.so) is identical to the previous one: check that you really picked the new file.")));
            if (info.Protections.Count > 0) head.Add(new(Level.Err, L.S("Esta versão tem anti-tamper: " + string.Join("; ", info.Protections) + ". Re-assinado, o jogo fecha ao abrir.",
                "This version has anti-tamper: " + string.Join("; ", info.Protections) + ". Re-signed, the game closes on launch.")));
            head.Add(new(Level.Ok, L.S("Mods.h e MenuUI.h foram mantidos.", "Mods.h and MenuUI.h were kept.")));
            head.AddRange(f2);
            if (hadDump && index != null) head.Add(new(Level.Info, L.S($"Dump da versão anterior guardado em {previousDump}.", $"Previous version's dump saved in {previousDump}.")));
            head.Add(new(Level.Info, L.S("Confira no dump novo os nomes e offsets usados no Mods.h. Depois: '2. Instalar no aparelho'.",
                "Check the names and offsets used in Mods.h against the new dump. Then: '2. Install on device'.")));
            return new(true, L.S("Jogo atualizado.", "Game updated."), head, Helpers.ParseGameInfo(File.ReadAllText(p.GameInfoFile)), index);
        }
        finally
        {
            if (!keepStaging)
                try { Fs.DeleteDir(staging); }
                catch (Exception e) { Emit(L.S($"[aviso] não consegui apagar a pasta temporária {staging}: {e.Message}", $"[warning] could not delete the temporary folder {staging}: {e.Message}")); }
        }
    }

    static (string Path, string Text) ProjectFile(GamePaths p, string relative)
    {
        var path = System.IO.Path.Combine(p.Project, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (!File.Exists(path)) throw new ToolError(L.S($"arquivo do projeto não encontrado: {path}. Nada foi alterado.", $"project file not found: {path}. Nothing was changed."));
        return (path, ApkText.ReadText(path));
    }

    static string? Define(string text, string name)
    {
        var m = Regex.Match(text, @"^\s*#define\s+" + name + "\\s+\"([^\"]*)\"", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Troca so o valor de um #define de texto; o resto do arquivo (que o usuario pode ter editado) fica igual.</summary>
    static string SetDefine(string text, string name, string value) =>
        Regex.Replace(text, @"^(\s*#define\s+" + name + "\\s+)\"[^\"]*\"", m => m.Groups[1].Value + NewProject.CString(value), RegexOptions.Multiline);

    /// <summary>versionName do jogo, anotado pelo apktool no apktool.yml.</summary>
    static string? VersionName(string apkDir)
    {
        var yml = Path.Combine(apkDir, "apktool.yml");
        if (!File.Exists(yml)) return null;
        var m = Regex.Match(File.ReadAllText(yml), @"versionName:\s*'?([^'\r\n]+)");
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    static string MainLib(string apkDir, GameInfo info) => Path.Combine(apkDir, "lib", info.Abis[^1], "libil2cpp.so");

    static bool SameFile(string a, string b)
    {
        if (!File.Exists(a) || !File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length) return false;
        using var x = File.OpenRead(a); using var y = File.OpenRead(b);
        return SHA256.HashData(x).AsSpan().SequenceEqual(SHA256.HashData(y));
    }

    static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
