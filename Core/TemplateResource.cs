using System.IO.Compression;
using System.Reflection;

namespace ModMenuTool.Core;

/// <summary>O template Android vai embutido no .exe (template.zip) e e extraido para template\ quando faltar.</summary>
public static class TemplateResource
{
    static string Marker => Path.Combine(AppEnv.TemplateDir, "app", "src", "main", "cpp", "includes", "GameConfig.h");

    public static bool IsPresent => File.Exists(Marker);

    /// <summary>Extrai o template embutido se template\ nao existir (ou estiver incompleto). false = nao ha nada embutido.</summary>
    public static bool EnsureExtracted(Action<string>? log = null)
    {
        if (IsPresent) return true;
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("template.zip");
        if (s == null) return false;
        log?.Invoke($"extraindo o template embutido para {AppEnv.TemplateDir} ...");
        if (Directory.Exists(AppEnv.TemplateDir)) Fs.DeleteDir(AppEnv.TemplateDir);   // incompleto: recomeca
        ZipFile.ExtractToDirectory(s, AppEnv.TemplateDir, true);
        return IsPresent;
    }
}
