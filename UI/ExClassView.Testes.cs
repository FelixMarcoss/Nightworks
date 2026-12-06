using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ModMenuTool.UI;

/// <summary>Apoio aos testes visuais (--shot): usa as mesmas funcoes do clique, com o ponto calculado a partir da tela desenhada.</summary>
public partial class ExClassView
{
    static IEnumerable<T> Filhos<T>(DependencyObject o) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var f = VisualTreeHelper.GetChild(o, i);
            if (f is T t) yield return t;
            foreach (var n in Filhos<T>(f)) yield return n;
        }
    }

    /// <summary>Faz o mesmo que o clique no nome do tipo na coluna Assinatura.</summary>
    public bool Clicar(string nomeTipo)
    {
        var r = linhas.SelectMany(l => Nav!.Referencias(l.Sig, l.Dono)).FirstOrDefault(x => x.Tipo.Nome == nomeTipo);
        if (r == null) return false;
        Abrir(r); return true;
    }

    public bool Expandir(string nome)
    {
        var l = linhas.FirstOrDefault(x => x.Nome == nome && x.Abre != null && !x.Aberto);
        if (l == null) return false;
        Alternar(l); return true;
    }

    public string LinhasTexto() => string.Join(Environment.NewLine, linhas.Select(l => $"{new string(' ', l.Depth * 3)}{l.Seta}{l.Nome} | {l.Papel} | {l.Rva}"));

    /// <summary>Nome do tipo que o clique abriria no meio da 1a ocorrencia de <paramref name="alvo"/> na coluna Assinatura da linha.</summary>
    public string SondarGrade(string nomeLinha, string alvo)
    {
        var tb = Filhos<TextBlock>(DgMembers).FirstOrDefault(x => x.DataContext is LinhaMembro m && m.Nome == nomeLinha && CodeCell.GetRole(x) == "sig");
        if (tb?.DataContext is not LinhaMembro l) return "(linha nao desenhada)";
        int idx = l.Sig.IndexOf(alvo, StringComparison.Ordinal) + alvo.Length / 2, antes = 0;
        foreach (var run in tb.Inlines.OfType<Run>())
        {
            if (idx < antes + run.Text.Length)
            {
                var a = run.ContentStart.GetPositionAtOffset(idx - antes)!.GetCharacterRect(LogicalDirection.Forward);
                var b = run.ContentStart.GetPositionAtOffset(idx - antes + 1)!.GetCharacterRect(LogicalDirection.Backward);
                return RefSobPonto(tb, l, new Point((a.X + b.X) / 2, a.Y + a.Height / 2))?.Tipo.Nome ?? "-";
            }
            antes += run.Text.Length;
        }
        return "(fora)";
    }

    /// <summary>Idem na aba Codigo.</summary>
    public string SondarCodigo(string alvo)
    {
        foreach (var run in RbCode.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines).OfType<Run>())
        {
            int i = run.Text.IndexOf(alvo, StringComparison.Ordinal);
            if (i < 0) continue;
            int k = i + alvo.Length / 2;
            run.BringIntoView(); RbCode.UpdateLayout();
            var a = run.ContentStart.GetPositionAtOffset(k)!.GetCharacterRect(LogicalDirection.Forward);
            var b = run.ContentStart.GetPositionAtOffset(k + 1)!.GetCharacterRect(LogicalDirection.Backward);
            return RefNoCodigo(new Point((a.X + b.X) / 2, a.Y + a.Height / 2))?.Tipo.Nome ?? "-";
        }
        return "(texto nao achado)";
    }
}
