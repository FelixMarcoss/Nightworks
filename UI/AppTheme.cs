using System.Windows;
using System.Windows.Media;

namespace ModMenuTool.UI;

/// <summary>Paleta do app (indigo/violeta, fundos azulados). A paleta do ModernWpf so troca o destaque; o resto e aplicado aqui, por tema.</summary>
public static class AppTheme
{
    static SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    public static void Apply(bool dark)
    {
        var page = dark ? "#0E1016" : "#F3F4FA";       // fundo da janela
        var surface = dark ? "#161924" : "#FFFFFF";    // cartoes, grades, caixas de texto
        var pane = dark ? "#11131A" : "#E9EBF7";       // menu lateral
        var r = Application.Current.Resources;
        r["SystemControlPageBackgroundAltHighBrush"] = B(page);
        r["SystemControlBackgroundAltHighBrush"] = B(surface);
        r["NavigationViewDefaultPaneBackground"] = B(pane);
        r["NavigationViewExpandedPaneBackground"] = B(pane);
        r["NavigationViewTopPaneBackground"] = B(pane);
        // linha selecionada das grades e listas: tom suave, para o texto colorido continuar legivel
        var sel = dark ? "#2A2650" : "#E4DFFF";
        var selHover = dark ? "#332E61" : "#D9D2FF";
        foreach (var k in new[] { "DataGridRowSelectedBackground", "DataGridRowSelectedUnfocusedBackground", "DataGridRowSelectedHoveredBackground", "DataGridRowSelectedHoveredUnfocusedBackground" })
        {
            r[k] = B(k.Contains("Hovered") ? selHover : sel);
            r[k + "Opacity"] = 1.0;   // o tema aplica opacidade por cima do destaque forte; aqui a cor ja vem pronta
        }
    }
}
