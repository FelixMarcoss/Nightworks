using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ModMenuTool.Core;
using ModMenuTool.Explorer;

namespace ModMenuTool.UI;

/// <summary>Aba "Explorar": separa as classes do dump por funcao (regras por nome); cada classe aberta ganha a sua aba (membros, codigo, usos, hook).</summary>
public partial class MainWindow
{
    sealed class ExRow
    {
        public string Nome { get; init; } = "";
        public string Dominio { get; init; } = "";
        public string Sub { get; init; } = "";
        public int Metodos { get; init; }
        public string Conf { get; init; } = "";
        public Tipo T { get; init; } = null!;
    }

    /// <summary>Uma aba de classe. Preview = aba de previa (italico): o clique simples na lista a reaproveita; duplo clique a torna fixa.</summary>
    sealed class ExTab
    {
        public TabItem Item = null!;
        public ExClassView View = null!;
        public TextBlock Label = null!;
        public bool Preview;
    }

    ExWorkspace? exWs;
    Dados? exData;
    Taxonomia? exTx;
    string exSlug = "", exDumpPath = "", exGameName = "";
    List<ExRow> exAll = [];
    readonly List<ExTab> exTabs = [];
    bool exInit, exBusy, exSyncing;

    // ------------------------------------------------------------------ entrada / carga
    async Task ExploreEnterAsync()
    {
        if (exBusy) return;
        var p = PathsQuiet();
        if (p == null || !File.Exists(p.DumpCs))
        {
            TxtExStatus.Text = L.S("Ainda não há dump deste jogo. Rode o passo 1 (Preparar jogo) e gere o dump na aba Dump; depois volte aqui.", "There is no dump for this game yet. Run step 1 (Prepare game) and generate the dump in the Dump tab, then come back.");
            SetExEnabled(false); return;
        }
        if (exWs != null && exData != null && exDumpPath == p.DumpCs && exWs.CacheValido(p.DumpCs)) return;   // ja carregado
        exWs = new ExWorkspace(Path.Combine(p.DumpDir, "explorer"));
        exSlug = p.Slug; exDumpPath = p.DumpCs; exGameName = p.Name;
        if (exWs.CacheValido(p.DumpCs)) await ExLoadAsync(); else await ExIndexAsync();
    }

    async Task ExLoadAsync()
    {
        var ws = exWs!; var slug = exSlug;
        exBusy = true; SetExEnabled(false); TxtExStatus.Text = L.S("Carregando o índice…", "Loading the index…");
        try
        {
            var (d, tx) = await Task.Run(() => { var d = ws.Carregar(); var tx = ws.CarregarRegras(slug); ws.AplicarOverrides(d, tx); return (d, tx); });
            ExAttach(d, tx);
        }
        catch (Exception e) { TxtExStatus.Text = L.S($"Cache ilegível ({e.Message}): reindexando…", $"Unreadable cache ({e.Message}): reindexing…"); exBusy = false; await ExIndexAsync(); return; }
        finally { exBusy = false; }
    }

    async Task ExIndexAsync()
    {
        var ws = exWs!; var slug = exSlug; var dump = exDumpPath;
        exBusy = true; SetExEnabled(false);
        var prog = new Progress<string>(s => TxtExStatus.Text = s);
        TxtExStatus.Text = L.S("Lendo o dump.cs e classificando (cerca de 20 s)…", "Reading dump.cs and classifying (about 20 s)…");
        try
        {
            var d = await Task.Run(() => ws.Indexar(dump, slug, prog));
            var tx = ws.CarregarRegras(slug);
            ExAttach(d, tx);
        }
        catch (Exception e) { TxtExStatus.Text = L.S("Falhou ao indexar: ", "Indexing failed: ") + e.Message; AppendLog("[explorar] " + e); }
        finally { exBusy = false; }
    }

    void ExAttach(Dados d, Taxonomia tx)
    {
        bool mesmoIndice = ReferenceEquals(exData, d);        // reclassificar reaproveita os mesmos objetos; reindexar cria novos
        exData = d; exTx = tx;
        ExBuildRows();
        exInit = false;
        ExFillFilters();
        exInit = true;
        SetExEnabled(true);
        if (mesmoIndice) foreach (var tab in exTabs) tab.View.RefreshInfo(); else ExRemapTabs(d);
        ExApply(autoSelect: exTabs.Count == 0);
        var jg = d.Tipos.Where(t => t.Jogo && !t.Gerado).ToList();
        int ok = jg.Count(t => t.Dominio != "OUTRO");
        TxtExStatus.Text = L.S($"{jg.Count:N0} classes do jogo · {jg.Sum(t => t.NMethods):N0} métodos · {100.0 * ok / Math.Max(1, jg.Count):0}% classificadas · regras: {Path.GetFileName(exWs!.Regras)} ({tx.Regras.Count} regras)", $"{jg.Count:N0} game classes · {jg.Sum(t => t.NMethods):N0} methods · {100.0 * ok / Math.Max(1, jg.Count):0}% classified · rules: {Path.GetFileName(exWs!.Regras)} ({tx.Regras.Count} rules)");
    }

    /// <summary>Depois de reindexar os objetos mudam: religa cada aba pelo nome da classe (e fecha as que sumiram do dump).</summary>
    void ExRemapTabs(Dados d)
    {
        var porNome = new Dictionary<string, Tipo>();
        foreach (var t in d.Tipos.Where(t => t.Jogo)) porNome.TryAdd(t.Nome, t);
        foreach (var tab in exTabs.ToList())
        {
            if (tab.View.Tipo != null && porNome.TryGetValue(tab.View.Tipo.Nome, out var novo)) { tab.View.Load(d, novo); ExSetHeader(tab); }
            else ExCloseTab(tab);
        }
    }

    void SetExEnabled(bool on)
    {
        foreach (var c in new Control[] { TbExQuery, CbExDom, CbExSub, CbExConf, BtnExReindex, BtnExFolder, BtnExProfile, BtnExImport })
            c.IsEnabled = on;
    }

    void ExBuildRows()
    {
        exAll = exData!.Tipos.Where(t => t.Jogo && !t.Gerado)
            .Select(t => new ExRow { Nome = t.Nome, Dominio = t.Dominio, Sub = t.Sub, Metodos = t.NMethods, Conf = t.Conf.Length == 0 ? "-" : t.Conf, T = t })
            .OrderByDescending(r => r.Metodos).ToList();
    }

    // ------------------------------------------------------------------ filtros
    static string? ExKey(ComboBox cb) => (cb.SelectedItem as ComboBoxItem)?.Tag as string;

    void ExFillFilters()
    {
        CbExDom.Items.Clear();
        CbExDom.Items.Add(new ComboBoxItem { Content = L.S("Todos os domínios", "All domains"), Tag = "" });
        foreach (var g in exAll.GroupBy(r => r.Dominio).OrderByDescending(g => g.Count()))
        {
            var nome = L.Domain(g.Key, exTx!.PorChave.TryGetValue(g.Key, out var dd) ? dd.Nome : g.Key);
            CbExDom.Items.Add(new ComboBoxItem { Content = $"{L.Code(g.Key)} — {nome} ({g.Count():N0})", Tag = g.Key });
        }
        CbExDom.SelectedIndex = 0;
        ExFillSubs();
        CbExConf.Items.Clear();
        foreach (var (txt, key) in new[] { (L.S("Toda confiança", "Any confidence"), ""), (L.S("alta", "high"), "alta"), (L.S("média", "medium"), "media"), (L.S("baixa", "low"), "baixa"), (L.S("sem sinal", "no signal"), "-") })
            CbExConf.Items.Add(new ComboBoxItem { Content = txt, Tag = key });
        CbExConf.SelectedIndex = 0;
    }

    void ExFillSubs()
    {
        var dom = ExKey(CbExDom) ?? "";
        var keep = ExKey(CbExSub) ?? "";
        CbExSub.Items.Clear();
        CbExSub.Items.Add(new ComboBoxItem { Content = L.S("Todos os subdomínios", "All subdomains"), Tag = "" });
        foreach (var g in exAll.Where(r => dom.Length == 0 || r.Dominio == dom).GroupBy(r => r.Sub).OrderByDescending(g => g.Count()))
            CbExSub.Items.Add(new ComboBoxItem { Content = $"{L.Sub(g.Key)} ({g.Count():N0})", Tag = g.Key });
        int i = CbExSub.Items.Cast<ComboBoxItem>().ToList().FindIndex(x => (string?)x.Tag == keep);
        CbExSub.SelectedIndex = i > 0 ? i : 0;
    }

    void ExFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!exInit || exData == null) return;
        if (ReferenceEquals(sender, CbExDom)) { exInit = false; ExFillSubs(); exInit = true; }
        ExApply();
    }

    /// <summary>autoSelect: seleciona a 1a linha (o que abre/atualiza a aba de previa). Falso: so atualiza a lista e mantem as abas como estao.</summary>
    void ExApply(bool autoSelect = true)
    {
        if (exData == null) return;
        string dom = ExKey(CbExDom) ?? "", sub = ExKey(CbExSub) ?? "", conf = ExKey(CbExConf) ?? "", q = TbExQuery.Text.Trim();
        IEnumerable<ExRow> r = exAll;
        if (dom.Length > 0) r = r.Where(x => x.Dominio == dom);
        if (sub.Length > 0) r = r.Where(x => x.Sub == sub);
        if (conf.Length > 0) r = r.Where(x => x.Conf == conf);
        if (q.Length > 0)
            r = r.Where(x => x.Nome.Contains(q, StringComparison.OrdinalIgnoreCase) || x.T.Ns.Contains(q, StringComparison.OrdinalIgnoreCase)
                             || x.T.Base.Contains(q, StringComparison.OrdinalIgnoreCase) || x.T.Tags.Contains(q, StringComparison.OrdinalIgnoreCase) || L.Tags(x.T.Tags).Contains(q, StringComparison.OrdinalIgnoreCase));
        var list = r.ToList();
        exSyncing = true;
        try { DgExClasses.ItemsSource = list; } finally { exSyncing = false; }
        TxtExCount.Text = L.S($"{list.Count:N0} classes · {list.Sum(x => x.Metodos):N0} métodos", $"{list.Count:N0} classes · {list.Sum(x => x.Metodos):N0} methods");
        if (autoSelect && list.Count > 0) DgExClasses.SelectedIndex = 0;
        else if (ExCurrent()?.View.Tipo is { } atual) ExSyncList(atual);
    }

    // ------------------------------------------------------------------ abas de classes
    ExTab? ExCurrent() => exTabs.FirstOrDefault(x => ReferenceEquals(x.Item, TabsEx.SelectedItem));

    void ExSetHeader(ExTab tab)
    {
        tab.Label.Text = tab.View.Tipo?.Nome ?? "";
        tab.Label.ToolTip = tab.View.Tipo?.Nome;
        tab.Label.FontStyle = tab.Preview ? FontStyles.Italic : FontStyles.Normal;
    }

    ExTab ExNewTab(Tipo t, bool preview)
    {
        var view = new ExClassView();
        view.Load(exData!, t);
        view.LogFunction = () => ExHook.LogFunctionFor(PathsQuiet()?.Includes ?? "");
        var tab = new ExTab { View = view, Preview = preview };
        tab.Label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
        var close = new Button
        {
            Content = "✕", FontSize = 10, Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(8, 0, 0, 0), Focusable = false,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, ToolTip = L.S("Fechar a aba", "Close tab"),
        };
        close.Click += (_, _) => ExCloseTab(tab);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Children = { tab.Label, close } };
        head.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) ExCloseTab(tab); };   // clique do meio fecha, como no navegador
        tab.Item = new TabItem { Header = head, Content = view };
        view.OpenClassRequested += tt => ExOpenPermanent(tt);
        view.OpenTypeRequested += tt => { ExOpenPermanent(tt); ExCurrent()?.View.MostrarCampos(); };
        view.Status += s => TxtExStatus.Text = s;
        view.ChangeDomainRequested += v => { if (v.Tipo != null) ExChangeDomain(v.Tipo); };
        exTabs.Add(tab);
        TabsEx.Items.Add(tab.Item);
        ExSetHeader(tab);
        TxtExEmpty.Visibility = Visibility.Collapsed;
        return tab;
    }

    /// <summary>Clique simples na lista: mostra a classe na aba de previa (cria uma se nao houver); se a classe ja tem aba, so a seleciona.</summary>
    void ExShowInPreview(Tipo t)
    {
        if (exData == null) return;
        var existente = exTabs.FirstOrDefault(x => ReferenceEquals(x.View.Tipo, t));
        if (existente != null) { TabsEx.SelectedItem = existente.Item; return; }
        var pv = exTabs.FirstOrDefault(x => x.Preview);
        if (pv == null) pv = ExNewTab(t, preview: true);
        else { pv.View.Load(exData, t); ExSetHeader(pv); }
        TabsEx.SelectedItem = pv.Item;
    }

    /// <summary>Abre (ou seleciona) uma aba fixa para a classe: usado no duplo clique e no duplo clique de Usos.</summary>
    void ExOpenPermanent(Tipo t)
    {
        if (exData == null) return;
        var tab = exTabs.FirstOrDefault(x => ReferenceEquals(x.View.Tipo, t));
        if (tab == null) tab = ExNewTab(t, preview: false);
        else if (tab.Preview) { tab.Preview = false; ExSetHeader(tab); }
        TabsEx.SelectedItem = tab.Item;
        ExSyncList(t);
    }

    void ExCloseTab(ExTab tab)
    {
        exTabs.Remove(tab);
        TabsEx.Items.Remove(tab.Item);
        if (exTabs.Count == 0) TxtExEmpty.Visibility = Visibility.Visible;
    }

    /// <summary>Marca a classe na lista (se ela estiver visivel) sem abrir/trocar nenhuma aba.</summary>
    void ExSyncList(Tipo t)
    {
        var rows = DgExClasses.ItemsSource as List<ExRow>;
        int i = rows?.FindIndex(r => ReferenceEquals(r.T, t)) ?? -1;
        if (i < 0) return;
        exSyncing = true;
        try { DgExClasses.SelectedIndex = i; DgExClasses.ScrollIntoView(DgExClasses.SelectedItem); } finally { exSyncing = false; }
    }

    void DgExClasses_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (exSyncing) return;
        if ((DgExClasses.SelectedItem as ExRow)?.T is { } t) ExShowInPreview(t);
    }

    void DgExClasses_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        for (var o = e.OriginalSource as DependencyObject; o != null; o = VisualTreeHelper.GetParent(o))
            if (o is DataGridRow) { if ((DgExClasses.SelectedItem as ExRow)?.T is { } t) ExOpenPermanent(t); return; }
    }

    void TabsEx_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, TabsEx)) return;           // ignora a selecao das grades de dentro das abas
        if (TabsEx.SelectedItem is TabItem ti) Dispatcher.BeginInvoke(() => ti.BringIntoView());   // a barra rola ate a aba escolhida
        if (ExCurrent()?.View.Tipo is { } t) ExSyncList(t);
    }

    void BtnExFolder_Click(object s, RoutedEventArgs e) { if (exWs != null) { exWs.Garantir(); OpenPath(exWs.Dir); } }

    /// <summary>A area de transferencia pode estar presa por outro programa: nunca derruba a tela por isso.</summary>
    static bool TryCopy(string text)
    {
        try { Clipboard.SetText(text); return true; } catch { return false; }
    }

    // ------------------------------------------------------------------ dominio manual
    Window ExDialog(string title, double w, double h)
    {
        var dlg = new Window { Title = title, Width = w, Height = h, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        ModernWpf.Controls.Primitives.WindowHelper.SetUseModernWindowStyle(dlg, true);
        return dlg;
    }

    void ExChangeDomain(Tipo t)
    {
        if (exTx == null || exWs == null) return;
        var dlg = ExDialog(L.S("Mudar domínio — ", "Change domain — ") + t.Nome, 520, 190);
        var cb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var doms = exTx.Dominios.Where(d => d.Chave is not ("EXT")).ToList();
        foreach (var d in doms) cb.Items.Add($"{L.Code(d.Chave)} — {L.Domain(d.Chave, d.Nome)}");
        cb.SelectedIndex = Math.Max(0, doms.FindIndex(d => d.Chave == t.Dominio));
        var ok = new Button { Content = L.S("Aplicar", "Apply"), Style = (Style)FindResource("AccentButtonStyle"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.S("Cancelar", "Cancel"), IsCancel = true };
        ok.Click += (_, _) => dlg.DialogResult = true;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = L.S("A mudança vale só para este jogo e é reaplicada ao reindexar.", "The change applies only to this game and is kept when reindexing."), Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(cb);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel } });
        dlg.Content = panel;
        if (dlg.ShowDialog() != true || cb.SelectedIndex < 0) return;

        var dom = doms[cb.SelectedIndex].Chave;
        t.Dominio = dom; t.Sub = exTx.Canonizar(dom, t.Nome, t.BaseSimples); t.Conf = "alta"; t.Why = "manual (app)";
        exWs.SalvarOverride(t.Nome, dom);
        ExBuildRows(); exInit = false; ExFillFilters(); exInit = true;
        ExApply(autoSelect: false);                                       // mantem as abas abertas como estao
        foreach (var tab in exTabs) tab.View.RefreshInfo();
        ExSyncList(t);
        TxtExStatus.Text = L.S($"{t.Nome} agora está em {dom}.", $"{t.Nome} is now in {dom}.");
    }

    // ------------------------------------------------------------------ "IA uma vez por jogo"
    void BtnExProfile_Click(object s, RoutedEventArgs e)
    {
        if (exData == null || exTx == null || exWs == null) return;
        var text = ExProfile.Montar(exData, exTx, exGameName);
        exWs.Garantir(); File.WriteAllText(exWs.Perfil, text);
        bool copiado = TryCopy(text);
        MessageBox.Show(
            L.S($"Perfil {(copiado ? "copiado para a área de transferência" : "gerado (não consegui copiar: abra o arquivo)")} (~{text.Length / 4:N0} tokens) e salvo em:\n{exWs.Perfil}\n\n",
                $"Profile {(copiado ? "copied to the clipboard" : "created (could not copy: open the file)")} (~{text.Length / 4:N0} tokens) and saved to:\n{exWs.Perfil}\n\n") +
            L.S("1) Cole num chat com uma IA e envie.\n2) Ela devolve um bloco JSON com regras.\n3) Copie a resposta e use \"Importar regras da IA…\".\n\n", "1) Paste it into an AI chat and send.\n2) It returns a JSON block with rules.\n3) Copy the reply and use \"Import AI rules…\".\n\n") +
            L.S("O perfil só tem nomes de classes e métodos do dump (nada seu).", "The profile only has class and method names from the dump (nothing about you)."),
            L.S("Perfil para IA", "AI profile"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    async void BtnExImport_Click(object s, RoutedEventArgs e)
    {
        if (exData == null || exTx == null || exWs == null) return;
        var dlg = ExDialog(L.S("Importar regras da IA", "Import AI rules"), 760, 520);
        var tb = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Cascadia Mono, Consolas"), MinHeight = 300 };
        var ok = new Button { Content = L.S("Importar e reclassificar", "Import and reclassify"), Style = (Style)FindResource("AccentButtonStyle"), Margin = new Thickness(0, 0, 8, 0) };
        var paste = new Button { Content = L.S("Colar da área de transferência", "Paste from clipboard"), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.S("Cancelar", "Cancel"), IsCancel = true };
        ok.Click += (_, _) => dlg.DialogResult = true;
        paste.Click += (_, _) => { try { if (Clipboard.ContainsText()) tb.Text = Clipboard.GetText(); } catch { } };
        var dock = new DockPanel { Margin = new Thickness(20) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { paste, ok, cancel } };
        DockPanel.SetDock(bar, Dock.Bottom);
        var head = new TextBlock { Text = L.S("Cole a resposta da IA (o bloco JSON). As regras são validadas e ACRESCENTADAS ao regras.json deste jogo (com backup).", "Paste the AI reply (the JSON block). The rules are validated and ADDED to this game\'s regras.json (with a backup)."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(bar); dock.Children.Add(head); dock.Children.Add(tb);
        dlg.Content = dock;
        if (dlg.ShowDialog() != true) return;

        ExProfile.ImportResult r;
        try { r = ExProfile.Importar(tb.Text, exWs, exTx, exSlug); }
        catch (Exception ex) { MessageBox.Show(ex.Message, L.S("Não importei", "Not imported"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        int antes = exAll.Count(x => x.Dominio != "OUTRO");
        exBusy = true; SetExEnabled(false); TxtExStatus.Text = L.S("Reclassificando com as novas regras…", "Reclassifying with the new rules…");
        var d = exData; var ws = exWs; var slug = exSlug;
        try { await Task.Run(() => ws.Reclassificar(d, slug)); exTx = ws.CarregarRegras(slug); }
        finally { exBusy = false; }
        ExAttach(d, exTx!);
        int depois = exAll.Count(x => x.Dominio != "OUTRO");
        MessageBox.Show(
            L.S($"Importado: {r.Regras} regra(s), {r.Tags} tag(s), {r.Overrides} override(s).\nClassificadas: {antes:N0} → {depois:N0} de {exAll.Count:N0}.",
                $"Imported: {r.Regras} rule(s), {r.Tags} tag(s), {r.Overrides} override(s).\nClassified: {antes:N0} → {depois:N0} of {exAll.Count:N0}.") +
            (r.Avisos.Count > 0 ? L.S($"\n\n{r.Avisos.Count} aviso(s) (itens ignorados):\n- ", $"\n\n{r.Avisos.Count} warning(s) (items skipped):\n- ") + string.Join("\n- ", r.Avisos.Take(6)) : ""),
            L.S("Regras importadas", "Rules imported"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    async void BtnExReindex_Click(object s, RoutedEventArgs e)
    {
        if (exWs == null || exBusy) return;
        await ExIndexAsync();
    }
}

public partial class MainWindow
{
    /// <summary>Teste visual sem mouse: abre varias classes em abas, gera hook e usos, volta na 1a aba e salva PNGs da janela.</summary>
    async Task ExShotAsync(string prefix)
    {
        for (int i = 0; i < 1800 && (exData == null || exBusy); i++) await Task.Delay(100);
        if (exData == null) { AppendLog("[shot] explorador nao carregou"); Application.Current.Shutdown(2); return; }
        { var itens = Nav.MenuItems.OfType<ModernWpf.Controls.NavigationViewItem>().ToList(); Nav.SelectedItem = itens[0]; await Task.Delay(300); Nav.SelectedItem = itens.First(i => (string?)i.Tag == "explore"); await Task.Delay(300); }   // exercita a troca de aba (o log some no Explorar)
        Tipo Achar(string nome) => exData.Tipos.First(t => t.Jogo && t.Nome == nome);

        var combo = Achar("ComboModeManager");
        ExOpenPermanent(combo); await Task.Delay(600);
        var v1 = ExCurrent()!.View;
        v1.SelectMethod(x => x.Kind == "method" && x.Sig.Contains('(') && !x.Sig.Contains("()") && !x.Nome.StartsWith('.'));
        v1.MakeHook(); await Task.Delay(600);
        ExSnap(prefix + "_1.png");

        ExOpenPermanent(Achar("TeamStatus")); await Task.Delay(600);
        ExCurrent()!.View.ShowUsos(); await Task.Delay(1500);
        ExSnap(prefix + "_2.png");

        ExOpenPermanent(Achar("RisingRushBallFlag")); await Task.Delay(600);
        ExCurrent()!.View.ShowUsos(); await Task.Delay(1500);
        ExSnap(prefix + "_3.png");

        // volta na 1a aba: o hook gerado continua la (estado por aba)
        TabsEx.SelectedItem = exTabs.First(x => ReferenceEquals(x.View.Tipo, combo)).Item; await Task.Delay(600);
        ExSnap(prefix + "_4.png");
        Width = 1750; var vm = ExCurrent()!.View; vm.Tabs.SelectedItem = vm.TabMembers; vm.ChkMethods.IsChecked = false; vm.TbMember.Text = "on"; await Task.Delay(700);
        vm.SelectMethod(x => x.Kind == "method"); await Task.Delay(500);
        ExSnap(prefix + "_5.png");
        // tipos clicaveis e subcampos
        ExOpenPermanent(combo); await Task.Delay(600);
        var vt = ExCurrent()!.View; vt.Tabs.SelectedItem = vt.TabMembers; vt.ChkMethods.IsChecked = false; vt.TbMember.Text = "syncReceiveMsg"; await Task.Delay(700);
        var rel = new System.Text.StringBuilder();
        rel.AppendLine("clique no tipo      -> " + vt.SondarGrade("syncReceiveMsg", "ComboModeMessage"));
        rel.AppendLine("clique no 'private' -> " + vt.SondarGrade("syncReceiveMsg", "private"));
        rel.AppendLine("clique no nome      -> " + vt.SondarGrade("syncReceiveMsg", "syncReceiveMsg"));
        rel.AppendLine("expandiu: " + vt.Expandir("syncReceiveMsg") + " / declares: " + vt.Expandir("declares"));
        await Task.Delay(600); rel.AppendLine(vt.LinhasTexto());
        ExSnap(prefix + "_6.png");
        vt.BtnCode_Click(vt, new RoutedEventArgs()); await Task.Delay(1500);
        rel.AppendLine("codigo, clique em ComboModeMessage -> " + vt.SondarCodigo("ComboModeMessage"));
        ExSnap(prefix + "_7.png");
        File.WriteAllText(prefix + "_tipos.txt", rel.ToString());
        var msg = exData.Tipos.First(t => t.Nome == "ComboModeMessage"); rel.AppendLine($"ComboModeMessage: jogo={msg.Jogo} imagem={msg.Image}");
        File.WriteAllText(prefix + "_tipos.txt", rel.ToString());
        ExOpenPermanent(combo); await Task.Delay(400);
        var v3 = ExCurrent()!.View; v3.MostrarCampos(); v3.TbMember.Text = "syncReceiveMsg"; await Task.Delay(400);
        rel.AppendLine("abriu pelo clique: " + v3.Clicar("ComboModeMessage")); await Task.Delay(700);
        var vm2 = ExCurrent()!.View;
        rel.AppendLine("aba ComboModeMessage:"); rel.AppendLine(vm2.LinhasTexto());
        ExSnap(prefix + "_8.png");
        File.WriteAllText(prefix + "_tipos.txt", rel.ToString());
        AppendLog($"[shot] abas abertas: {exTabs.Count}: " + string.Join(", ", exTabs.Select(x => (x.Preview ? "*" : "") + x.View.Tipo?.Nome)));
        Application.Current.Shutdown(0);
    }

    /// <summary>Teste de enxurrada: 3 threads despejam log sem parar por 8 s; mede se a janela continua respondendo (--flood saida.txt).</summary>
    async Task FloodAsync(string result)
    {
        await Task.Delay(1500);
        var stop = new CancellationTokenSource(); long sent = 0;
        var producers = Enumerable.Range(0, 3).Select(k => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                for (int i = 0; i < 200; i++) AppendLog($"11-29 20:00:00.000 I/MUFFIN: thread {k} dano=123 vida=45.6 linha {Interlocked.Increment(ref sent)}");
                Thread.Sleep(1);
            }
        })).ToArray();
        var lat = new List<double>(); var sw = System.Diagnostics.Stopwatch.StartNew(); bool restored = false;
        while (sw.Elapsed.TotalSeconds < 8)
        {
            var t0 = sw.Elapsed;
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Input);   // quanto um clique esperaria
            lat.Add((sw.Elapsed - t0).TotalMilliseconds);
            if (!restored && sw.Elapsed.TotalSeconds > 3) { WindowState = WindowState.Minimized; await Task.Delay(700); WindowState = WindowState.Normal; restored = true; }
            await Task.Delay(150);
        }
        int linesOnScreen = TbLog.LineCount;
        ExSnap(result + ".png");
        stop.Cancel(); await Task.WhenAll(producers);
        lat.Sort();
        File.WriteAllText(result, $"linhas enviadas={sent:N0}\nlinhas na tela={linesOnScreen}\nminimizou e restaurou={restored && WindowState == WindowState.Normal}\n" +
            $"espera de um clique: mediana={lat[lat.Count / 2]:0} ms  maxima={lat[^1]:0} ms  ({lat.Count} medidas)\n");
        Application.Current.Shutdown(0);
    }

    /// <summary>Teste visual: espera a tela assentar, salva um PNG da janela e sai (--page x --snap arquivo.png).</summary>
    async Task SnapAsync(string path) { await Task.Delay(2500); ExSnap(path); Application.Current.Shutdown(0); }

    void ExSnap(string path) => ExSnapWindow(this, path);

    void ExSnapWindow(Window w, string path)
    {
        FlushLog();
        var wd = (int)w.ActualWidth; var h = (int)w.ActualHeight;
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(wd, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(w);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(path); enc.Save(fs);
        AppendLog("[shot] " + path);
    }
}
