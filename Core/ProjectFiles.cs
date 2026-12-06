namespace ModMenuTool.Core;

/// <summary>Operacoes sobre os arquivos de um projeto <c>&lt;Jogo&gt;_Menu</c> ja gerado.</summary>
public static class ProjectFiles
{
    /// <summary>Arquivos que o usuario edita e que o template pode atualizar.</summary>
    public static readonly string[] EditableFiles = ["Mods.h", "MenuUI.h"];

    static string TemplateIncludes => Path.Combine(AppEnv.TemplateDir, "app", "src", "main", "cpp", "includes");

    /// <summary>
    /// Volta Mods.h e MenuUI.h ao padrao do template atual. Antes, copia os atuais para
    /// <c>&lt;projeto&gt;\_backup\&lt;data&gt;\</c> (nada se perde). So mexe nesses dois arquivos: ModApi.h, Natives.h, o Java
    /// e o manifest ficam como estao, entao o "Atualizar mods" continua valendo.
    /// </summary>
    /// <returns>A pasta do backup.</returns>
    public static string RestoreDefaults(GamePaths p)
    {
        if (!p.HasProject) throw new ToolError(L.S("este jogo ainda nao tem projeto (rode o passo 1).", "this game has no project yet (run step 1)."));
        foreach (var f in EditableFiles)
            if (!File.Exists(Path.Combine(TemplateIncludes, f)))
                throw new ToolError(L.S($"o template nao tem {f}: {TemplateIncludes}", $"the template does not have {f}: {TemplateIncludes}"));

        var backup = Path.Combine(p.Project, "_backup", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(backup);
        foreach (var f in EditableFiles)
        {
            var dst = Path.Combine(p.Includes, f);
            if (File.Exists(dst)) File.Copy(dst, Path.Combine(backup, f), true);
        }
        foreach (var f in EditableFiles)
            File.Copy(Path.Combine(TemplateIncludes, f), Path.Combine(p.Includes, f), true);
        return backup;
    }
}
