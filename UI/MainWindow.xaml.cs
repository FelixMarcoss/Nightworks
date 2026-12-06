using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ModernWpf;
using ModMenuTool.Core;
using Microsoft.Win32;

namespace ModMenuTool.UI;

public partial class MainWindow : Window
{
    static string NoDevice => L.S("(nenhum - só gerar o APK)", "(none - just build the APK)");
    readonly Settings settings = Settings.Load();
    List<Device> devices = [];
    CancellationTokenSource? cts;
    Process? live;
    bool ready, busy;
    GamePaths? lastPaths;

    // dump
    Il2CppDump.DumpIndex? dumpIndex;
    string dumpLoadedPath = "";
    List<int> dumpHits = [];
    List<Method> dumpMethods = [];
    int dumpType = -1, searchVersion;
    string? autoClass;

    public MainWindow()
    {
        InitializeComponent();
        Localizer.Apply(this);
        InitLogPanel();
        StartLogTimer();
        CbLang.SelectedIndex = L.En ? 1 : 0;   // antes de ready=true: nao dispara a troca
        TbInput.Text = settings.Input; TbName.Text = settings.Name; TbBase.Text = settings.Base; NbWait.Value = settings.Wait;
        TgDark.IsOn = settings.Dark;
        // opcoes de linha de comando: --light | --dark | --page flow|dump|env
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--light")) TgDark.IsOn = false;
        if (args.Contains("--dark")) TgDark.IsOn = true;
        ApplyTheme();
        var ci = Array.IndexOf(args, "--classe");
        var bi = Array.IndexOf(args, "--buscar");
        if (args.Contains("--membros")) ChkMembers.IsChecked = true;
        if (ci >= 0 && ci + 1 < args.Length) { autoClass = args[ci + 1]; if (bi < 0) TbQuery.Text = autoClass; }
        if (bi >= 0 && bi + 1 < args.Length) TbQuery.Text = args[bi + 1];
        var ni = Array.IndexOf(args, "--nome"); var di = Array.IndexOf(args, "--pasta");   // so para testes
        if (ni >= 0 && ni + 1 < args.Length) TbName.Text = args[ni + 1];
        if (di >= 0 && di + 1 < args.Length) TbBase.Text = args[di + 1];
        var pi = Array.IndexOf(args, "--page");
        if (pi >= 0 && pi + 1 < args.Length)
            foreach (var it in Nav.MenuItems.OfType<ModernWpf.Controls.NavigationViewItem>())
                if ((string?)it.Tag == args[pi + 1]) Nav.SelectedItem = it;
        Closing += (_, _) => { if (!Environment.GetCommandLineArgs().Any(x => x is "--shot" or "--snap" or "--flood" or "--logui" or "--readme")) SaveSettings(); StopLive(); cts?.Cancel(); };
        Loaded += async (_, _) =>
        {
            ready = true;
            try { TemplateResource.EnsureExtracted(AppendLog); } catch (Exception ex) { AppendLog("[template] " + ex.Message); }
            await RefreshDevicesAsync(autoPick: true);
            AdoptExistingProject();
            RestoreProject();
            await Task.Delay(800);
            await StartupEnvAsync();
            { var a = Environment.GetCommandLineArgs(); var li = Array.IndexOf(a, "--logui"); if (li >= 0 && li + 1 < a.Length) { _ = LogUiAsync(a[li + 1]); return; } var fi = Array.IndexOf(a, "--flood"); if (fi >= 0 && fi + 1 < a.Length) { _ = FloodAsync(a[fi + 1]); return; } var ni2 = Array.IndexOf(a, "--snap"); if (ni2 >= 0 && ni2 + 1 < a.Length) { _ = SnapAsync(a[ni2 + 1]); return; } }
            { var a = Environment.GetCommandLineArgs(); var ri = Array.IndexOf(a, "--readme"); if (ri >= 0 && ri + 1 < a.Length) { _ = ReadmeShotsAsync(a[ri + 1]); return; } }
            { var a = Environment.GetCommandLineArgs(); var si = Array.IndexOf(a, "--shot"); if (si >= 0 && si + 1 < a.Length) { _ = ExShotAsync(a[si + 1]); return; } }
            if (Environment.GetCommandLineArgs().Contains("--baixar")) await DownloadMissingAsync(confirm: false);
        };
        SetLogVisible(true);
    }

    // =================================================================== tema e cores
    static bool Dark => ThemeManager.Current.ActualApplicationTheme == ApplicationTheme.Dark;
    Brush BrushFor(Level l) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(l switch
    {
        Level.Ok => Dark ? "#4ADE80" : "#15803D",
        Level.Warn => Dark ? "#FBBF24" : "#B45309",
        Level.Err => Dark ? "#F87171" : "#B91C1C",
        _ => Dark ? "#7CB3FF" : "#1D4ED8",
    }));
    static string LevelIcon(Level l) => l switch { Level.Ok => "✔", Level.Warn => "⚠", Level.Err => "✖", _ => "ℹ" };

    void ApplyTheme()
    {
        ThemeManager.Current.ApplicationTheme = TgDark.IsOn ? ApplicationTheme.Dark : ApplicationTheme.Light;
        AppTheme.Apply(TgDark.IsOn);
        if (lastFindings != null) ShowFindings(lastFindings);
    }

    void TgDark_Toggled(object sender, RoutedEventArgs e)
    {
        if (!ready && !IsLoaded) { }
        ApplyTheme();
        SaveSettings();
        UpdateDeviceHintColor();
        RenderDump();
        foreach (var tab in exTabs) tab.View.Repaint();
        DgExClasses.Items.Refresh();
    }

    void SetLogVisible(bool on)
    {
        LogRow.Height = on ? new GridLength(228) : new GridLength(0);
        LogPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }
    /// <summary>Trocar de idioma salva a escolha e reinicia o app (as telas e os textos sao montados na abertura).</summary>
    void CbLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || CbLang.SelectedItem is not ComboBoxItem { Tag: string lang } || lang == (L.En ? "en" : "pt")) return;
        void Voltar() { ready = false; CbLang.SelectedIndex = L.En ? 1 : 0; ready = true; }
        if (busy) { Warn(L.S("Aguarde", "Please wait"), L.S("Há uma tarefa em andamento. Troque o idioma quando ela terminar.", "A task is running. Change the language when it finishes.")); Voltar(); return; }
        var r = MessageBox.Show(lang == "en" ? "The app will restart to switch to English. Continue?" : "O app vai reiniciar para mudar para português. Continuar?",
            "Idioma / Language", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) { Voltar(); return; }
        settings.Lang = lang; SaveSettings();
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    void TgLog_Click(object sender, RoutedEventArgs e) => SetLogVisible(TgLog.IsChecked == true);

    void Nav_SelectionChanged(ModernWpf.Controls.NavigationView sender, ModernWpf.Controls.NavigationViewSelectionChangedEventArgs args)
    {
        var tag = (args.SelectedItem as ModernWpf.Controls.NavigationViewItem)?.Tag as string;
        BarMods.Visibility = tag == "flow" ? Visibility.Visible : Visibility.Collapsed;   // so faz sentido no Fluxo; libera espaco nas outras abas
        PageFlow.Visibility = tag == "flow" ? Visibility.Visible : Visibility.Collapsed;
        PageDump.Visibility = tag == "dump" ? Visibility.Visible : Visibility.Collapsed;
        PageEnv.Visibility = tag == "env" ? Visibility.Visible : Visibility.Collapsed;
        PageExplore.Visibility = tag == "explore" ? Visibility.Visible : Visibility.Collapsed;
        SetLogVisible(TgLog.IsChecked == true && tag != "explore");   // o Explorar precisa de altura; o log volta nas outras abas
        if (tag == "explore") _ = ExploreEnterAsync();
        if (tag == "env" && EnvPanel.Children.Count == 0) BtnEnvCheck_Click(this, new RoutedEventArgs());
    }

    // =================================================================== configuracoes e caminhos
    void SaveSettings()
    {
        settings.Input = TbInput.Text; settings.Name = TbName.Text; settings.Base = TbBase.Text;
        settings.Wait = (int)(double.IsNaN(NbWait.Value) ? 25 : NbWait.Value); settings.Dark = TgDark.IsOn;
        settings.Save();
    }

    GamePaths? PathsQuiet()
    {
        var name = TbName.Text.Trim(); var bas = TbBase.Text.Trim().Trim('"'); var src = TbInput.Text.Trim().Trim('"');
        if (name.Length == 0 || bas.Length == 0) return null;
        InputKind kind;
        try { kind = src.Length > 0 ? Helpers.ClassifyInput(src) : InputKind.None; } catch (ToolError) { kind = InputKind.None; }
        return new GamePaths(bas, name, kind, src.Length > 0 ? src : ".");
    }

    GamePaths? PathsOrWarn(bool needInput = false)
    {
        var p = PathsQuiet();
        if (p == null) { Warn(L.S("Faltou algo", "Something is missing"), L.S("Preencha o nome do jogo e a pasta de trabalho (ou use 'Abrir projeto existente').", "Fill in the game name and the working folder (or use 'Open existing project').")); return null; }
        if (needInput)
        {
            var src = TbInput.Text.Trim().Trim('"');
            if (src.Length == 0) { Warn(L.S("Faltou o jogo", "No game selected"), L.S("Escolha o APK (ou a pasta) do jogo para o passo 1.", "Choose the game APK (or folder) for step 1.")); return null; }
            try
            {
                if (!File.Exists(src) && !Directory.Exists(src)) throw new ToolError(L.S($"o arquivo/pasta não existe mais: {src}", $"the file/folder no longer exists: {src}"));
                Helpers.ClassifyInput(src);
            }
            catch (ToolError e) { Warn(L.S("Entrada inválida", "Invalid input"), e.Message); return null; }
        }
        return p;
    }

    static void Warn(string title, string text) => MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    void Inputs_Changed(object sender, EventArgs e)
    {
        if (!ready) return;
        SaveSettings();
        RefreshButtons();
    }

    void AdoptExistingProject()
    {
        var p = PathsQuiet();
        if (p is { HasProject: true }) return;
        var bas = TbBase.Text.Trim().Trim('"'); if (bas.Length == 0) bas = AppEnv.WorkDir;
        var found = Helpers.FindProjects(bas);
        if (found.Count > 0) { TbBase.Text = bas; TbName.Text = found[0]; }
    }

    void RestoreProject()
    {
        var p = PathsQuiet(); lastPaths = p;
        if (p is { HasProject: true })
        {
            ShowInfo(Helpers.ParseGameInfo(File.ReadAllText(p.GameInfoFile)));
            TxtStatus.Text = L.S("Projeto encontrado: edite o Mods.h/MenuUI.h e use Atualizar (se já instalou), ou continue pelo passo 2.", "Project found: edit Mods.h/MenuUI.h and use Update (if already installed), or continue with step 2.");
            if (File.Exists(p.DumpCs) && p.DumpCs != dumpLoadedPath) _ = LoadIndexAsync(p.DumpCs);
        }
        RefreshButtons();
    }

    void ShowInfo(Dictionary<string, string> info)
    {
        string G(string k) => L.GameInfo(info.GetValueOrDefault(k, "-"));
        InfoPkg.Text = G("Pacote");
        InfoUnity.Text = G("Versao Unity") + $"   (UNITY_VER {G("UNITY_VER / UNITY_PATCH_VER")})";
        InfoAbis.Text = G("ABIs usadas");
        InfoMeta.Text = G("global-metadata.dat");
        InfoAnti.Text = G("Anti-tamper");
    }

    void RefreshButtons()
    {
        var p = PathsQuiet();
        bool have = p is { HasProject: true }, upd = p is { CanUpdate: true }, idle = !busy;
        BtnPrepare.IsEnabled = idle; BtnOpenExisting.IsEnabled = idle;
        BtnInstall.IsEnabled = idle && have; BtnUpdate.IsEnabled = idle && upd;
        BtnGameUpdate.IsEnabled = idle && have;
        BtnEditMods.IsEnabled = BtnEditUi.IsEnabled = BtnOpenProject.IsEnabled = have;
        BtnRestore.IsEnabled = idle && have;
        BtnCancel.IsEnabled = busy;
        BtnDump.IsEnabled = idle && have;
        BtnDumpFolder.IsEnabled = p != null && Directory.Exists(p.DumpDir);
        BtnShowApk.IsEnabled = p != null && File.Exists(p.FinalApk);
        BtnOpenLog.IsEnabled = p != null && File.Exists(p.LaunchLog);
        BtnEnvCheck.IsEnabled = BtnEnvFix.IsEnabled = BtnEnvSetup.IsEnabled = idle;
    }

    // =================================================================== escolhas
    void BtnPickApk_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = L.S("Escolha o APK do jogo", "Choose the game APK"), Filter = "APK / XAPK|*.apk;*.xapk;*.apks;*.apkm|Todos|*.*" };
        if (d.ShowDialog() == true) SetInput(d.FileName);
    }

    void BtnPickFolder_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = L.S("Escolha a pasta descompilada com apktool", "Choose the folder decompiled with apktool") };
        if (d.ShowDialog() == true) SetInput(d.FolderName);
    }

    void BtnPickBase_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = L.S("Pasta onde os arquivos do jogo serão criados", "Folder where the game files will be created") };
        if (d.ShowDialog() == true) { TbBase.Text = d.FolderName; RestoreProject(); }
    }

    void SetInput(string path) { TbInput.Text = path; TbName.Text = Helpers.GuessGameName(path); RestoreProject(); }

    void BtnOpenExisting_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = L.S("Escolha a pasta do projeto (<Jogo>_Menu) ou a pasta que contém os projetos", "Choose the project folder (<Game>_Menu) or the folder that contains the projects"), InitialDirectory = TbBase.Text };
        if (d.ShowDialog() != true) return;
        var dir = d.FolderName.TrimEnd('\\');
        string bas, slug;
        if (dir.EndsWith("_Menu") && File.Exists(Path.Combine(dir, "GAME_INFO.md"))) { bas = Path.GetDirectoryName(dir)!; slug = Path.GetFileName(dir)[..^5]; }
        else
        {
            var found = Helpers.FindProjects(dir);
            if (found.Count == 0) { MessageBox.Show(L.S("Não achei nenhuma pasta <Jogo>_Menu com GAME_INFO.md ali.", "I found no <Game>_Menu folder with GAME_INFO.md there."), L.S("Nenhum projeto", "No project")); return; }
            (bas, slug) = (dir, found[0]);
        }
        TbBase.Text = bas; TbName.Text = slug; RestoreProject();
    }

    // =================================================================== aparelhos
    async Task RefreshDevicesAsync(bool autoPick = false)
    {
        var text = await Task.Run(() => AppEnv.Adb(["devices", "-l"]));
        if (AppEnv.FindAdb() == null)
        {
            TxtDeviceHint.Text = L.S("adb não encontrado (instale o Android SDK platform-tools).", "adb not found (install the Android SDK platform-tools)."); TxtDeviceHint.Foreground = BrushFor(Level.Err);
            CbDevice.ItemsSource = new[] { NoDevice }; CbDevice.SelectedIndex = 0; return;
        }
        devices = Helpers.ParseAdbDevices(text);
        var ready = devices.Where(d => d.State == "device").ToList();
        var items = new List<string> { NoDevice }; items.AddRange(ready.Select(d => d.Label));
        var prev = CbDevice.SelectedItem as string;
        CbDevice.ItemsSource = items;
        CbDevice.SelectedIndex = prev != null && items.Contains(prev) ? items.IndexOf(prev) : (autoPick && ready.Count > 0 ? 1 : 0);
        if (devices.Any(d => d.State == "unauthorized"))
        { TxtDeviceHint.Text = L.S("Aparelho conectado mas não autorizado: aceite 'Permitir depuração USB' na tela do celular.", "Device connected but not authorized: accept 'Allow USB debugging' on the phone screen."); TxtDeviceHint.Foreground = BrushFor(Level.Warn); }
    }

    string? SelectedSerial()
    {
        if (CbDevice.SelectedItem is not string s || s == NoDevice) return null;
        return devices.FirstOrDefault(d => d.Label == s)?.Serial;
    }

    Level hintLevel = Level.Info;
    void UpdateDeviceHintColor() => TxtDeviceHint.Foreground = BrushFor(hintLevel);

    async void CbDevice_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        var serial = SelectedSerial();
        if (serial == null) { hintLevel = Level.Info; TxtDeviceHint.Text = L.S("Sem aparelho selecionado: os botões 2 e Atualizar só vão gerar o APK.", "No device selected: step 2 and Update will only build the APK."); UpdateDeviceHintColor(); return; }
        var abi = (await Task.Run(() => AppEnv.Adb(["-s", serial, "shell", "getprop", "ro.product.cpu.abilist"]))).Trim();
        var (lvl, msg) = Helpers.DeviceKind(serial, abi);
        hintLevel = lvl; TxtDeviceHint.Text = msg; UpdateDeviceHintColor();
    }

    async void BtnRefresh_Click(object s, RoutedEventArgs e) => await RefreshDevicesAsync();

    // =================================================================== tarefas
    // o log chega de qualquer thread (as vezes milhares de linhas por segundo): vai para um amortecedor e a tela o desenha em blocos
    readonly LogBuffer logBuffer = new();
    DispatcherTimer? logTimer;
    void AppendLog(string line) => logBuffer.Add(line);
    void StartLogTimer()
    {
        // prioridade Background: cliques, minimizar/restaurar e desenho da janela passam na frente do log
        logTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        logTimer.Tick += (_, _) => FlushLog();
        logTimer.Start();
    }
    void FlushLog()
    {
        UpdateLogBar();
        if (logBuffer.Drain() is not { } d) return;
        if (d.Replace) TbLog.Text = d.Text; else TbLog.AppendText(d.Text);
    }
    void TbLog_TextChanged(object s, TextChangedEventArgs e) { if (ChkLogScroll?.IsChecked != false) TbLog.ScrollToEnd(); }

    List<Finding>? lastFindings;
    void ShowFindings(IEnumerable<Finding> findings)
    {
        lastFindings = findings.ToList();
        FindingsPanel.Children.Clear();
        foreach (var f in lastFindings)
            FindingsPanel.Children.Add(new TextBlock
            {
                Text = $"{LevelIcon(f.Level)}  {f.Message}", Foreground = BrushFor(f.Level), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2),
            });
    }

    async Task RunTaskAsync(Func<Workflow, TaskResult> job)
    {
        if (busy) return;
        busy = true; cts = new CancellationTokenSource();
        Progress.Visibility = Visibility.Visible; ShowFindings([]); RefreshButtons();
        var wf = new Workflow(AppendLog, s => Dispatcher.BeginInvoke(() => TxtStatus.Text = s), cts.Token);
        TaskResult? res = null; string? error = null;
        try { res = await Task.Run(() => job(wf)); }
        catch (OperationCanceledException) { error = "Cancelado."; }
        catch (ToolError e) { error = e.Message; }
        catch (Exception e) { error = $"{e.GetType().Name}: {e.Message}"; }
        busy = false; Progress.Visibility = Visibility.Collapsed;

        if (res != null)
        {
            TxtStatus.Text = res.Status; ShowFindings(res.Findings);
            if (res.Info != null) ShowInfo(res.Info);
            if (res.Dump != null) OnDumpReady(res.Dump, lastPaths?.DumpCs ?? "");
        }
        else { TxtStatus.Text = "Falhou."; ShowFindings([new(Level.Err, error!)]); AppendLog("[ERRO] " + error); }
        RefreshButtons();
    }

    async void BtnPrepare_Click(object s, RoutedEventArgs e)
    {
        var p = PathsOrWarn(needInput: true); if (p == null) return;
        lastPaths = p; SaveSettings();
        await RunTaskAsync(wf => wf.Prepare(p));
    }

    async void BtnGameUpdate_Click(object s, RoutedEventArgs e)
    {
        var p = PathsOrWarn(needInput: true); if (p == null) return;
        if (!p.HasProject) { Warn(L.S("Falta o passo 1", "Step 1 is missing"), L.S("Não há projeto deste jogo nesta pasta. Confira o nome do jogo e a pasta de trabalho, ou use o passo 1.", "There is no project for this game in this folder. Check the game name and the working folder, or use step 1.")); return; }
        var nl = Environment.NewLine;
        var msg = L.S("Arquivo novo:", "New file:") + nl + p.Source + nl + nl +
            L.S("SERÁ SUBSTITUÍDO:", "WILL BE REPLACED:") + nl +
            L.S($"• os arquivos do jogo em {p.Clean}", $"• the game files in {p.Clean}") + nl +
            L.S("• o dump (o anterior vira dump_anterior.cs)", "• the dump (the previous one becomes dump_anterior.cs)") + nl +
            L.S("• a cópia de trabalho e o APK com mod da versão antiga (apagados)", "• the working copy and the modded APK of the old version (deleted)") + nl + nl +
            L.S("SERÁ MANTIDO: Mods.h, MenuUI.h, .vscode e as regras do Explorar.", "WILL BE KEPT: Mods.h, MenuUI.h, .vscode and the Explorer rules.") + nl + nl +
            L.S("Se algo falhar antes da troca, nada é alterado. Continuar?", "If anything fails before the swap, nothing is changed. Continue?");
        if (MessageBox.Show(msg, L.S("Jogo atualizou", "Game updated"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        StopLive(); lastPaths = p; SaveSettings();
        await RunTaskAsync(wf => wf.UpdateGame(p));
    }

    async void BtnInstall_Click(object s, RoutedEventArgs e)
    {
        var p = PathsOrWarn(); if (p == null) return;
        if (!p.HasProject) { Warn(L.S("Falta o passo 1", "Step 1 is missing"), L.S("Rode o passo 1 (Preparar jogo) antes.", "Run step 1 (Prepare game) first.")); return; }
        lastPaths = p; var serial = SelectedSerial(); int wait = (int)NbWait.Value; bool fresh = ChkFresh.IsChecked == true;
        await RunTaskAsync(wf => wf.Install(p, serial, wait, fresh));
    }

    async void BtnUpdate_Click(object s, RoutedEventArgs e)
    {
        var p = PathsOrWarn(); if (p == null) return;
        if (!p.CanUpdate) { MessageBox.Show(L.S("Rode o passo 2 (Instalar no aparelho) uma vez antes de atualizar.", "Run step 2 (Install on device) once before updating."), L.S("Falta a instalação", "Installation is missing")); return; }
        lastPaths = p; var serial = SelectedSerial(); int wait = (int)NbWait.Value;
        await RunTaskAsync(wf => wf.UpdateMods(p, serial, wait));
    }

    async void BtnDump_Click(object s, RoutedEventArgs e)
    {
        var p = PathsOrWarn(); if (p == null) return;
        if (!p.HasProject) { Warn(L.S("Falta o passo 1", "Step 1 is missing"), L.S("Rode o passo 1 (Preparar jogo) antes: o dump usa os arquivos da pasta descompilada.", "Run step 1 (Prepare game) first: the dump uses the files from the decompiled folder.")); return; }
        lastPaths = p;
        await RunTaskAsync(wf => wf.Dump(p));
    }

    void BtnCancel_Click(object s, RoutedEventArgs e) { cts?.Cancel(); TxtStatus.Text = "Cancelando…"; }

    // =================================================================== abrir arquivos / pastas
    static void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { try { Process.Start("notepad.exe", path); } catch { } }
    }

    void BtnEditMods_Click(object s, RoutedEventArgs e) { if (PathsQuiet() is { } p && File.Exists(p.ModsH)) OpenPath(p.ModsH); }
    void BtnEditUi_Click(object s, RoutedEventArgs e) { if (PathsQuiet() is { } p && File.Exists(p.MenuUi)) OpenPath(p.MenuUi); }
    void BtnRestore_Click(object s, RoutedEventArgs e)
    {
        if (PathsQuiet() is not { HasProject: true } p) return;
        var msg = L.S("Isto troca o Mods.h e o MenuUI.h deste projeto pelos do template atual (exemplos novos, sem os seus hooks).", "This replaces this project\'s Mods.h and MenuUI.h with the ones from the current template (new examples, without your hooks).") + Environment.NewLine + Environment.NewLine +
                  L.S("Os seus dois arquivos atuais são copiados antes para:", "Your two current files are copied first to:") + Environment.NewLine + Path.Combine(p.Project, "_backup", "<data>") +
                  Environment.NewLine + Environment.NewLine + "Continuar?";
        var ok = MessageBox.Show(msg, L.S("Restaurar ao padrão", "Reset to default"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        try
        {
            var backup = ProjectFiles.RestoreDefaults(p);
            AppendLog(L.S($"[restaurar] Mods.h e MenuUI.h voltaram ao padrão. Backup dos anteriores: {backup}", $"[reset] Mods.h and MenuUI.h are back to default. Backup of the previous ones: {backup}"));
            TxtStatus.Text = L.S("Mods.h e MenuUI.h restaurados ao padrão.", "Mods.h and MenuUI.h reset to default.");
            ShowFindings([new(Level.Ok, L.S("Mods.h e MenuUI.h restaurados ao padrão do template.", "Mods.h and MenuUI.h reset to the template default.")),
                          new(Level.Info, L.S($"Os anteriores estão em {backup}", $"The previous ones are in {backup}")),
                          new(Level.Info, L.S("Clique em ⚡ Atualizar mods para compilar e ver o menu novo (os hooks que você tinha no Mods.h saíram: copie do backup o que precisar).", "Click ⚡ Update mods to build and see the new menu (the hooks you had in Mods.h are gone: copy what you need from the backup)."))]);
        }
        catch (Exception ex) { ShowFindings([new(Level.Err, ex.Message)]); }
    }

    void BtnOpenProject_Click(object s, RoutedEventArgs e) { if (PathsQuiet() is { } p && Directory.Exists(p.Project)) OpenPath(p.Project); }
    void BtnDumpFolder_Click(object s, RoutedEventArgs e) { if (PathsQuiet() is { } p && Directory.Exists(p.DumpDir)) OpenPath(p.DumpDir); }
    void BtnOpenLog_Click(object s, RoutedEventArgs e) { if (PathsQuiet() is { } p && File.Exists(p.LaunchLog)) OpenPath(p.LaunchLog); }
    void BtnShowApk_Click(object s, RoutedEventArgs e)
    {
        if (PathsQuiet() is { } p && File.Exists(p.FinalApk)) Process.Start("explorer.exe", $"/select,\"{p.FinalApk}\"");
    }

    // =================================================================== log ao vivo (adb logcat filtrado)
    void BtnLive_Click(object s, RoutedEventArgs e)
    {
        if (live != null) { StopLive(); return; }
        var adb = AppEnv.FindAdb(); if (adb == null) { Warn("adb", L.S("adb não encontrado.", "adb not found.")); return; }
        var serial = SelectedSerial();
        var psi = new ProcessStartInfo(adb) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (serial != null) { psi.ArgumentList.Add("-s"); psi.ArgumentList.Add(serial); }
        psi.ArgumentList.Add("logcat"); psi.ArgumentList.Add("-v"); psi.ArgumentList.Add("time");
        live = Process.Start(psi);
        live!.OutputDataReceived += (_, a) => { if (a.Data != null && ApkText.LogPattern.IsMatch(a.Data)) AppendLog(a.Data); };
        live.BeginOutputReadLine();
        BtnLive.Content = L.S("Parar log ao vivo", "Stop live log");
        AppendLog(L.S("--- log ao vivo iniciado (filtrado: MUFFIN, BNM, ShadowHook, crashes) ---", "--- live log started (filtered: MUFFIN, BNM, ShadowHook, crashes) ---"));
    }

    void StopLive()
    {
        try { live?.Kill(true); } catch { }
        live = null; BtnLive.Content = "Log ao vivo";
    }

    // =================================================================== ambiente
    async Task<List<Item>> RunEnvAsync(bool fix) => await Task.Run(() => EnvCheck.Check(fix));

    void RenderEnv(List<Item> items)
    {
        BtnEnvSetup.Visibility = !busy && items.Any(i => i.Level == Level.Err) ? Visibility.Visible : Visibility.Collapsed;
        EnvPanel.Children.Clear();
        foreach (var i in items)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var ic = new TextBlock { Text = LevelIcon(i.Level), Foreground = BrushFor(i.Level), FontWeight = FontWeights.Bold };
            var nm = new TextBlock { Text = i.Name, FontWeight = FontWeights.SemiBold };
            var dt = new TextBlock { Text = i.Detail, TextWrapping = TextWrapping.Wrap, Foreground = i.Level == Level.Err ? BrushFor(Level.Err) : (Brush)FindResource("SystemControlForegroundBaseMediumHighBrush") };
            Grid.SetColumn(nm, 1); Grid.SetColumn(dt, 2);
            row.Children.Add(ic); row.Children.Add(nm); row.Children.Add(dt);
            EnvPanel.Children.Add(row);
        }
        var bad = items.Count(i => i.Level == Level.Err);
        EnvPanel.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 10, 0, 0), FontWeight = FontWeights.SemiBold,
            Text = bad == 0 ? L.S($"Ambiente OK ({items.Count} itens conferidos).", $"Environment OK ({items.Count} items checked).") : L.S($"Faltam {bad} item(ns).", $"{bad} item(s) missing."),
            Foreground = BrushFor(bad == 0 ? Level.Ok : Level.Err),
        });
    }

    async void BtnEnvCheck_Click(object s, RoutedEventArgs e) { BtnEnvCheck.IsEnabled = false; RenderEnv(await RunEnvAsync(false)); BtnEnvCheck.IsEnabled = !busy; }
    async void BtnEnvFix_Click(object s, RoutedEventArgs e) { BtnEnvFix.IsEnabled = false; RenderEnv(await RunEnvAsync(true)); BtnEnvFix.IsEnabled = !busy; }

    async Task DownloadMissingAsync(bool confirm)
    {
        if (busy) return;
        var missing = Downloader.Missing();
        if (missing.Count == 0) { TxtEnvStatus.Text = L.S("Nada para baixar: todas as ferramentas do pacote já estão em tools\\.", "Nothing to download: all bundled tools are already in tools\\."); return; }
        if (confirm)
        {
            var lista = string.Join(Environment.NewLine, missing.Select(a => $"  • {a.Name} {a.Version}  ({Downloader.FormatSize(a.Size)})  de {a.Source}"));
            var total = Downloader.FormatSize(missing.Sum(a => a.Size));
            var r = MessageBox.Show(L.S($"Vou baixar {missing.Count} arquivo(s), cerca de {total}, para {AppEnv.ToolsDir}:{Environment.NewLine}{Environment.NewLine}{lista}", $"I will download {missing.Count} file(s), about {total}, to {AppEnv.ToolsDir}:{Environment.NewLine}{Environment.NewLine}{lista}") +
                L.S($"{Environment.NewLine}{Environment.NewLine}Cada um é conferido por SHA-256; se não bater, é descartado. Continuar?", $"{Environment.NewLine}{Environment.NewLine}Each one is checked with SHA-256 and discarded if it does not match. Continue?"),
                L.S("Baixar o que falta", "Download what is missing"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        busy = true; RefreshButtons(); Progress.Visibility = Visibility.Visible; TxtEnvStatus.Text = "Baixando…";
        cts = new CancellationTokenSource();
        try
        {
            await Downloader.DownloadAsync(missing, l => Dispatcher.BeginInvoke(() => { AppendLog("[baixar] " + l); TxtEnvStatus.Text = l; }), cts.Token);
            TxtEnvStatus.Text = L.S("Download concluído e conferido.", "Download finished and verified.");
        }
        catch (ToolError ex) { TxtEnvStatus.Text = ex.Message; AppendLog("[baixar] ERRO: " + ex.Message); }
        catch (OperationCanceledException) { TxtEnvStatus.Text = "Cancelado."; }
        catch (Exception ex) { TxtEnvStatus.Text = $"{ex.GetType().Name}: {ex.Message}"; AppendLog("[baixar] ERRO: " + ex.Message); }
        busy = false; Progress.Visibility = Visibility.Collapsed; RefreshButtons();
        RenderEnv(await RunEnvAsync(false));
    }

    async Task StartupEnvAsync()
    {
        var items = await RunEnvAsync(false);
        var bad = items.Where(i => i.Level == Level.Err).Select(i => i.Name).ToList();
        if (bad.Count > 0 && lastFindings is not { Count: > 0 })
            ShowFindings([new(Level.Warn, $"Ambiente incompleto ({bad.Count}): {string.Join(", ", bad)}. Veja a aba Ambiente.")]);
        RenderEnv(items);
        if (!setupAsked && bad.Count > 0 && !Environment.GetCommandLineArgs().Contains("--sem-setup"))
        {
            setupAsked = true;
            var plan = await Task.Run(EnvSetup.Plan);
            if (plan.Count > 0)
            {
                foreach (var it in Nav.MenuItems.OfType<ModernWpf.Controls.NavigationViewItem>()) if ((string?)it.Tag == "env") Nav.SelectedItem = it;
                await SetupAsync(plan);
            }
        }
    }

    // =================================================================== aba Dump
    async Task LoadIndexAsync(string cs)
    {
        dumpLoadedPath = cs; TxtDumpStatus.Text = L.S("Carregando o dump existente…", "Loading the existing dump…");
        try { var ix = await Task.Run(() => new Il2CppDump.DumpIndex(cs)); OnDumpReady(ix, cs); }
        catch (Exception e) { TxtDumpStatus.Text = L.S($"Falhou ao ler o dump: {e.Message}", $"Failed to read the dump: {e.Message}"); }
    }

    void OnDumpReady(Il2CppDump.DumpIndex ix, string path)
    {
        dumpIndex = ix; dumpLoadedPath = path;
        TxtDumpStatus.Text = L.S($"Dump carregado: {ix.Count} tipos  ({ix.Path})", $"Dump loaded: {ix.Count} types  ({ix.Path})");
        TbQuery_TextChanged(this, new RoutedEventArgs());
    }

    List<int> hitCounts = [];

    async void TbQuery_TextChanged(object? s, RoutedEventArgs e)
    {
        if (!ready || dumpIndex == null) return;
        var ix = dumpIndex; var q = TbQuery.Text; bool members = ChkMembers.IsChecked == true;
        int v = ++searchVersion;
        if (members) await Task.Delay(250);   // debounce: a busca em membros varre o arquivo todo
        if (v != searchVersion) return;
        var (hits, counts) = await Task.Run(() =>
        {
            var h = ix.Search(q, members);
            // com busca por membro, mostra em quantas linhas de cada classe o termo aparece
            var c = members && q.Trim().Length >= 2 ? h.Select(t => ix.CountLines(t, q)).ToList() : h.Select(_ => 0).ToList();
            return (h, c);
        });
        if (v != searchVersion) return;
        dumpHits = hits; hitCounts = counts;
        LbTypes.ItemsSource = hits.Select((i, n) => (object)DumpHighlighter.TypeItem(ix.Ns[i], ix.Name[i], ix.Kind[i], Dark, counts[n])).ToList();
        TxtCount.Text = (hits.Count >= 400 ? L.S("400+ resultados (refine a busca)", "400+ results (refine your search)") : $"{hits.Count} resultado(s)") +
                        (members && q.Trim().Length >= 2 ? L.S("  ·  o número azul é em quantas linhas da classe o termo aparece", "  ·  the blue number is how many lines of the class contain the term") : "");
        if (autoClass != null)
        {
            int k = hits.FindIndex(i => ix.Name[i] == autoClass); autoClass = null;
            if (k >= 0) { LbTypes.SelectedIndex = k; if (LbMethods.SelectedIndex < 0 && LbMethods.Items.Count > 2) LbMethods.SelectedIndex = 2; }
        }
    }

    ClassView? classView;
    int matchIdx = -1, classStartLine = 1;
    string findTerm = "";
    string snippetText = "";

    void LbTypes_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (dumpIndex == null || LbTypes.SelectedIndex < 0 || LbTypes.SelectedIndex >= dumpHits.Count) return;
        dumpType = dumpHits[LbTypes.SelectedIndex];
        dumpMethods = dumpIndex.Methods(dumpType);
        classStartLine = dumpIndex.StartLine(dumpType);
        findTerm = TbQuery.Text.Trim();
        snippetText = "";
        RenderDump(resetMatch: true);
        // seleciona o metodo que casa com a busca (o esqueleto do hook ja aparece)
        if (findTerm.Length >= 2)
        {
            int k = dumpMethods.FindIndex(m => m.Name.Contains(findTerm, StringComparison.OrdinalIgnoreCase));
            if (k >= 0) { LbMethods.SelectedIndex = k; LbMethods.ScrollIntoView(LbMethods.Items[k]); }
        }
    }

    /// <summary>Redesenha (colorido) a classe, a lista de metodos e o snippet no tema atual.</summary>
    void RenderDump(bool resetMatch = false)
    {
        if (dumpIndex == null || dumpType < 0) return;
        int sel = LbMethods.SelectedIndex;
        classView = DumpHighlighter.Class(dumpIndex.Text(dumpType), Dark, findTerm);
        RbClass.Document = classView.Doc;
        LbMethods.ItemsSource = dumpMethods.Select(m => (object)DumpHighlighter.MethodItem(m, Dark)).ToList();
        if (sel >= 0 && sel < dumpMethods.Count) LbMethods.SelectedIndex = sel;
        RbSnippet.Document = DumpHighlighter.Cpp(snippetText, Dark);
        var hits = dumpHits; var ix = dumpIndex; int t = LbTypes.SelectedIndex;
        if (LbTypes.Items.Count == hits.Count)
        {
            LbTypes.SelectionChanged -= LbTypes_SelectionChanged;
            LbTypes.ItemsSource = hits.Select((i, n) => (object)DumpHighlighter.TypeItem(ix.Ns[i], ix.Name[i], ix.Kind[i], Dark, n < hitCounts.Count ? hitCounts[n] : 0)).ToList();
            LbTypes.SelectedIndex = t;
            LbTypes.SelectionChanged += LbTypes_SelectionChanged;
        }
        int count = classView.Matches.Count;
        matchIdx = count == 0 ? -1 : resetMatch ? 0 : Math.Clamp(matchIdx, 0, count - 1);
        ShowMatch();
    }

    /// <summary>Marca a ocorrencia atual (cor forte), rola ate ela e escreve em qual linha esta.</summary>
    void ShowMatch()
    {
        var v = classView;
        if (v == null) return;
        foreach (var r in v.AllHits) r.Background = DumpHighlighter.HitBrush(Dark);
        int n = v.Matches.Count;
        BtnPrevMatch.IsEnabled = BtnNextMatch.IsEnabled = n > 1;
        if (n == 0 || matchIdx < 0)
        {
            TxtMatch.Text = findTerm.Length >= 2
                ? L.S($"“{findTerm}” não aparece no código desta classe (só no nome ou em outra classe).", $"“{findTerm}” does not appear in this class\'s code (only in its name or in another class).")
                : L.S("Digite um termo na busca para ele ser destacado e localizado aqui.", "Type a search term to highlight and locate it here.");
            return;
        }
        var m = v.Matches[matchIdx];
        foreach (var r in m.Runs) r.Background = DumpHighlighter.HitCurrentBrush(Dark);
        var target = m.Runs[0];
        // o documento acabou de ser trocado: espera o layout e entao rola ate a linha (no terco de cima da caixa)
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            RbClass.UpdateLayout();
            var r = target.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            if (r.IsEmpty) return;
            RbClass.ScrollToVerticalOffset(Math.Max(0, RbClass.VerticalOffset + r.Top - RbClass.ActualHeight / 3));
            if (r.Left < 0 || r.Left > RbClass.ActualWidth - 120)
                RbClass.ScrollToHorizontalOffset(Math.Max(0, RbClass.HorizontalOffset + r.Left - RbClass.ActualWidth / 2));
        });
        TxtMatch.Text = L.S($"“{findTerm}”: {n} linha(s) nesta classe.  Ocorrência {matchIdx + 1}/{n}: linha {m.Line + 1} da classe  ·  linha {(classStartLine + m.Line):N0} do dump.cs", $"“{findTerm}”: {n} line(s) in this class.  Match {matchIdx + 1}/{n}: line {m.Line + 1} of the class  ·  line {(classStartLine + m.Line):N0} of dump.cs");
    }

    void BtnNextMatch_Click(object s, RoutedEventArgs e) { if (classView is { Matches.Count: > 0 }) { matchIdx = (matchIdx + 1) % classView.Matches.Count; ShowMatch(); } }
    void BtnPrevMatch_Click(object s, RoutedEventArgs e) { if (classView is { Matches.Count: > 0 }) { matchIdx = (matchIdx - 1 + classView.Matches.Count) % classView.Matches.Count; ShowMatch(); } }

    void LbMethods_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (dumpIndex == null || dumpType < 0 || LbMethods.SelectedIndex < 0) return;
        snippetText = Il2CppDump.BnmSnippet(dumpIndex.Ns[dumpType], dumpIndex.Name[dumpType], dumpMethods[LbMethods.SelectedIndex]);
        RbSnippet.Document = DumpHighlighter.Cpp(snippetText, Dark);
    }

    void BtnCopySnippet_Click(object s, RoutedEventArgs e)
    {
        if (snippetText.Length > 0) { Clipboard.SetText(snippetText); TxtDumpStatus.Text = L.S("Trecho copiado: cole no Mods.h.", "Snippet copied: paste it into Mods.h."); }
    }
}
