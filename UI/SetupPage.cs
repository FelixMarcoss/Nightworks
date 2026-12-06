using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ModMenuTool.Core;

namespace ModMenuTool.UI;

/// <summary>Setup inicial automatico: o app baixa e instala o que falta (JDK, Android SDK, ferramentas) na pasta dele, depois de o usuario confirmar.</summary>
public partial class MainWindow
{
    bool setupAsked;

    async void BtnEnvSetup_Click(object s, RoutedEventArgs e) => await SetupAsync();

    void BtnEnvCancel_Click(object s, RoutedEventArgs e) { cts?.Cancel(); TxtEnvStatus.Text = "Cancelando…"; }

    async Task SetupAsync(List<EnvSetup.Step>? plan = null)
    {
        if (busy) return;
        plan ??= await Task.Run(EnvSetup.Plan);
        if (plan.Count == 0) { TxtEnvStatus.Text = L.S("Nada a configurar: o ambiente já está completo.", "Nothing to set up: the environment is already complete."); return; }

        bool precisaLicenca = plan.Any(p => p.NeedsLicense);
        var dlg = ExDialog(L.S("Configuração inicial", "First-time setup"), 640, precisaLicenca ? 600 : 480);
        var lista = string.Join("\n", plan.Select(p => $"  •  {p.Title}  ({EnvSetup.FormatBytes(p.Bytes)}, {L.S("de", "from")} {p.Detail})"));
        var painel = new StackPanel { Margin = new Thickness(22) };
        painel.Children.Add(new TextBlock { Text = L.S("Falta preparar este computador (é feito uma vez só)", "This computer needs to be set up (only once)"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        painel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
            Text = L.S($"Vou baixar e instalar sozinho o que falta. Tudo fica dentro da pasta do app ({AppEnv.Root}); apagar essa pasta desinstala tudo.", $"I will download and install whatever is missing. Everything stays inside the app folder ({AppEnv.Root}); deleting that folder uninstalls it all."),
        });
        painel.Children.Add(new TextBlock { Text = lista, TextWrapping = TextWrapping.Wrap, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Margin = new Thickness(0, 0, 0, 10) });
        painel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
            Text = L.S($"Download total: cerca de {EnvSetup.FormatBytes(plan.Sum(p => p.Bytes))}. Espaço livre recomendado: 6 GB. Leva alguns minutos, conforme a internet. ", $"Total download: about {EnvSetup.FormatBytes(plan.Sum(p => p.Bytes))}. Recommended free space: 6 GB. Takes a few minutes, depending on your connection. ") +
                   L.S("As ferramentas e o JDK são conferidos por SHA-256 (se não bater, são descartados); os pacotes do Android SDK são baixados e conferidos pelo sdkmanager do Google.", "The tools and the JDK are checked with SHA-256 (discarded if they do not match); Android SDK packages are downloaded and verified by Google\'s sdkmanager."),
        });
        // o caminho mais longo do SDK/NDK instalado mede 186 caracteres alem da pasta do app; o Windows (sem caminhos longos) limita a 259
        if (precisaLicenca && AppEnv.Root.Length > 70)
            painel.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), FontWeight = FontWeights.SemiBold, Foreground = BrushFor(Level.Warn),
                Text = L.S($"Atenção: esta pasta tem {AppEnv.Root.Length} caracteres e o Android NDK tem caminhos muito longos. Para evitar erros, clique em “Agora não”, ", $"Warning: this folder path has {AppEnv.Root.Length} characters and the Android NDK has very long paths. To avoid errors, click “Not now”, ") +
                       L.S("mova o Nightworks.exe para uma pasta curta (ex.: C:\\Nightworks) e abra de novo.", "move Nightworks.exe to a short folder (e.g. C:\\Nightworks) and open it again."),
            });
        CheckBox? aceite = null;
        if (precisaLicenca)
        {
            var link = new Hyperlink(new Run(EnvSetup.TermsUrl)) { NavigateUri = new Uri(EnvSetup.TermsUrl) };
            link.RequestNavigate += (_, ev) => { try { Process.Start(new ProcessStartInfo(ev.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { } ev.Handled = true; };
            var termos = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            termos.Inlines.Add(L.S("O Android SDK e o NDK têm termos de uso próprios do Google: ", "The Android SDK and NDK have their own Google terms of use: "));
            termos.Inlines.Add(link);
            termos.Inlines.Add(L.S(". Eles precisam ser aceitos por você.", ". You need to accept them yourself."));
            painel.Children.Add(termos);
            aceite = new CheckBox { Content = L.S("Li e aceito os termos de uso do Android SDK e do NDK", "I have read and accept the Android SDK and NDK terms of use"), Margin = new Thickness(0, 0, 0, 10) };
            painel.Children.Add(aceite);
        }
        var ok = new Button { Content = L.S("Configurar agora", "Set up now"), Style = (Style)FindResource("AccentButtonStyle"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0), IsEnabled = !precisaLicenca };
        var cancel = new Button { Content = L.S("Agora não", "Not now"), IsCancel = true };
        if (aceite != null) { aceite.Checked += (_, _) => ok.IsEnabled = true; aceite.Unchecked += (_, _) => ok.IsEnabled = false; }
        ok.Click += (_, _) => dlg.DialogResult = true;
        painel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { ok, cancel } });
        dlg.Content = new ScrollViewer { Content = painel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        { var a = Environment.GetCommandLineArgs(); var si = Array.IndexOf(a, "--setup-shot");   // teste visual: salva a janela de setup e fecha
          if (si >= 0 && si + 1 < a.Length) dlg.Loaded += async (_, _) => { await Task.Delay(900); ExSnapWindow(dlg, a[si + 1]); dlg.DialogResult = false; }; }
        if (dlg.ShowDialog() != true) { TxtEnvStatus.Text = L.S("Configuração adiada. Use “Configurar ambiente” quando quiser.", "Setup postponed. Use “Set up environment” whenever you like."); return; }

        bool aceitou = aceite?.IsChecked == true || !precisaLicenca;
        busy = true; RefreshButtons(); PbEnv.Visibility = Visibility.Visible; BtnEnvSetup.Visibility = Visibility.Collapsed; BtnEnvCancel.Visibility = Visibility.Visible;
        TxtEnvStatus.Text = L.S("Configurando… (acompanhe o log abaixo)", "Setting up… (follow the log below)");
        cts = new CancellationTokenSource();
        var ct = cts.Token;
        try
        {
            await Task.Run(() => EnvSetup.RunAsync(plan, aceitou, l => Dispatcher.BeginInvoke(() => { AppendLog("[setup] " + l); TxtEnvStatus.Text = l; }), ct), ct);
            TxtEnvStatus.Text = L.S("Configuração concluída.", "Setup complete.");
        }
        catch (ToolError ex) { TxtEnvStatus.Text = ex.Message; AppendLog("[setup] ERRO: " + ex.Message); }
        catch (OperationCanceledException) { TxtEnvStatus.Text = L.S("Cancelado. O que já foi baixado e conferido fica; rode de novo para continuar.", "Cancelled. What was already downloaded and verified is kept; run it again to continue."); }
        catch (Exception ex) { TxtEnvStatus.Text = $"{ex.GetType().Name}: {ex.Message}"; AppendLog("[setup] ERRO: " + ex); }
        busy = false; PbEnv.Visibility = Visibility.Collapsed; BtnEnvCancel.Visibility = Visibility.Collapsed; RefreshButtons();
        AppEnv.ResetCache();
        RenderEnv(await RunEnvAsync(false));
        RestoreProject();
    }
}
