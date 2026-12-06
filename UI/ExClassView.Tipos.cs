using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ModMenuTool.Core;
using ModMenuTool.Explorer;

namespace ModMenuTool.UI;

/// <summary>Navegacao por tipos (como no dnSpy): clicar no nome de um tipo abre a classe; a seta ▸ mostra os subcampos na propria grade.</summary>
public partial class ExClassView
{
    /// <summary>Uma linha da grade de membros: um membro da classe, ou (Depth &gt; 0) um subcampo do tipo da linha de cima.</summary>
    public sealed class LinhaMembro : INotifyPropertyChanged
    {
        public Membro M { get; init; } = null!;
        /// <summary>Classe em que o membro foi declarado (resolve nomes de tipo no namespace certo).</summary>
        public Tipo Dono { get; init; } = null!;
        public int Depth { get; init; }
        public string Nome => M.Nome;
        public string Kind => M.Kind;
        public string Sig => M.Sig;
        public string Papel { get; init; } = "";
        /// <summary>Coluna "RVA / Offset".</summary>
        public string Rva { get; init; } = "";
        // base para somar os offsets dos subcampos desta linha
        public int? Off { get; init; }
        public string Prefixo { get; init; } = "";
        /// <summary>Tipo que a linha abre em subcampos (nulo = nao abre).</summary>
        public Tipo? Abre { get; init; }

        bool aberto;
        public bool Aberto
        {
            get => aberto;
            set { aberto = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Seta))); }
        }
        public string Seta => Abre == null ? "" : aberto ? "▾" : "▸";
        public Thickness Recuo => new(4 + Depth * 14, 0, 0, 0);
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    readonly ObservableCollection<LinhaMembro> linhas = [];
    const int MaxSubcampos = 400;

    ExTipos? Nav => d == null ? null : ExTipos.De(d);

    LinhaMembro LinhaDeTopo(Membro m, Tipo dono)
    {
        int? off = m.Kind == "field" ? ExTipos.OffsetDe(m.Sig) : null;
        bool estatico = m.Kind == "field" && ExTipos.EhEstatico(m.Sig);
        if (off != null && !estatico && dono.Kind == "struct") off -= Nav!.CabecalhoStruct;
        var prefixo = estatico ? "static " : "";
        var alvo = Nav?.TipoDireto(m, dono)?.Tipo;
        return new LinhaMembro
        {
            M = m, Dono = dono, Papel = m.Papel, Off = off, Prefixo = prefixo,
            Rva = m.Kind == "method" ? m.Rva : off != null ? $"{prefixo}0x{off:X}" : "",
            Abre = alvo != null && !ReferenceEquals(alvo, dono) && alvo.Kind is "class" or "struct" or "enum" ? alvo : null,
        };
    }

    void Seta_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LinhaMembro l } && l.Abre != null) { Alternar(l); e.Handled = true; }
    }

    /// <summary>Abre ou fecha os subcampos de uma linha.</summary>
    public void Alternar(LinhaMembro pai)
    {
        int i = linhas.IndexOf(pai);
        if (i < 0 || pai.Abre == null || Nav == null) return;
        if (pai.Aberto)
        {
            while (i + 1 < linhas.Count && linhas[i + 1].Depth > pai.Depth) linhas.RemoveAt(i + 1);
            pai.Aberto = false;
            return;
        }
        var tipo = pai.Abre;
        var campos = Nav.Campos(tipo);
        if (campos.Count == 0)
        {
            Status?.Invoke(L.S($"{tipo.Nome} não tem campos de instância no dump.", $"{tipo.Nome} has no instance fields in the dump."));
            return;
        }
        // struct: o conteudo fica DENTRO de quem o guarda (offsets se somam). classe: o campo e um ponteiro (comeca de novo no objeto apontado).
        bool embutido = tipo.Kind == "struct";
        int pos = i + 1;
        foreach (var c in campos.Take(MaxSubcampos))
        {
            int? off = c.Offset == null || (embutido && pai.Off == null) ? null : (embutido ? pai.Off!.Value : 0) + c.Offset.Value;
            var prefixo = embutido ? pai.Prefixo : "→ +";
            var alvo = tipo.Kind == "enum" ? null : Nav.TipoDireto(c.Membro, c.Declarado)?.Tipo;
            var herdado = ReferenceEquals(c.Declarado, tipo) ? "" : L.S($"herdado de {c.Declarado.Nome}", $"inherited from {c.Declarado.Nome}");
            linhas.Insert(pos++, new LinhaMembro
            {
                M = c.Membro, Dono = c.Declarado, Depth = pai.Depth + 1, Off = off, Prefixo = prefixo,
                Papel = tipo.Kind == "enum" ? L.S("valor", "value") : herdado.Length > 0 ? herdado : L.S("subcampo", "subfield"),
                Rva = tipo.Kind == "enum" ? "= " + c.Valor : off != null ? $"{prefixo}0x{off:X}" : L.S("desconhecido", "unknown"),
                Abre = alvo != null && alvo.Kind is "class" or "struct" or "enum" ? alvo : null,
            });
        }
        pai.Aberto = true;
        var semOffsets = tipo.Kind != "enum" && campos.All(c => c.Offset == null);
        var onde = semOffsets ? L.S("tipo genérico: o dump não informa os offsets destes campos.", "generic type: the dump does not give the offsets of these fields.")
            : tipo.Kind == "enum" ? L.S("a coluna mostra o valor de cada constante.", "the column shows each constant value.")
            : embutido ? L.S("struct: fica dentro do objeto, então o offset já está somado (use direto sobre o ponteiro do objeto).", "struct: it lives inside the object, so the offset is already added up (use it directly on the object pointer).")
            : L.S("classe: o campo guarda um ponteiro. Leia o ponteiro primeiro e some o offset “→ +” a ele.", "class: the field holds a pointer. Read the pointer first, then add the “→ +” offset to it.");
        var corte = campos.Count > MaxSubcampos ? L.S($" (mostrando {MaxSubcampos} de {campos.Count})", $" (showing {MaxSubcampos} of {campos.Count})") : "";
        Status?.Invoke($"{tipo.Nome}{corte}: {onde}");
    }

    /// <summary>Ordenar a grade sem misturar os subcampos: fecha o que esta aberto e ordena so os membros da classe.</summary>
    void DgMembers_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var dir = e.Column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        foreach (var c in DgMembers.Columns) c.SortDirection = null;
        e.Column.SortDirection = dir;
        var topo = linhas.Where(l => l.Depth == 0).ToList();
        string Chave(LinhaMembro l) => e.Column.SortMemberPath switch { "Papel" => l.Papel, "Rva" => l.Rva.PadLeft(24), "Sig" => l.Sig, _ => l.Nome };
        var ordenado = dir == ListSortDirection.Ascending ? topo.OrderBy(Chave, StringComparer.OrdinalIgnoreCase) : topo.OrderByDescending(Chave, StringComparer.OrdinalIgnoreCase);
        var lista = ordenado.ToList();
        linhas.Clear();
        foreach (var l in lista) { l.Aberto = false; linhas.Add(l); }
    }

    // ------------------------------------------------------------------ clique no nome do tipo
    /// <summary>Clique no nome de um tipo: abre numa aba propria ja mostrando os campos.</summary>
    public event Action<Tipo>? OpenTypeRequested;

    /// <summary>Mostra todos os membros (campos primeiro, como no dump).</summary>
    public void MostrarCampos()
    {
        ChkMethods.IsChecked = false; TbMember.Text = ""; Tabs.SelectedItem = TabMembers;
        FillMembers();
    }

    void Abrir(ExTipos.Ref r)
    {
        OpenTypeRequested?.Invoke(r.Tipo);
        if (r.Candidatos > 1)
            Status?.Invoke(L.S($"Há {r.Candidatos} tipos chamados {r.Tipo.Nome} no dump; abri o do namespace “{r.Tipo.Ns}”. Confira na lista se é o certo.",
                $"There are {r.Candidatos} types named {r.Tipo.Nome} in the dump; opened the one in namespace “{r.Tipo.Ns}”. Check the list if it is the right one."));
    }

    ExTipos.Ref? RefSobPonto(TextBlock tb, LinhaMembro l, Point ponto)
    {
        var p = tb.GetPositionFromPoint(ponto, false);
        if (p == null) return null;
        int antes = 0;
        foreach (var run in tb.Inlines.OfType<Run>())
        {
            if (p.CompareTo(run.ContentStart) >= 0 && p.CompareTo(run.ContentEnd) <= 0)
            {
                int indice = antes + run.ContentStart.GetOffsetToPosition(p);
                var r = Nav?.ReferenciaEm(l.Sig, indice, l.Dono);
                return r != null && !ReferenceEquals(r.Tipo, t) ? r : null;
            }
            antes += run.Text.Length;
        }
        return null;
    }

    void Sig_MouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not TextBlock { DataContext: LinhaMembro l } tb) return;
        var r = RefSobPonto(tb, l, e.GetPosition(tb));
        tb.Cursor = r == null ? null : Cursors.Hand;
        var dica = r == null ? null : L.S($"Clique para abrir {r.Tipo.Kind} {r.Tipo.Nome}", $"Click to open {r.Tipo.Kind} {r.Tipo.Nome}");
        if (!Equals(tb.ToolTip, dica)) tb.ToolTip = dica;
    }

    void Sig_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBlock { DataContext: LinhaMembro l } tb && RefSobPonto(tb, l, e.GetPosition(tb)) is { } r) { e.Handled = true; Abrir(r); }
    }

    /// <summary>Menu do botao direito: abrir qualquer tipo citado na assinatura da linha.</summary>
    void DgMembers_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var linha = ((e.OriginalSource as FrameworkElement)?.DataContext
                     ?? ((e.OriginalSource as FrameworkContentElement)?.Parent as FrameworkElement)?.DataContext) as LinhaMembro
                    ?? DgMembers.SelectedItem as LinhaMembro;
        var menu = DgMembers.ContextMenu!;
        menu.Items.Clear();
        if (linha != null)
            foreach (var r in (Nav?.Referencias(linha.Sig, linha.Dono) ?? []).DistinctBy(r => r.Tipo.Id))
            {
                var item = new MenuItem { Header = new TextBlock { Text = L.S($"Abrir {r.Tipo.Nome}", $"Open {r.Tipo.Nome}") } };   // TextBlock: "_" no nome nao vira atalho
                item.Click += (_, _) => Abrir(r);
                menu.Items.Add(item);
            }
        if (menu.Items.Count == 0) e.Handled = true;
    }

    // na aba Codigo: clique (sem arrastar, para nao atrapalhar a selecao de texto) no nome de um tipo
    ExTipos.Ref? RefNoCodigo(Point ponto)
    {
        var p = RbCode.GetPositionFromPoint(ponto, false);
        if (p?.Parent is not Run alvo || alvo.Parent is not Paragraph par || t == null) return null;
        // reconstroi a linha clicada: os Runs entre as duas quebras de linha em volta
        Inline inicio = alvo;
        while (inicio.PreviousInline is { } ant and not LineBreak) inicio = ant;
        var texto = new System.Text.StringBuilder();
        int indice = -1;
        for (Inline? i = inicio; i is Run run; i = i.NextInline)
        {
            if (ReferenceEquals(run, alvo)) indice = texto.Length + Math.Max(0, run.ContentStart.GetOffsetToPosition(p));
            texto.Append(run.Text);
        }
        if (indice < 0) return null;
        var r = Nav?.ReferenciaEm(texto.ToString(), indice, t);
        return r != null && !ReferenceEquals(r.Tipo, t) ? r : null;
    }

    void RbCode_MouseMove(object sender, MouseEventArgs e)
    {
        var cursor = RefNoCodigo(e.GetPosition(RbCode)) != null ? Cursors.Hand : Cursors.IBeam;
        RbCode.Cursor = cursor; RbCode.Document.Cursor = cursor;
    }

    void RbCode_Click(object sender, MouseButtonEventArgs e)
    {
        if (RbCode.Selection.IsEmpty && RefNoCodigo(e.GetPosition(RbCode)) is { } r) { e.Handled = true; Abrir(r); }
    }
}
