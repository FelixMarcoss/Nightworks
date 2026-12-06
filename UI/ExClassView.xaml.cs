using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ModernWpf;
using ModMenuTool.Explorer;

using ModMenuTool.Core;
namespace ModMenuTool.UI;

/// <summary>Uma classe do dump (membros, código, usos e hook). Cada aba de classe do Explorar tem a sua instância, com estado próprio.</summary>
public partial class ExClassView : UserControl
{
    Dados? d;
    Tipo? t;
    Tipo? usosFor;
    int usosVer;
    readonly bool ready;

    /// <summary>Pede para abrir outra classe (duplo clique em Usos) numa aba própria.</summary>
    public event Action<Tipo>? OpenClassRequested;
    public event Action<string>? Status;
    public event Action<ExClassView>? ChangeDomainRequested;

    public Tipo? Tipo => t;
    /// <summary>Qual funcao de log o hook gerado deve usar no projeto atual ("print" ou "Info_Log").</summary>
    public Func<string>? LogFunction;

    sealed class UsoRow
    {
        public string Como { get; init; } = "";
        public string Classe { get; init; } = "";
        public string Membro { get; init; } = "";
        public string MKind { get; init; } = "";
        public string Dominio { get; init; } = "";
        public string Sig { get; init; } = "";
        public Tipo T { get; init; } = null!;
    }

    public ExClassView()
    {
        InitializeComponent();
        Localizer.Apply(this);
        DgMembers.ItemsSource = linhas;
        ready = true;
    }

    static bool Dark => ThemeManager.Current.ActualApplicationTheme == ApplicationTheme.Dark;

    static bool TryCopy(string text)
    {
        try { Clipboard.SetText(text); return true; } catch { return false; }
    }

    // ------------------------------------------------------------------ carga
    public void Load(Dados data, Tipo tipo)
    {
        d = data; t = tipo;
        // sem metodos (struct, enum, classe de dados): o filtro "so metodos" deixaria a grade vazia
        ChkMethods.IsChecked = tipo.NMethods > 0;
        RbCode.Document = new FlowDocument();
        RbHook.Document = new FlowDocument();
        DgUsos.ItemsSource = null; usosFor = null; usosVer++;
        TxtUsos.Text = L.S("Clique em “Quem usa” para procurar.", "Click “Used by” to search.");
        RefreshInfo();
        FillMembers();
        if (ReferenceEquals(Tabs.SelectedItem, TabUsos)) _ = LoadUsosAsync();
    }

    /// <summary>Relê o cabeçalho (depois de mudar o domínio ou reclassificar).</summary>
    public void RefreshInfo()
    {
        if (t == null) { TxtTitle.Text = L.S("Selecione uma classe", "Select a class"); TxtInfo.Text = ""; return; }
        TxtTitle.Text = t.Nome;
        var ns = t.Ns.Length == 0 ? L.S("(vazio)", "(none)") : t.Ns;
        var baseT = t.Base.Length == 0 ? "-" : t.Base;
        var conf = L.Confidence(t.Conf.Length == 0 ? "sem sinal" : t.Conf);
        var tags = t.Tags.Length == 0 ? "-" : L.Tags(t.Tags);
        TxtInfo.Text =
            $"Namespace: {ns}   ·   Base: {baseT}\n" +
            (!t.Jogo && t.Dominio.Length == 0
                ? L.S($"Tipo: {t.Kind}   ·   DLL: {t.Image} (fora do assembly do jogo, por isso sem domínio)\n", $"Kind: {t.Kind}   ·   DLL: {t.Image} (outside the game assembly, so it has no domain)\n")
                : L.S($"Domínio: {t.Dominio} / {t.Sub}   ·   Confiança: {conf}   ·   Tags: {tags}\n", $"Domain: {L.Code(t.Dominio)} / {L.Sub(t.Sub)}   ·   Confidence: {conf}   ·   Tags: {tags}\n")) +
            L.S($"Campos: {t.NFields}   Propriedades: {t.NProps}   Métodos: {t.NMethods}   ·   linhas {t.Start:N0}–{t.End:N0} do dump.cs",
                $"Fields: {t.NFields}   Properties: {t.NProps}   Methods: {t.NMethods}   ·   lines {t.Start:N0}–{t.End:N0} of dump.cs") +
            (t.Why.Length > 0 ? L.S($"\nPor que está aqui: {t.Why}", $"\nWhy it is here: {L.Why(t.Why)}") : "");
    }

    /// <summary>Depois de trocar o tema: recria as linhas para repintar o texto colorido.</summary>
    public void Repaint()
    {
        DgMembers.Items.Refresh();
        DgUsos.Items.Refresh();
        if (t != null && RbHook.Document.Blocks.Count > 0)
        {
            var hook = new TextRange(RbHook.Document.ContentStart, RbHook.Document.ContentEnd).Text.TrimEnd();
            if (hook.Length > 0) RbHook.Document = DumpHighlighter.Cpp(hook, Dark);
        }
    }

    // ------------------------------------------------------------------ membros
    void Member_Changed(object sender, RoutedEventArgs e) { if (ready) FillMembers(); }

    void FillMembers()
    {
        linhas.Clear();
        foreach (var c in DgMembers.Columns) c.SortDirection = null;
        if (t == null || d == null) return;
        IEnumerable<Membro> m = d.MembrosPorTipo.TryGetValue(t.Id, out var l) ? l : [];
        if (ChkMethods.IsChecked == true) m = m.Where(x => x.Kind == "method");
        var f = TbMember.Text.Trim();
        if (f.Length > 0) m = m.Where(x => x.Nome.Contains(f, StringComparison.OrdinalIgnoreCase) || x.Sig.Contains(f, StringComparison.OrdinalIgnoreCase));
        foreach (var x in m) linhas.Add(LinhaDeTopo(x, t));
    }

    // ------------------------------------------------------------------ codigo
    internal async void BtnCode_Click(object s, RoutedEventArgs e)
    {
        if (t == null || d == null) return;
        var tipo = t; var path = d.DumpPath;
        Status?.Invoke(L.S("Lendo o código da classe…", "Reading the class code…"));
        try
        {
            var text = await Task.Run(() => ExParser.ExtrairCodigo(path, tipo));
            if (!ReferenceEquals(tipo, t)) return;
            RbCode.Document = DumpHighlighter.Class(text, Dark).Doc;
            Tabs.SelectedItem = TabCode;
            Status?.Invoke(L.S($"{tipo.Nome}: linhas {tipo.Start:N0}–{tipo.End:N0} do dump.cs", $"{tipo.Nome}: lines {tipo.Start:N0}–{tipo.End:N0} of dump.cs"));
        }
        catch (Exception ex) { Status?.Invoke(L.S("Não consegui ler o dump: ", "Could not read the dump: ") + ex.Message); }
    }

    // ------------------------------------------------------------------ hook
    void BtnHook_Click(object s, RoutedEventArgs e) => MakeHook();

    public void MakeHook()
    {
        if (t == null) return;
        if (DgMembers.SelectedItem is not LinhaMembro { M: var m, Depth: 0 }) { Status?.Invoke(L.S("Selecione um método na aba Membros.", "Select a method in the Members tab.")); Tabs.SelectedItem = TabMembers; return; }
        var text = ExHook.Log(t, m, out var motivo, LogFunction?.Invoke() ?? "print");
        if (text == null) { Status?.Invoke(motivo); return; }
        RbHook.Document = DumpHighlighter.Cpp(text, Dark);
        bool copied = TryCopy(text);
        Tabs.SelectedItem = TabHook;
        Status?.Invoke(L.S($"Hook de log de {t.Nome}.{m.Nome} {(copied ? "copiado" : "gerado (a área de transferência estava ocupada: copie da aba Hook)")}: cole no Mods.h e rode ⚡ Atualizar mods; o resultado aparece em Log ao vivo.",
            $"Log hook for {t.Nome}.{m.Nome} {(copied ? "copied" : "created (the clipboard was busy: copy it from the Hook tab)")}: paste it into Mods.h and run ⚡ Update mods; the output shows up in Live log."));
    }

    // ------------------------------------------------------------------ quem usa
    void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;           // ignora a selecao das grades de dentro das abas
        if (ReferenceEquals(Tabs.SelectedItem, TabUsos)) _ = LoadUsosAsync();
    }

    void BtnUsos_Click(object s, RoutedEventArgs e)
    {
        if (t == null) return;
        if (ReferenceEquals(Tabs.SelectedItem, TabUsos)) _ = LoadUsosAsync(); else Tabs.SelectedItem = TabUsos;
    }

    public void ShowUsos() => BtnUsos_Click(this, new RoutedEventArgs());

    async Task LoadUsosAsync()
    {
        var tipo = t; var data = d;
        if (tipo == null || data == null) { DgUsos.ItemsSource = null; TxtUsos.Text = L.S("Selecione uma classe.", "Select a class."); return; }
        if (ReferenceEquals(tipo, usosFor)) return;
        int ver = ++usosVer;
        TxtUsos.Text = L.S($"Procurando onde {tipo.Nome} aparece…", $"Searching where {tipo.Nome} appears…"); DgUsos.ItemsSource = null;
        List<ExUsos.Uso> usos;
        try { usos = await Task.Run(() => ExUsos.Buscar(data, tipo)); }
        catch (Exception ex) { TxtUsos.Text = "Falhou: " + ex.Message; return; }
        if (ver != usosVer || !ReferenceEquals(tipo, t)) return;          // a aba ja mostra outra classe
        usosFor = tipo;
        var rows = usos.OrderBy(u => u.Herda ? 0 : 1).ThenBy(u => u.Classe.Nome).ThenBy(u => u.Membro?.Line ?? 0)
            .Select(u => new UsoRow { Como = L.Use(u.Como), Classe = u.Classe.Nome, Membro = u.Membro?.Nome ?? "", MKind = u.Membro?.Kind ?? "", Dominio = u.Classe.Dominio, Sig = u.Membro?.Sig ?? "", T = u.Classe }).ToList();
        DgUsos.ItemsSource = rows;
        int classes = rows.Select(r => r.Classe).Distinct().Count();
        TxtUsos.Text = rows.Count == 0
            ? L.S($"{tipo.Nome} não aparece em nenhuma assinatura do dump (só dentro do próprio tipo). Quem o usa só dentro de corpos de método não é visível aqui.", $"{tipo.Nome} does not appear in any signature of the dump (only inside the type itself). Code that uses it only inside method bodies is not visible here.")
            : L.S($"{rows.Count} uso(s) de {tipo.Nome} em {classes} classe(s), pelas assinaturas do dump (quem guarda, recebe ou devolve o tipo; quem CHAMA um método só aparece no código nativo). Duplo clique abre a classe numa nova aba.", $"{rows.Count} usage(s) of {tipo.Nome} in {classes} class(es), based on the dump signatures (what stores, receives or returns the type; who CALLS a method only shows in native code). Double-click opens the class in a new tab.");
    }

    void DgUsos_DoubleClick(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DgUsos.SelectedItem is UsoRow r) OpenClassRequested?.Invoke(r.T);
    }

    void BtnDomain_Click(object s, RoutedEventArgs e) => ChangeDomainRequested?.Invoke(this);

    // ------------------------------------------------------------------ apoio aos testes visuais
    public bool SelectMethod(Func<Membro, bool> pick)
    {
        var m = linhas.FirstOrDefault(l => l.Depth == 0 && pick(l.M));
        if (m == null) return false;
        DgMembers.SelectedItem = m; DgMembers.ScrollIntoView(m);
        return true;
    }
}
