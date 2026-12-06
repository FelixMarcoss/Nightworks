using ModMenuTool.Explorer;

/// <summary>Navegacao entre tipos e subcampos, contra o dump do Legends: dotnet run -- tipos &lt;dump.cs&gt;</summary>
static class TiposTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }

    public static int Run(string[] a)
    {
        var d = ExParser.Parse(a[1]);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var x = ExTipos.De(d);
        Console.WriteLine($"indice de tipos em {sw.ElapsedMilliseconds} ms; cabecalho de struct = 0x{x.CabecalhoStruct:X}");

        var mgr = d.Tipos.First(t => t.Jogo && t.Nome == "ComboModeManager");
        var campo = d.MembrosPorTipo[mgr.Id].First(m => m.Nome == "syncReceiveMsg");
        var r = x.TipoDireto(campo, mgr);
        Ok(r?.Tipo.Nome == "ComboModeMessage" && r.Tipo.Kind == "struct", "syncReceiveMsg -> struct ComboModeMessage");
        var sub = x.Campos(r!.Tipo);
        var linha = string.Join(", ", sub.Select(c => $"{c.Membro.Nome}@0x{c.Offset:X}"));
        Ok(linha == "declares@0x0, phaseCount@0x8, selectedIndex@0xC", "subcampos iguais aos do dnSpy", linha);

        string Nomes(string s) => string.Join("|", x.Referencias(s, mgr).Select(q => q.Tipo.Nome));
        Ok(Nomes("private void ReadNormalModeSyncMessage(ComboModeMessage message, TeamManager networkTeam) { }") == "ComboModeMessage|TeamManager", "parametros de metodo", Nomes("private void ReadNormalModeSyncMessage(ComboModeMessage message, TeamManager networkTeam) { }"));
        Ok(Nomes("public ComboModeManager.DopContext dopContext; // 0x5F0") == "ComboModeManager.DopContext", "tipo aninhado", Nomes("public ComboModeManager.DopContext dopContext; // 0x5F0"));
        Ok(Nomes("private List<ComboModeMessage> lista; // 0x10").StartsWith("List<") && Nomes("private List<ComboModeMessage> lista; // 0x10").EndsWith("|ComboModeMessage"), "generico e o argumento", Nomes("private List<ComboModeMessage> lista; // 0x10"));
        Ok(Nomes("public TeamManager TeamManager { get; }") == "TeamManager", "nome do membro nao vira tipo", Nomes("public TeamManager TeamManager { get; }"));
        Ok(Nomes("private int TeamManager; // 0x10") == "", "campo com nome de tipo", Nomes("private int TeamManager; // 0x10"));
        var s = "private ComboModeMessage syncMsg; // 0x5C8";
        Ok(x.ReferenciaEm(s, s.IndexOf("ModeMessage"), mgr)?.Tipo.Nome == "ComboModeMessage" && x.ReferenciaEm(s, 2, mgr) == null && x.ReferenciaEm(s, s.IndexOf("syncMsg"), mgr) == null, "clique: so o nome do tipo responde");

        var lst = x.Campos(r.Tipo).First(c => c.Membro.Nome == "declares");
        var lt = x.TipoDireto(lst.Membro, r.Tipo);
        Ok(lt != null && lt.Tipo.Nome == "List<T>" && x.Campos(lt.Tipo).Where(c => c.Declarado == lt.Tipo).All(c => c.Offset == null), "generico: offsets desconhecidos, nao 0x0 inventado");

        var en = d.Tipos.First(t => t.Jogo && t.Kind == "enum" && t.Nome.Equals("RisingRushBallFlag", StringComparison.OrdinalIgnoreCase));
        var v = x.Campos(en);
        Ok(v.Count > 0 && v.All(c => c.Valor.Length > 0), "enum: constantes com valor", string.Join(", ", v.Take(6).Select(c => $"{c.Membro.Nome}={c.Valor}")));

        var herdado = x.Campos(mgr);
        Ok(herdado.Any(c => c.Declarado != mgr) || mgr.Base == "MonoBehaviour", "herdados entram", $"{herdado.Count} campos, {herdado.Count(c => c.Declarado != mgr)} herdados, base {mgr.Base}");
        Ok(herdado.All(c => !ExTipos.EhEstatico(c.Membro.Sig)), "sem static/const nos subcampos");

        // todos os campos do jogo: quantos abrem em linha
        int total = 0, abrem = 0;
        sw.Restart();
        foreach (var t in d.Tipos.Where(t => t.Jogo && t.Kind != "enum"))
            foreach (var m in d.MembrosPorTipo[t.Id].Where(m => m.Kind == "field")) { total++; if (x.TipoDireto(m, t) != null) abrem++; }
        Console.WriteLine($"MEDIDO: {abrem:N0}/{total:N0} campos do jogo tem tipo que abre em subcampos ({sw.ElapsedMilliseconds} ms)");
        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }
}
