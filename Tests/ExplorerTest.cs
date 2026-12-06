using ModMenuTool.Explorer;

/// <summary>Teste isolado do Explorer: dotnet run -- explorer &lt;dump.cs&gt;</summary>
static class ExplorerTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }

    public static int Run(string[] a)
    {
        var dump = a[1];
        var tmp = Path.Combine(Path.GetTempPath(), "exptest_" + Guid.NewGuid().ToString("N")[..8]);
        var wsG = new ExWorkspace(Path.Combine(tmp, "generico")); var wsL = new ExWorkspace(Path.Combine(tmp, "legends"));
        var sw = System.Diagnostics.Stopwatch.StartNew();

        var dG = wsG.Indexar(dump, "outrojogo");     // regras genericas
        Console.WriteLine($"indexado (generico) em {sw.ElapsedMilliseconds} ms");
        var dL = wsL.Indexar(dump, "legends");        // regras afinadas do Legends
        var jg = dG.Tipos.Where(t => t.Jogo).ToList();
        Ok(dG.Membros.Count > 500_000, "membros (campos com // 0xNN entram)", $"{dG.Membros.Count:N0}");
        Ok(dG.Membros.Count(m => m.Kind == "field") > 150_000, "campos", $"{dG.Membros.Count(m => m.Kind == "field"):N0}");
        Ok(jg.Count > 27_000, "tipos do jogo", $"{jg.Count:N0}");

        // cobertura e concordancia do conjunto GENERICO (proxy de "jogo nunca visto"; o Legends afinado NAO e verdade-absoluta)
        var porId = dL.Tipos.ToDictionary(t => t.Id);
        int cl = jg.Count(t => t.Dominio != "OUTRO");
        var comAmbos = jg.Where(t => t.Dominio != "OUTRO" && porId[t.Id].Dominio != "OUTRO").ToList();
        int conc = comAmbos.Count(t => t.Dominio == porId[t.Id].Dominio);
        Console.WriteLine($"MEDIDO generico: {cl:N0}/{jg.Count:N0} classificados ({100.0 * cl / jg.Count:0.0}%); concordancia com Legends-afinado: {conc:N0}/{comAmbos.Count:N0} ({100.0 * conc / comAmbos.Count:0.0}%)");
        int clL = dL.Tipos.Where(t => t.Jogo).Count(t => t.Dominio != "OUTRO");
        Console.WriteLine($"MEDIDO legends-afinado: {clL:N0}/{jg.Count:N0} classificados ({100.0 * clL / jg.Count:0.0}%)");
        int altaG = jg.Count(t => t.Conf == "alta");
        Console.WriteLine($"MEDIDO generico: confianca alta em {altaG:N0} ({100.0 * altaG / jg.Count:0.0}%)");

        var (dist, cob) = ExProfile.Vocabulario(dG, 50, 200, 500);
        Console.WriteLine($"MEDIDO vocabulario: {dist:N0} palavras; top50 {cob[50]:P0}, top200 {cob[200]:P0}, top500 {cob[500]:P0}");

        // perfil para IA
        var txG = wsG.CarregarRegras("outrojogo");
        var perfil = ExProfile.Montar(dG, txG, "teste");
        File.WriteAllText(wsG.Perfil, perfil);
        Ok(perfil.Contains("## Domínios permitidos") && perfil.Contains("## Formato da resposta") && perfil.Length is > 5_000 and < 60_000, "perfil p/ IA", $"{perfil.Length:N0} caracteres (~{perfil.Length / 4:N0} tokens)");

        // importacao: 1 valida + 1 dominio falso + 1 regex quebrada + 1 tipo falso + 1 override
        var resp = "texto da IA...\n```json\n{\"regras\":[{\"tipo\":\"name_prefix\",\"valor\":\"Gv\",\"peso\":80,\"dominio\":\"PVP\",\"nota\":\"guerra\"}," +
                   "{\"tipo\":\"name_prefix\",\"valor\":\"Zzz\",\"peso\":80,\"dominio\":\"NAOEXISTE\"}," +
                   "{\"tipo\":\"name_re\",\"valor\":\"([\",\"peso\":50,\"dominio\":\"UI\"}," +
                   "{\"tipo\":\"magia\",\"valor\":\"X\",\"peso\":50,\"dominio\":\"UI\"}]," +
                   "\"tags\":[{\"tag\":\"GVG\",\"regex\":\"Gv\"}],\"overrides\":[{\"nome\":\"ComboModeManager\",\"dominio\":\"BTL\"}]}\n```";
        int antes = jg.Count(t => t.Dominio == "PVP");
        var r = ExProfile.Importar(resp, wsG, txG, "outrojogo");
        Ok(r.Regras == 1 && r.Tags == 1 && r.Overrides == 1 && r.Avisos.Count == 3, "importar: 1 regra/1 tag/1 override, 3 avisos", string.Join(" | ", r.Avisos));
        Ok(Directory.GetFiles(wsG.Dir, "regras.json.bak-*").Length == 1, "backup do regras.json");
        Raises(() => ExProfile.Importar("sem json nenhum", wsG, txG, "outrojogo"), "resposta sem JSON recusada");
        Raises(() => ExProfile.Importar("{\"regras\":[{\"tipo\":\"name_prefix\",\"valor\":\"A\",\"dominio\":\"NAO\"}]}", wsG, txG, "outrojogo"), "so regras invalidas recusado");
        wsG.Reclassificar(dG, "outrojogo");
        int depois = dG.Tipos.Where(t => t.Jogo).Count(t => t.Dominio == "PVP");
        Console.WriteLine($"MEDIDO: tipos em PVP {antes:N0} -> {depois:N0} apos importar 1 regra 'Gv*'");
        Ok(depois > antes, "regra importada mudou a classificacao");

        // cache
        Ok(wsG.CacheValido(dump), "cache valido para este dump");
        var d2 = wsG.Carregar();
        Ok(d2.Tipos.Count == dG.Tipos.Count && d2.Membros.Count == dG.Membros.Count, "cache recarrega igual");
        var cm = d2.Tipos.First(t => t.Nome == "ComboModeManager");
        Ok(d2.MembrosPorTipo[cm.Id].Count(m => m.Kind == "field") > 20, "ComboModeManager tem campos", $"{d2.MembrosPorTipo[cm.Id].Count(m => m.Kind == "field")} campos");
        Ok(cm.Dominio == "BTL", "override importado vale (ComboModeManager=BTL)");

        // funcao de log conforme o projeto
        var antigo = ExHook.Log(cm, d2.MembrosPorTipo[cm.Id].First(m => m.Kind == "method" && m.Sig.Contains("set_isFixedSelect")), out _, "Info_Log");
        Ok(antigo.Contains("Info_Log(\"[ComboModeManager.set_isFixedSelect]") && !antigo.Contains(" print("), "projeto antigo: hook usa Info_Log");
        var inc = Path.Combine(tmp, "includes"); Directory.CreateDirectory(inc);
        File.WriteAllText(Path.Combine(inc, "Globals.h"), "#define Info_Log(...) x\n");
        Ok(ExHook.LogFunctionFor(inc) == "Info_Log", "projeto sem print(): Info_Log");
        File.WriteAllText(Path.Combine(inc, "Mods.h"), "static inline void print(const char *fmt, ...) {}\n");
        Ok(ExHook.LogFunctionFor(inc) == "print", "print() colado no Mods.h: print");
        Ok(ExHook.LogFunctionFor(Path.Combine(tmp, "nao_existe")) == "print", "sem projeto: print");

        // quem usa (referencias por assinatura): RisingRushBallFlag tem 10 usos fora do proprio enum (conferido com grep no dump)
        var enumT = d2.Tipos.First(t => t.Nome == "RisingRushBallFlag");
        var sw2 = System.Diagnostics.Stopwatch.StartNew();
        var usos = ExUsos.Buscar(d2, enumT);
        Console.WriteLine($"MEDIDO usos de RisingRushBallFlag: {usos.Count} em {sw2.ElapsedMilliseconds} ms: " + string.Join("; ", usos.Select(u => $"{u.Como} {u.Classe.Nome}.{u.Membro?.Nome}")));
        Ok(usos.Count == 10, "usos do enum = 10", usos.Count.ToString());
        Ok(usos.Any(u => u.Como == "campo") && usos.Any(u => u.Como == "parâmetro") && usos.Any(u => u.Como == "propriedade") && usos.Any(u => u.Como == "retorno"), "categorias campo/parametro/propriedade/retorno");
        Ok(usos.All(u => u.Membro == null || !u.Membro.Sig.Contains("risingRushBallFlagX")) && ExUsos.Achar("public Foo.RisingRushBallFlag x", "RisingRushBallFlag") < 0 && ExUsos.Achar("void A(RisingRushBallFlags f)", "RisingRushBallFlag") < 0 && ExUsos.Achar("void A(RisingRushBallFlag f)", "RisingRushBallFlag") > 0, "fronteira de palavra (Outer.Nome e NomeMaior nao contam)");
        var herdeiros = ExUsos.Buscar(d2, d2.Tipos.First(t => t.Nome == "PeerSyncMonoBehaviour")).Where(u => u.Herda).ToList();
        Ok(herdeiros.Count > 5 && herdeiros.Any(u => u.Classe.Nome == "ComboModeManager"), "heranca: ComboModeManager herda de PeerSyncMonoBehaviour", $"{herdeiros.Count} herdeiros");

        Ok(d2.Membros.Where(m => m.Kind == "property").All(m => m.Nome.Length > 0), "toda propriedade tem nome (antes ficava vazio)");
        // hook de log
        var upd = d2.MembrosPorTipo[cm.Id].First(m => m.Kind == "method" && m.Sig.Contains("set_isFixedSelect"));
        var hk = ExHook.Log(cm, upd, out var why);
        Ok(hk != null && hk.Contains("print(\"[ComboModeManager.set_isFixedSelect]") && !hk.Contains("Info_Log") && hk.Contains("old_set_isFixedSelect(self, value);") && hk.Contains("GetMethod(\"set_isFixedSelect\", 1)"), "hook de log: metodo void com bool", why);
        var comRet = d2.MembrosPorTipo[cm.Id].First(m => m.Kind == "method" && m.Sig.StartsWith("public int get_"));
        var hk2 = ExHook.Log(cm, comRet, out _);
        Ok(hk2 != null && hk2.Contains("int r = old_") && hk2.Contains("return r;") && hk2.Contains("-> %d"), "hook de log: metodo com retorno int");
        var abs = d2.Membros.First(m => m.Kind == "method" && m.Sig.Contains("abstract") && m.Sig.EndsWith(";"));
        Ok(ExHook.Log(d2.PorId[abs.TipoId], abs, out var why2) == null && why2.Contains("abstrato"), "hook de log recusa metodo abstrato", abs.Sig);
        var fld = d2.MembrosPorTipo[cm.Id].First(m => m.Kind == "field");
        Ok(ExHook.Log(cm, fld, out _) == null, "hook de log recusa campo");

        if (a.Length > 2)
        {
            var alvos = new[] { "set_isFixedSelect(", "public int get_", "OnDieCharacter(", "OnCheckAttackerCritical(" };
            var usados = new HashSet<string>(); var blocos = new List<string>();
            foreach (var alvo in alvos)
            {
                var m = d2.Membros.FirstOrDefault(x => x.Kind == "method" && x.Sig.Contains(alvo) && x.Sig.EndsWith("{ }") && !usados.Contains(x.Nome));
                if (m == null) continue;
                usados.Add(m.Nome); blocos.Add(ExHook.Log(d2.PorId[m.TipoId], m, out _));
            }
            File.WriteAllText(a[2], string.Join("\n//----\n", blocos));
            Console.WriteLine($"amostra de {blocos.Count} hooks gravada em {a[2]}");
        }
        Directory.Delete(tmp, true);
        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }

    static void Raises(Action f, string what)
    {
        try { f(); fails++; Console.WriteLine($"FAIL {what}"); } catch (InvalidDataException) { Console.WriteLine($"OK   {what}"); }
    }
}
