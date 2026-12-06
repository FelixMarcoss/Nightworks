using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ModMenuTool.Core;

namespace ModMenuTool.UI;

/// <summary>Barra do log: pausar, limpar, filtrar (texto e nivel), rolar sozinho, copiar e salvar.</summary>
public partial class MainWindow
{
    bool logUiReady;

    void InitLogPanel()
    {
        CbLogLevel.Items.Add(L.S("Todos os níveis", "All levels"));
        CbLogLevel.Items.Add(L.S("Avisos e erros", "Warnings and errors"));
        CbLogLevel.Items.Add(L.S("Só erros", "Errors only"));
        CbLogLevel.SelectedIndex = 0;
        logUiReady = true;
        // Ctrl+F vai para o filtro; Esc limpa
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && LogPanel.Visibility == Visibility.Visible)
            { TbLogFilter.Focus(); TbLogFilter.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Escape && TbLogFilter.IsKeyboardFocused && TbLogFilter.Text.Length > 0)
            { TbLogFilter.Clear(); e.Handled = true; }
        };
    }

    void TgLogPause_Click(object s, RoutedEventArgs e)
    {
        if (TgLogPause.IsChecked == true) logBuffer.Pause();
        else TbLog.Text = logBuffer.Resume();            // o que chegou durante a pausa entra agora
        UpdateLogBar(true);
    }

    void BtnLogClear_Click(object s, RoutedEventArgs e)
    {
        logBuffer.Clear(); TbLog.Clear(); UpdateLogBar(true);
    }

    void LogFilter_Changed(object s, EventArgs e)
    {
        if (!logUiReady) return;
        logBuffer.SetFilter(TbLogFilter.Text, Math.Max(0, CbLogLevel.SelectedIndex));
        TbLog.Text = logBuffer.Rebuild();
        UpdateLogBar(true);
    }

    void BtnLogCopy_Click(object s, RoutedEventArgs e)
    {
        var text = TbLog.SelectionLength > 0 ? TbLog.SelectedText : logBuffer.AllText(logBuffer.HasFilter);
        try { Clipboard.SetText(text); TxtStatus.Text = L.S("Log copiado.", "Log copied."); }
        catch { TxtStatus.Text = L.S("A área de transferência estava ocupada; tente de novo.", "The clipboard was busy; try again."); }
    }

    void BtnLogSave_Click(object s, RoutedEventArgs e)
    {
        var d = new SaveFileDialog
        {
            Title = L.S("Salvar o log", "Save the log"), Filter = "Texto|*.txt|Todos|*.*", DefaultExt = ".txt",
            FileName = $"nightworks_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
        };
        if (d.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(d.FileName, logBuffer.AllText(logBuffer.HasFilter));
            TxtStatus.Text = L.S($"Log salvo em {d.FileName}", $"Log saved to {d.FileName}");
        }
        catch (Exception ex) { TxtStatus.Text = L.S("Não consegui salvar o log: ", "Could not save the log: ") + ex.Message; }
    }

    string lastLogBar = "";
    /// <summary>Atualiza o botao de pausa e o contador de linhas.</summary>
    void UpdateLogBar(bool force = false)
    {
        bool paused = logBuffer.Paused;
        var text = L.S($"{logBuffer.Count:N0} linhas", $"{logBuffer.Count:N0} lines") + (paused ? L.S("  ·  PAUSADO", "  ·  PAUSED") : "") +
                   (logBuffer.HasFilter ? L.S("  ·  filtrado", "  ·  filtered") : "");
        if (!force && text == lastLogBar) return;
        lastLogBar = text; TxtLogCount.Text = text;
        TgLogPause.Content = paused ? L.S("▶ Continuar", "▶ Resume") : L.S("⏸ Pausar", "⏸ Pause");
    }

    /// <summary>Apoio ao teste (--logui): exercita a barra do log como o usuario faria.</summary>
    async Task LogUiAsync(string result)
    {
        await Task.Delay(1200);
        var r = new System.Text.StringBuilder();
        string[] sample =
        [
            "12-01 21:47:50.579 I/MUFFIN  ( 6085): Active: 0", "12-01 21:47:50.595 I/MUFFIN  ( 6085): Opponent cards: 0x40002d30b690",
            "12-01 21:47:50.612 W/MUFFIN  ( 6085): hook lento", "12-01 21:47:50.628 E/BNM     ( 6085): classe nao achada", "12-01 21:47:50.645 I/Unity   ( 6085): outra coisa",
        ];
        foreach (var l in sample) AppendLog(l);
        await Task.Delay(600);
        int Lines() => TbLog.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        r.AppendLine($"tudo: {Lines()} linhas (esperado 5)");
        TbLogFilter.Text = "muffin"; await Task.Delay(300);
        r.AppendLine($"filtro 'muffin': {Lines()} linhas (esperado 3)");
        CbLogLevel.SelectedIndex = 1; await Task.Delay(300);
        r.AppendLine($"avisos e erros + 'muffin': {Lines()} linhas (esperado 1)");
        CbLogLevel.SelectedIndex = 0; TbLogFilter.Text = ""; await Task.Delay(300);
        TgLogPause.IsChecked = true; TgLogPause_Click(this, new RoutedEventArgs());
        AppendLog("12-01 21:47:51.000 I/MUFFIN  ( 6085): chegou durante a pausa"); await Task.Delay(600);
        r.AppendLine($"pausado: {Lines()} linhas na tela (esperado 5), botao '{TgLogPause.Content}', contador '{TxtLogCount.Text}'");
        TgLogPause.IsChecked = false; TgLogPause_Click(this, new RoutedEventArgs()); await Task.Delay(300);
        r.AppendLine($"continuou: {Lines()} linhas (esperado 6), botao '{TgLogPause.Content}'");
        TbLogFilter.Text = "durante"; await Task.Delay(300);
        ExSnap(result + ".png");
        TbLogFilter.Text = "";
        BtnLogClear_Click(this, new RoutedEventArgs()); await Task.Delay(300);
        r.AppendLine($"limpar: {Lines() - (TbLog.Text.Length == 0 ? 1 : 0)} linhas, contador '{TxtLogCount.Text}'");
        File.WriteAllText(result, r.ToString());
        Application.Current.Shutdown(0);
    }
}
