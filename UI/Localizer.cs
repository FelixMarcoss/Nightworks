using System.Windows;
using System.Windows.Controls;
using ModernWpf.Controls;
using ModernWpf.Controls.Primitives;
using ModMenuTool.Core;

namespace ModMenuTool.UI;

/// <summary>Traduz os textos fixos das telas (XAML) para ingles: percorre a arvore logica e troca o que estiver no dicionario.</summary>
public static class Localizer
{
    /// <summary>Textos do XAML (chave = o texto em portugues exatamente como esta na tela).</summary>
    public static readonly Dictionary<string, string> En = new()
    {
        // navegacao e barra lateral
        ["Fluxo"] = "Workflow", ["Explorar"] = "Explore", ["Ambiente"] = "Environment", ["Modo escuro"] = "Dark mode",
        ["Mostrar log"] = "Show log", ["Limpar"] = "Clear", ["Salvar…"] = "Save…", ["Rolar sozinho"] = "Auto-scroll",
        ["Filtrar o log… (Ctrl+F)"] = "Filter the log… (Ctrl+F)", ["Apaga o log"] = "Clears the log",
        ["Congela a tela para você ler; as linhas continuam sendo guardadas e aparecem ao continuar"] = "Freezes the screen so you can read; lines keep being stored and show up when you resume",
        ["Mostra só as linhas que contêm o texto (sem diferenciar maiúsculas). Esc limpa."] = "Shows only the lines that contain the text (case-insensitive). Esc clears it.",
        ["Nível das linhas do logcat (I/W/E)"] = "Level of the logcat lines (I/W/E)",
        ["Copia o trecho selecionado, ou o log inteiro (já filtrado)"] = "Copies the selected text, or the whole log (already filtered)",
        ["Salva o log inteiro (já filtrado) num arquivo de texto"] = "Saves the whole log (already filtered) to a text file",
        // barra "Seus mods"
        ["Seus mods"] = "Your mods", ["Editar mods (Mods.h)"] = "Edit mods (Mods.h)",
        ["Abre o Mods.h do projeto: os hooks em BNM"] = "Opens the project's Mods.h: your BNM hooks",
        ["Editar aparência do menu (MenuUI.h)"] = "Edit menu look (MenuUI.h)",
        ["Abre o MenuUI.h: título, botões e sliders do menu"] = "Opens MenuUI.h: the menu title, buttons and sliders",
        ["⚡ Atualizar mods"] = "⚡ Update mods", ["Recompila só a .so e reinstala (segundos)"] = "Rebuilds only the .so and reinstalls (seconds)",
        ["Log ao vivo"] = "Live log", ["Abrir pasta do projeto"] = "Open project folder",
        ["Restaurar Mods.h / MenuUI.h ao padrão"] = "Reset Mods.h / MenuUI.h",
        ["Volta os dois arquivos ao template atual (faz backup dos seus antes)"] = "Restores both files from the current template (backs yours up first)",
        // fluxo
        ["ImGui + BNM + ShadowHook em jogos Unity IL2CPP. Escreva só os mods (Mods.h) e o menu (MenuUI.h)."] =
            "ImGui + BNM + ShadowHook for Unity IL2CPP games. You only write the mods (Mods.h) and the menu (MenuUI.h).",
        ["O jogo"] = "The game", ["APK, XAPK/APKS/APKM ou pasta já descompilada"] = "APK, XAPK/APKS/APKM or an already decompiled folder",
        ["Escolher APK…"] = "Choose APK…", ["Escolher pasta…"] = "Choose folder…", ["Nome do jogo"] = "Game name",
        ["Pasta de trabalho"] = "Working folder", ["1. Preparar jogo"] = "1. Prepare game",
        ["Abrir projeto existente…"] = "Open existing project…", ["Pacote"] = "Package", ["Versão Unity"] = "Unity version",
        ["ABIs usadas"] = "ABIs used", ["Instalar no aparelho (uma vez)"] = "Install on device (once)", ["Aparelho"] = "Device",
        ["Atualizar lista"] = "Refresh list", ["Espera (s)"] = "Wait (s)", ["2. Instalar no aparelho"] = "2. Install on device",
        ["Começar do zero (recopiar o jogo)"] = "Start from scratch (recopy the game)", ["Resultado"] = "Result",
        ["Escolha o APK do jogo para começar."] = "Choose the game APK to get started.", ["Mostrar APK final"] = "Show final APK",
        ["Abrir log completo"] = "Open full log", ["Cancelar"] = "Cancel",
        // dump
        ["Dump do jogo"] = "Game dump",
        ["Gere o dump do jogo (libil2cpp.so + global-metadata.dat, o mesmo processo do Il2CppDumper)."] =
            "Generate the game dump (libil2cpp.so + global-metadata.dat, the same process as Il2CppDumper).",
        ["Buscar classe (namespace.Nome)…"] = "Search class (namespace.Name)…", ["Buscar também em membros"] = "Also search members",
        ["Gerar dump"] = "Generate dump", ["Abrir pasta do dump"] = "Open dump folder", ["Selecione uma classe."] = "Select a class.",
        ["◀ Anterior"] = "◀ Previous", ["Próxima ▶"] = "Next ▶", ["Copiar"] = "Copy",
        // explorar
        ["Explorar o jogo"] = "Explore the game",
        ["Separa as classes do dump por função (UI, batalha, rede, dados…), pelos nomes. Gere o dump na aba Dump primeiro."] =
            "Groups the dump classes by purpose (UI, battle, network, data…) based on their names. Generate the dump in the Dump tab first.",
        ["Buscar classe, namespace ou base…"] = "Search class, namespace or base…", ["Domínio"] = "Domain", ["Subdomínio"] = "Subdomain",
        ["Confiança da classificação"] = "Classification confidence", ["Reindexar"] = "Reindex",
        ["Relê o dump.cs e reaplica as regras (use depois de gerar um dump novo)"] = "Re-reads dump.cs and reapplies the rules (use after generating a new dump)",
        ["Abrir pasta"] = "Open folder", ["Perfil para IA"] = "AI profile",
        ["Gera um resumo compacto do dump para colar num chat de IA, que devolve regras de classificação"] =
            "Creates a compact dump summary to paste into an AI chat, which returns classification rules",
        ["Importar regras da IA…"] = "Import AI rules…", ["Classe"] = "Class", ["Dom."] = "Dom.", ["Mét."] = "Meth.", ["Conf."] = "Conf.",
        ["Escolha uma classe na lista.\nDuplo clique mantém a aba aberta, para comparar várias classes."] =
            "Pick a class from the list.\nDouble-click keeps its tab open, so you can compare several classes.",
        // aba de classe
        ["Selecione uma classe"] = "Select a class", ["Hook de log do método"] = "Log hook for method",
        ["Gera o hook que só registra no log e copia para colar no Mods.h"] = "Creates a log-only hook and copies it, ready to paste into Mods.h",
        ["Quem usa"] = "Used by", ["Onde este tipo aparece no dump: campos, propriedades, parâmetros, retornos e herança"] =
            "Where this type appears in the dump: fields, properties, parameters, return values and inheritance",
        ["Ver código"] = "View code", ["Mudar domínio…"] = "Change domain…", ["Membros"] = "Members", ["Filtrar membros…"] = "Filter members…",
        ["só métodos"] = "methods only", ["Jogo atualizou"] = "Game updated",
        ["Troca os dados do jogo nesta mesma pasta pelo APK/XAPK novo, mantendo os seus mods, e gera o dump novo"] = "Replaces the game data in this same folder with the new APK/XAPK, keeping your mods, and creates the new dump",
        ["Nome"] = "Name", ["Papel"] = "Role", ["Assinatura"] = "Signature", ["Código"] = "Code",
        ["Usos"] = "Usages", ["Clique em “Quem usa” para procurar."] = "Click “Used by” to search.", ["Como"] = "How", ["Membro"] = "Member",
        // ambiente
        ["O que vem no pacote (apktool, baksmali, APKEditor, Il2CppDumper) e o que precisa estar instalado no PC (JDK, Android SDK, NDK, CMake)."] =
            "What ships with the app (apktool, baksmali, APKEditor, Il2CppDumper) and what the PC needs (JDK, Android SDK, NDK, CMake).",
        ["Configurar ambiente"] = "Set up environment",
        ["Baixa e instala sozinho o que falta: JDK, Android SDK/NDK/CMake e as ferramentas (tudo na pasta do app)"] =
            "Downloads and installs whatever is missing: JDK, Android SDK/NDK/CMake and the tools (all inside the app folder)",
        ["Verificar ambiente"] = "Check environment", ["Verificar e criar o keystore"] = "Check and create keystore",
    };

    static string Tr(string s) => En.TryGetValue(s, out var v) ? v : s;

    /// <summary>Aplica a traducao (nada faz em portugues). Chamar logo depois do InitializeComponent.</summary>
    public static void Apply(DependencyObject root)
    {
        if (!L.En) return;
        Walk(root, new HashSet<object>());
    }

    static void Walk(object node, HashSet<object> seen)
    {
        if (node is not DependencyObject o || !seen.Add(o)) return;

        if (o is Window w) w.Title = Tr(w.Title);
        if (o is TextBlock tb && tb.Inlines.Count <= 1 && !IsBound(tb, TextBlock.TextProperty) && tb.Text.Length > 0) tb.Text = Tr(tb.Text);
        if (o is ContentControl cc && cc.Content is string c) cc.Content = Tr(c);
        if (o is HeaderedContentControl hc && hc.Header is string h) hc.Header = Tr(h);
        if (o is FrameworkElement fe)
        {
            if (fe.ToolTip is string tip) fe.ToolTip = Tr(tip);
        }
        if (o is Control ctl)
        {
            if (ControlHelper.GetHeader(ctl) is string head) ControlHelper.SetHeader(ctl, Tr(head));
            var place = ControlHelper.GetPlaceholderText(ctl);
            if (!string.IsNullOrEmpty(place)) ControlHelper.SetPlaceholderText(ctl, Tr(place));
        }
        if (o is NumberBox nb && nb.Header is string nh) nb.Header = Tr(nh);
        if (o is DataGrid dg)
            foreach (var col in dg.Columns)
                if (col.Header is string ch) col.Header = Tr(ch);

        // o NavigationView nao expoe menu/cabecalho/rodape pela arvore logica
        if (o is NavigationView nav)
        {
            foreach (var item in nav.MenuItems) Walk(item, seen);
            if (nav.PaneHeader != null) Walk(nav.PaneHeader, seen);
            if (nav.PaneFooter != null) Walk(nav.PaneFooter, seen);
        }

        foreach (var child in LogicalTreeHelper.GetChildren(o)) Walk(child, seen);
    }

    static bool IsBound(DependencyObject o, DependencyProperty p) => System.Windows.Data.BindingOperations.IsDataBound(o, p);
}
