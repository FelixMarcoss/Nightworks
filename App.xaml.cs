using System.Windows;

namespace ModMenuTool;

public partial class App : Application
{
    public App()
    {
        // o idioma precisa estar definido antes de qualquer tela ou texto. --lang pt|en vale so para esta execucao (testes)
        var args = Environment.GetCommandLineArgs(); var li = Array.IndexOf(args, "--lang");
        Core.L.Set(li >= 0 && li + 1 < args.Length ? args[li + 1] : Core.L.Resolve(Core.Settings.Load().Lang));
        DispatcherUnhandledException += (_, e) =>
        {
            try { File.WriteAllText(Path.Combine(Core.AppEnv.Root, "gui_error.log"), e.Exception.ToString()); } catch { }
            MessageBox.Show(e.Exception.Message, Core.L.S("Erro inesperado", "Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
    }
}
