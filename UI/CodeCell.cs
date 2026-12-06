using System.Windows;
using System.Windows.Controls;
using ModernWpf;

namespace ModMenuTool.UI;

/// <summary>Propriedades anexadas para TextBlocks de grade: CodeCell.Text + CodeCell.Role pintam o texto como num editor de codigo.</summary>
public static class CodeCell
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(CodeCell), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty RoleProperty =
        DependencyProperty.RegisterAttached("Role", typeof(string), typeof(CodeCell), new PropertyMetadata("", Changed));

    public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);
    public static void SetText(DependencyObject o, string v) => o.SetValue(TextProperty, v);
    public static string GetRole(DependencyObject o) => (string)o.GetValue(RoleProperty);
    public static void SetRole(DependencyObject o, string v) => o.SetValue(RoleProperty, v);

    static void Changed(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is TextBlock tb)
            DumpHighlighter.Cell(tb.Inlines, GetText(tb) ?? "", GetRole(tb) ?? "", ThemeManager.Current.ActualApplicationTheme == ApplicationTheme.Dark);
    }
}
