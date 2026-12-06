using ModMenuTool.Core;

/// <summary>Teste do amortecedor de log: dotnet run -- log</summary>
static class LogTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }

    public static int Run()
    {
        var b = new LogBuffer(maxPerDrain: 500, keep: 1500, trimAt: 2500);
        Ok(b.Drain() == null, "vazio: nada a desenhar");
        b.Add("a"); b.Add("b");
        var d = b.Drain()!.Value;
        Ok(!d.Replace && d.Text == "a" + Environment.NewLine + "b" + Environment.NewLine, "poucas linhas: acrescenta em ordem");

        // enxurrada: 1 milhao de linhas vindas de 4 threads
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k => { for (int i = 0; i < 250_000; i++) b.Add($"t{k} {i}"); });
        d = b.Drain()!.Value;
        var n = d.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Ok(n.Length == 501 && n[0].Contains("999") && n[0].Contains("print_cada"), "1 milhao de linhas: um bloco de 500 + aviso de 999.500 omitidas", $"{n.Length} linhas em {sw.ElapsedMilliseconds} ms");

        // a caixa de texto nunca passa do limite
        var box = 0; var maior = 0; var trocas = 0;
        for (int r = 0; r < 100; r++)
        {
            for (int i = 0; i < 400; i++) b.Add($"r{r} {i}");
            var x = b.Drain()!.Value;
            var q = x.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length;
            if (x.Replace) { box = q; trocas++; } else box += q;
            maior = Math.Max(maior, box);
            if (r == 99) Ok(x.Text.TrimEnd().EndsWith("r99 399"), "a linha mais nova sempre aparece");
        }
        Ok(maior <= 2500 && trocas > 0, "a tela nunca acumula mais que 2500 linhas", $"maximo {maior}, {trocas} limpezas");

        // ---- filtro, nivel, pausa, limpar, copiar
        const string I = "12-01 21:47:50.579 I/MUFFIN  ( 6085): ", W = "12-01 21:47:50.579 W/MUFFIN  ( 6085): ", E = "12-01 21:47:50.579 E/BNM     ( 6085): ";
        Ok(LogBuffer.LevelOf(I + "x") == 0 && LogBuffer.LevelOf(W + "x") == 1 && LogBuffer.LevelOf(E + "x") == 2, "nivel do logcat: I/W/E");
        Ok(LogBuffer.LevelOf("[inject] ERRO: falhou") == 2 && LogBuffer.LevelOf("[inject] AVISO: x") == 1 && LogBuffer.LevelOf("[inject] ok") == 0, "nivel das linhas do app");
        var f = new LogBuffer(maxPerDrain: 500, keep: 1500, trimAt: 2500, storeMax: 1000);
        string[] cinco = [I + "Active: 0", I + "Opponent cards", W + "hook lento", E + "classe nao achada", "12-01 21:47:50.645 I/Unity   ( 6085): outra coisa"];
        foreach (var l in cinco) f.Add(l);
        string[] Ls(string t) => t.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        f.SetFilter("MUFFIN", 0); Ok(Ls(f.Rebuild()).Length == 3, "filtro de texto (sem diferenciar maiusculas)");
        f.SetFilter("muffin", 1); Ok(Ls(f.Rebuild()).Length == 1, "texto + so avisos e erros");
        f.SetFilter("", 2); Ok(Ls(f.Rebuild()) is [var so] && so.Contains("classe nao achada"), "so erros");
        f.SetFilter("", 0); Ok(Ls(f.Rebuild()).Length == 5, "filtro vazio volta tudo");

        // linhas novas respeitam o filtro ativo
        f.SetFilter("active", 0); f.Rebuild();
        f.Add(I + "Active: 1"); f.Add(I + "nada a ver");
        Ok(Ls(f.Drain()!.Value.Text) is [var nova] && nova.Contains("Active: 1"), "linha nova passa so se casa com o filtro");
        f.SetFilter("", 0); f.Rebuild();

        // pausa: nada novo na tela, mas nada se perde
        f.Pause();
        for (int i = 0; i < 10; i++) f.Add(I + $"durante a pausa {i}");
        Ok(f.Paused && f.Drain() == null, "pausado: a tela nao recebe nada");
        var voltou = Ls(f.Resume());
        Ok(!f.Paused && voltou.Length == 5 + 2 + 10 && voltou[^1].EndsWith("durante a pausa 9"), "continuar: tudo o que chegou na pausa aparece", $"{voltou.Length} linhas");

        // filtrar com a pausa ligada ainda funciona sobre o que foi guardado
        f.Pause(); f.SetFilter("pausa 3", 0);
        Ok(Ls(f.Rebuild()) is [var umа] && umа.EndsWith("pausa 3"), "pausado + filtro: acha no que foi guardado"); f.SetFilter("", 0); f.Resume();

        // copiar/salvar
        f.SetFilter("pausa 7", 0);
        Ok(Ls(f.AllText(onlyMatching: true)).Length == 1 && Ls(f.AllText(onlyMatching: false)).Length == 17 && f.HasFilter, "copiar/salvar: filtrado ou tudo");
        f.SetFilter("", 0);

        // o limite de memoria vale
        for (int i = 0; i < 5000; i++) f.Add($"mem {i}");
        Ok(f.Count <= 1100 && Ls(f.AllText(false)).Last() == "mem 4999", "guarda so as ultimas linhas (limite 1000 + folga)", $"{f.Count} guardadas");

        // limpar
        f.Clear();
        Ok(f.Count == 0 && f.Drain() == null && f.Rebuild() == "" && Ls(f.AllText(false)).Length == 0, "limpar: tudo vazio");

        // enxurrada com filtro: o que casa passa, o resto nem entra na fila
        var g = new LogBuffer(); g.SetFilter("raro", 0);
        Parallel.For(0, 4, k => { for (int i = 0; i < 200_000; i++) g.Add(i % 50_000 == 0 ? $"raro {k} {i}" : $"comum {k} {i}"); });
        Ok(Ls(g.Drain()!.Value.Text).Count(x => x.StartsWith("raro")) == 16, "800 mil linhas, filtro raro: as 16 que casam chegam (sem omitir)");
        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }
}
