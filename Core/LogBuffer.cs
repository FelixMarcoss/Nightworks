using System.Text.RegularExpressions;

namespace ModMenuTool.Core;

/// <summary>
/// Amortece o log antes de ir para a tela. Quem produz (adb logcat, compilacao...) chama Add de qualquer thread; a janela
/// chama Drain num intervalo fixo e desenha um bloco so. Com log rapido demais (um print por frame) sobram apenas as linhas
/// mais novas de cada intervalo e o resto e contado como omitido: a memoria e o trabalho da tela ficam sempre limitados.
/// Alem disso guarda as ultimas <paramref name="storeMax"/> linhas (para filtrar, pausar, copiar e salvar sem perder nada).
/// </summary>
public class LogBuffer(int maxPerDrain = 500, int keep = 1500, int trimAt = 2500, int storeMax = 100_000)
{
    readonly object gate = new();
    readonly Queue<string> pending = new();
    readonly Queue<string> history = new();   // as ultimas 'keep' linhas ja entregues (para encolher a caixa de texto)
    readonly List<string> store = [];          // as ultimas 'storeMax' linhas recebidas, todas (inclusive as que a tela omitiu ou filtrou)
    long omitted;
    int shown;                                 // linhas que a caixa de texto tem hoje
    string filter = "";
    int minLevel;                              // 0 = tudo, 1 = avisos ou pior, 2 = so erros
    bool paused;

    // logcat: "12-01 21:47:50.579 I/MUFFIN ( 6085): texto"
    static readonly Regex Logcat = new(@"^\d\d-\d\d \d\d:\d\d:\d\d\.\d+ ([VDIWEF])/", RegexOptions.Compiled);

    public bool Paused { get { lock (gate) return paused; } }
    /// <summary>Quantas linhas estao guardadas (limitado a storeMax).</summary>
    public int Count { get { lock (gate) return store.Count; } }

    /// <summary>0 = informativa, 1 = aviso, 2 = erro. Linhas do app (sem formato de logcat) usam as palavras AVISO/ERRO.</summary>
    public static int LevelOf(string line)
    {
        var m = Logcat.Match(line);
        if (m.Success) return m.Groups[1].Value[0] switch { 'W' => 1, 'E' or 'F' => 2, _ => 0 };
        if (line.Contains("ERRO", StringComparison.OrdinalIgnoreCase) || line.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || line.Contains("FATAL", StringComparison.OrdinalIgnoreCase)) return 2;
        if (line.Contains("AVISO", StringComparison.OrdinalIgnoreCase) || line.Contains("WARN", StringComparison.OrdinalIgnoreCase)) return 1;
        return 0;
    }

    bool Matches(string line) =>
        (filter.Length == 0 || line.Contains(filter, StringComparison.OrdinalIgnoreCase)) && (minLevel == 0 || LevelOf(line) >= minLevel);

    public void Add(string line)
    {
        lock (gate)
        {
            store.Add(line);
            if (store.Count > storeMax + storeMax / 10) store.RemoveRange(0, store.Count - storeMax);
            if (paused || !Matches(line)) return;
            pending.Enqueue(line);
            if (pending.Count > maxPerDrain) { pending.Dequeue(); omitted++; }
        }
    }

    /// <summary>
    /// O que mudou desde a ultima chamada. Nulo se nada (ou pausado). Replace=false: acrescente Text na caixa.
    /// Replace=true: a caixa passou do limite; troque todo o conteudo por Text (so as linhas mais recentes).
    /// </summary>
    public (string Text, bool Replace)? Drain()
    {
        List<string> batch; long lost;
        lock (gate)
        {
            if (paused || pending.Count == 0) return null;
            batch = [.. pending]; pending.Clear();
            lost = omitted; omitted = 0;
        }
        if (lost > 0) batch.Insert(0, L.S($"... {lost:N0} linha(s) omitida(s): log rápido demais para a tela (use print_cada no jogo) ...",
                                          $"... {lost:N0} line(s) skipped: the log is too fast for the screen (use print_cada in the game) ..."));
        foreach (var l in batch) { history.Enqueue(l); if (history.Count > keep) history.Dequeue(); }
        shown += batch.Count;
        if (shown > trimAt)
        {
            shown = history.Count;
            return (string.Join(Environment.NewLine, history) + Environment.NewLine, true);
        }
        return (string.Join(Environment.NewLine, batch) + Environment.NewLine, false);
    }

    /// <summary>Muda o filtro (texto e nivel). Depois desta chamada a janela deve chamar <see cref="Rebuild"/>.</summary>
    public void SetFilter(string text, int level)
    {
        lock (gate) { filter = text.Trim(); minLevel = level; }
    }

    /// <summary>Texto novo para a caixa inteira: as ultimas linhas guardadas que passam no filtro. Descarta o que estava pendente.</summary>
    public string Rebuild()
    {
        lock (gate)
        {
            pending.Clear(); omitted = 0; history.Clear();
            var last = new List<string>();
            for (int i = store.Count - 1; i >= 0 && last.Count < keep; i--)
                if (Matches(store[i])) last.Add(store[i]);
            last.Reverse();
            foreach (var l in last) history.Enqueue(l);
            shown = last.Count;
            return last.Count == 0 ? "" : string.Join(Environment.NewLine, last) + Environment.NewLine;
        }
    }

    /// <summary>Pausado: a tela fica parada, mas as linhas continuam sendo guardadas.</summary>
    public void Pause() { lock (gate) paused = true; }

    /// <summary>Volta a desenhar. Devolve o texto novo da caixa (o que chegou durante a pausa entra).</summary>
    public string Resume()
    {
        lock (gate) paused = false;
        return Rebuild();
    }

    public void Clear()
    {
        lock (gate) { store.Clear(); pending.Clear(); history.Clear(); omitted = 0; shown = 0; }
    }

    /// <summary>Todas as linhas guardadas (ou so as que passam no filtro) para copiar/salvar.</summary>
    public string AllText(bool onlyMatching)
    {
        lock (gate)
        {
            var lines = onlyMatching ? store.Where(Matches) : store;
            return string.Join(Environment.NewLine, lines) + Environment.NewLine;
        }
    }

    public bool HasFilter { get { lock (gate) return filter.Length > 0 || minLevel > 0; } }
}
