using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

public record TaskResult(bool Ok, string Status, List<Finding> Findings, Dictionary<string, string>? Info = null,
                         Il2CppDump.DumpIndex? Dump = null);

/// <summary>Os tres passos da janela (preparar, instalar/atualizar, dump), com o mesmo comportamento da versao Python.</summary>
public partial class Workflow(Action<string> emit, Action<string> status, CancellationToken ct)
{
    readonly List<string> lines = [];
    Log MakeLog() => new(l => { lines.Add(l); emit(l); });

    void Emit(string l) { lines.Add(l); emit(l); }

    // ------------------------------------------------------------ passo 1
    public TaskResult Prepare(GamePaths p)
    {
        var log = MakeLog();
        Directory.CreateDirectory(p.Base);
        status(L.S("Passo 1: preparando o APK…", "Step 1: preparing the APK…"));
        var source = p.Source;
        var java = AppEnv.FindJava() ?? throw new ToolError(L.S("java nao encontrado.", "java not found."));
        bool reaproveitou = p.Kind is InputKind.Apk or InputKind.Bundle && File.Exists(Path.Combine(p.Clean, "AndroidManifest.xml"));

        if (p.Kind == InputKind.Bundle)
        {
            if (File.Exists(p.MergedApk)) Emit($"APK já unido: {Path.GetFileName(p.MergedApk)} (reaproveitando)");
            else
            {
                var editor = Injector.FindJars([AppEnv.ToolsDir], "APKEditor*.jar").FirstOrDefault()
                             ?? throw new ToolError(L.S("APKEditor.jar nao encontrado em tools/.", "APKEditor.jar not found in tools/."));
                status(L.S("Unindo os APKs divididos (pode demorar alguns minutos)…", "Merging the split APKs (may take a few minutes)…"));
                var r = Proc.Run(java, ["-jar", editor, "m", "-i", p.Source, "-o", p.MergedApk, "-f"], onLine: Emit, ct: ct);
                if (r.ExitCode != 0 || !File.Exists(p.MergedApk)) throw new ToolError(L.S("falhou ao unir o XAPK/APKS (veja o log).", "failed to merge the XAPK/APKS (see the log)."));
            }
            source = p.MergedApk;
        }
        if (p.Kind is InputKind.Apk or InputKind.Bundle)
        {
            if (File.Exists(Path.Combine(p.Clean, "AndroidManifest.xml"))) Emit($"Já descompilado: {p.Clean} (reaproveitando)");
            else
            {
                var versions = new Dictionary<string, string>();
                foreach (var j in Injector.FindJars([AppEnv.ToolsDir], "apktool*.jar"))
                    if (AppEnv.JarVersion(java, j) is { } v) versions[j] = v;
                var (apktool, why) = ApkText.PickApktool(versions, null);
                if (apktool == null) throw new ToolError(L.S("apktool.jar nao encontrado em tools/.", "apktool.jar not found in tools/."));
                status(L.S("Descompilando o jogo com o apktool (pode demorar)…", "Decompiling the game with apktool (may take a while)…"));
                Emit($"apktool: {why}");
                var r = Proc.Run(java, ["-jar", apktool, "d", source, "-o", p.Clean, "-f"], onLine: Emit, ct: ct);
                if (r.ExitCode != 0) throw new ToolError(L.S("apktool falhou ao descompilar (veja o log).", "apktool failed to decompile (see the log)."));
            }
        }
        if (p.HasProject) Emit($"Projeto do menu já existe: {Path.GetFileName(p.Project)} (mantido; o seu Mods.h não é sobrescrito)");
        else
        {
            status(L.S("Gerando o projeto do menu…", "Creating the menu project…"));
            NewProject.Create(p.Clean, p.Name, p.Project, log);
        }

        var info = Helpers.ParseGameInfo(File.ReadAllText(p.GameInfoFile));
        var f = new List<Finding>();
        if (info.GetValueOrDefault("Anti-tamper", "").StartsWith("**SIM"))
            f.Add(new(Level.Err, L.S("Este jogo tem PairIP (anti-tamper). Você pode continuar, mas ele vai fechar ao abrir, antes do menu.", "This game has PairIP (anti-tamper). You can continue, but it will close on launch, before the menu.")));
        if (info.GetValueOrDefault("global-metadata.dat", "").Contains("criptografado"))
            f.Add(new(Level.Warn, L.S("global-metadata.dat criptografado: o Il2CppDumper não vai ler direto.", "global-metadata.dat is encrypted: Il2CppDumper cannot read it directly.")));
        if (reaproveitou) f.Add(new(Level.Warn, L.S("Usei os arquivos já descompilados antes. Se o jogo atualizou, clique em 'Jogo atualizou'.",
            "I reused the previously decompiled files. If the game has been updated, click 'Game updated'.")));
        if (f.Count == 0) f.Add(new(Level.Ok, L.S("Jogo preparado. Próximo: '2. Instalar no aparelho'.", "Game prepared. Next: '2. Install on device'.")));
        return new(true, L.S("Passo 1 concluído.", "Step 1 complete."), f, info);
    }

    // ------------------------------------------------------------ passo 2
    public TaskResult Install(GamePaths p, string? serial, int wait, bool fresh)
    {
        status(L.S("Passo 2: injetando…", "Step 2: injecting…"));
        var log = MakeLog();
        bool reuse = Directory.Exists(p.Work) && !fresh;
        if (Directory.Exists(p.Work) && fresh) { Emit("Apagando a cópia de trabalho anterior…"); Fs.DeleteDir(p.Work); }
        if (!Directory.Exists(p.Work))
        {
            status(L.S("Copiando o jogo para a pasta de trabalho (pode demorar)…", "Copying the game to the working folder (may take a while)…"));
            Emit($"Copiando {Path.GetFileName(p.Clean)} -> {Path.GetFileName(p.Work)}");
            CopyIgnoringBuild(p.Clean, p.Work);
        }
        status(L.S("Compilando o menu, injetando, assinando", "Building the menu, injecting, signing") + (serial != null ? L.S(" e instalando…", " and installing…") : "…"));
        return RunInjector(p, new InjectOptions
        {
            ModProject = p.Project, Install = serial != null, Build = true, Device = serial, WaitSeconds = wait, Force = reuse,
        }, L.S("Passo 2 concluído.", "Step 2 complete."));
    }

    // ------------------------------------------------------------ passo 3
    public TaskResult UpdateMods(GamePaths p, string? serial, int wait)
    {
        status(L.S("Atualizando os mods: compilando a .so, trocando no APK, assinando…", "Updating mods: building the .so, swapping it in the APK, signing…"));
        return RunInjector(p, new InjectOptions
        {
            ModProject = p.Project, Update = true, Install = serial != null, Device = serial, WaitSeconds = wait,
        }, L.S("Mods atualizados.", "Mods updated."));
    }

    TaskResult RunInjector(GamePaths p, InjectOptions o, string okStatus)
    {
        var log = MakeLog();
        bool ok = true;
        try { new Injector(log, ct).Run(p.Work, o); }
        catch (ToolError e) { ok = false; Emit($"[inject] ERRO: {e.Message}"); }
        var diag = Diagnose.Run(lines);
        if (!ok && !diag.Any(d => d.Level == Level.Err)) diag.Add(new(Level.Err, L.S("A injecao terminou com erro.", "Injection finished with an error.")));
        return new(ok, ok ? okStatus : L.S("Falhou.", "Failed."), diag);
    }

    static void CopyIgnoringBuild(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            if (Path.GetFileName(d) != "build") CopyIgnoringBuild(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    // ------------------------------------------------------------ dump
    public TaskResult Dump(GamePaths p)
    {
        var (so, meta) = Il2CppDump.FindGameFiles(p.Clean);
        if (so == null || meta == null) throw new ToolError(L.S($"libil2cpp.so ou global-metadata.dat nao encontrados em {p.Clean}", $"libil2cpp.so or global-metadata.dat not found in {p.Clean}"));
        if (!Il2CppDump.MetadataIsPlain(meta))
            throw new ToolError(L.S("global-metadata.dat criptografado/ofuscado: o dumper nao le direto (precisa do metadata decifrado).", "global-metadata.dat is encrypted/obfuscated: the dumper cannot read it directly (needs decrypted metadata)."));
        var exe = Il2CppDump.FindDumperExe() ?? throw new ToolError(L.S("Il2CppDumper.exe nao encontrado em tools/il2cppdumper/.", "Il2CppDumper.exe not found in tools/il2cppdumper/."));
        Il2CppDump.PrepareDumper(exe);
        status(L.S("Gerando o dump (cerca de 20 s num jogo grande)…", "Generating the dump (about 20 s for a big game)…"));
        var (code, cs) = Il2CppDump.RunDumper(exe, so, meta, p.DumpDir, Emit, ct);
        if (code != 0 || !File.Exists(cs) || new FileInfo(cs).Length == 0)
            throw new ToolError(L.S("o Il2CppDumper falhou (veja o log; uma Unity muito nova pode nao ser suportada).", "Il2CppDumper failed (see the log; a very new Unity version may not be supported)."));
        status(L.S("Indexando o dump…", "Indexing the dump…"));
        var ix = new Il2CppDump.DumpIndex(cs);
        var dlls = Directory.Exists(Path.Combine(p.DumpDir, "DummyDll")) ? Directory.GetFiles(Path.Combine(p.DumpDir, "DummyDll"), "*.dll") : [];
        var f = new List<Finding> { new(Level.Ok, L.S($"Dump gerado: {ix.Count} tipos ({new FileInfo(cs).Length / 1_000_000} MB). Veja a aba Dump.", $"Dump created: {ix.Count} types ({new FileInfo(cs).Length / 1_000_000} MB). See the Dump tab.")) };
        f.Add(dlls.Length > 0
            ? new(Level.Ok, L.S($"DLLs para o dnSpy: {dlls.Length} arquivos em {Path.Combine(p.DumpDir, "DummyDll")} (só assinaturas, sem o corpo do código).",
                $"DLLs for dnSpy: {dlls.Length} files in {Path.Combine(p.DumpDir, "DummyDll")} (signatures only, no method bodies)."))
            : new(Level.Warn, L.S("O dumper não gerou a pasta DummyDll (veja o log).", "The dumper did not create the DummyDll folder (see the log).")));
        return new(true, L.S("Dump pronto.", "Dump ready."), f, null, ix);
    }
}
