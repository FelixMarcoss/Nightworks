using System.Windows;
using ModMenuTool.Core;
using ModMenuTool.Explorer;

namespace ModMenuTool.UI;

/// <summary>Gera os prints do README com o jogo FICTICIO (samples\DemoGame): nada de jogo real nem de pastas pessoais. Uso: --readme &lt;prefixo&gt;</summary>
public partial class MainWindow
{
    async Task ReadmeShotsAsync(string prefix)
    {
        for (int i = 0; i < 600 && !ready; i++) await Task.Delay(100);
        { var itens = Nav.MenuItems.OfType<ModernWpf.Controls.NavigationViewItem>().ToList(); Nav.SelectedItem = itens.First(i => (string?)i.Tag == "explore"); }
        for (int i = 0; i < 600 && (exData == null || exBusy); i++) await Task.Delay(100);
        if (exData == null) { AppendLog("[readme] explorador nao carregou"); Application.Current.Shutdown(2); return; }
        Tipo Achar(string nome) => exData.Tipos.First(t => t.Nome == nome);
        Width = 1500; Height = 860; await Task.Delay(400);

        // 1) campos, com o struct e o Vector3 abertos em linha (offsets somados)
        ExOpenPermanent(Achar("BattleManager")); await Task.Delay(700);
        var v = ExCurrent()!.View; v.MostrarCampos(); await Task.Delay(500);
        v.Expandir("lastDamage"); await Task.Delay(300); v.Expandir("hitPoint"); await Task.Delay(500);
        ExSnap(prefix + "_explore_fields.png");

        // 2) hook de log de um metodo
        v.TbMember.Text = "CalcDamage"; await Task.Delay(500);
        v.ChkMethods.IsChecked = true; await Task.Delay(300);
        v.SelectMethod(m => m.Nome == "CalcDamage"); await Task.Delay(300);
        v.MakeHook(); await Task.Delay(700);
        ExSnap(prefix + "_explore_hook.png");

        // 3) quem usa um tipo
        ExOpenPermanent(Achar("DamageInfo")); await Task.Delay(600);
        ExCurrent()!.View.ShowUsos(); await Task.Delay(1500);
        ExSnap(prefix + "_explore_usos.png");

        // 4) o log, com filtro
        { var itens = Nav.MenuItems.OfType<ModernWpf.Controls.NavigationViewItem>().ToList(); Nav.SelectedItem = itens.First(i => (string?)i.Tag == "flow"); }
        await Task.Delay(500);
        string[] linhas =
        [
            "I/MUFFIN  ( 4242): BNM pronto: Assembly-CSharp carregado",
            "I/MUFFIN  ( 4242): Alvo BattleManager.CalcDamage: hook OK",
            "I/MUFFIN  ( 4242): [BattleManager.CalcDamage] attacker=Unit#3 target=Unit#7 skill=12 -> 124.50",
            "I/MUFFIN  ( 4242): [BattleManager.CalcDamage] attacker=Unit#7 target=Unit#3 skill=4 -> 88.00",
            "W/MUFFIN  ( 4242): [UIManager.OpenWindow] janela ja aberta: Shop",
            "I/MUFFIN  ( 4242): [BattleManager.ApplyDamage] target=Unit#7 hp 410 -> 285",
            "E/BNM     ( 4242): campo nao encontrado: InventoryManager.legacyBag",
            "I/MUFFIN  ( 4242): [BattleManager.NextTurn] turno 5",
            "I/MUFFIN  ( 4242): [BattleManager.CalcDamage] attacker=Unit#3 target=Unit#7 skill=12 -> 131.25",
        ];
        BtnLogClear_Click(this, new RoutedEventArgs());   // tira as linhas "[shot] C:\..." do print
        for (int i = 0; i < linhas.Length; i++) AppendLog($"12-01 21:47:{50 + i / 3:00}.{(i * 137) % 1000:000} {linhas[i]}");
        await Task.Delay(800);
        ExSnap(prefix + "_log.png");
        Application.Current.Shutdown(0);
    }
}
