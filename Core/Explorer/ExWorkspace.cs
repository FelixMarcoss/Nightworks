#nullable disable
using System.Reflection;
using System.Text.Json;

namespace ModMenuTool.Explorer;

/// <summary>Pasta de dados do Explorer de UM jogo (fica em &lt;jogo&gt;_dump\explorer): cache, regras, overrides.</summary>
public sealed class ExWorkspace
{
    private const string Magic = "LGEX3";
    public string Dir { get; }
    public ExWorkspace(string dir) { Dir = dir; }

    public string Cache => Path.Combine(Dir, "cache.bin");
    public string Regras => Path.Combine(Dir, "regras.json");
    public string Overrides => Path.Combine(Dir, "overrides.json");
    public string Perfil => Path.Combine(Dir, "perfil_para_ia.md");

    public void Garantir() { Directory.CreateDirectory(Dir); }

    // ------------------------------------------------------------------ regras
    public static string LerEmbutido(string nome)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream(nome) ?? throw new FileNotFoundException("recurso embutido ausente: " + nome);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>Cria regras.json do jogo se nao existir. "legends" usa as regras afinadas do Legends; o resto usa o conjunto generico.</summary>
    public void GarantirRegras(string slugDoJogo)
    {
        Garantir();
        if (File.Exists(Regras)) return;
        bool legends = (slugDoJogo ?? "").Contains("legends", StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(Regras, LerEmbutido(legends ? "regras.legends.json" : "regras.generico.json"));
    }

    public Taxonomia CarregarRegras(string slugDoJogo)
    {
        GarantirRegras(slugDoJogo);
        return Taxonomia.Carregar(Regras);
    }

    // ------------------------------------------------------------------ cache
    /// <summary>O cache vale se foi gravado para este mesmo dump (caminho, tamanho e data).</summary>
    public bool CacheValido(string dumpPath)
    {
        try
        {
            if (!File.Exists(Cache) || !File.Exists(dumpPath)) return false;
            using var fs = new FileStream(Cache, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var r = new BinaryReader(fs);
            if (r.ReadString() != Magic) return false;
            var path = r.ReadString(); long len = r.ReadInt64(); long ticks = r.ReadInt64();
            var fi = new FileInfo(dumpPath);
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(dumpPath), StringComparison.OrdinalIgnoreCase)
                   && len == fi.Length && ticks == fi.LastWriteTimeUtc.Ticks;
        }
        catch { return false; }
    }

    public void Salvar(Dados d)
    {
        Garantir();
        var tmp = Cache + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        using (var w = new BinaryWriter(fs))
        {
            w.Write(Magic);
            w.Write(d.DumpPath);
            var fi = new FileInfo(d.DumpPath);
            w.Write(fi.Exists ? fi.Length : 0);
            w.Write(fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0);

            w.Write(d.Tipos.Count);
            foreach (var t in d.Tipos)
            {
                w.Write(t.Id); w.Write(t.Tdi); w.Write(t.Image); w.Write(t.Ns); w.Write(t.Kind);
                w.Write(t.Nome); w.Write(t.Base); w.Write(t.Ifaces);
                w.Write(t.Start); w.Write(t.End); w.Write(t.NFields); w.Write(t.NProps);
                w.Write(t.NMethods); w.Write(t.TotalLines);
                w.Write(t.Dominio); w.Write(t.Sub); w.Write(t.Conf); w.Write(t.Why); w.Write(t.Tags);
                w.Write(t.Gerado); w.Write(t.Aninhada); w.Write(t.Jogo);
            }
            w.Write(d.Membros.Count);
            foreach (var m in d.Membros)
            {
                w.Write(m.TipoId); w.Write(m.Kind); w.Write(m.Nome); w.Write(m.Sig);
                w.Write(m.Rva); w.Write(m.Line); w.Write(m.Papel);
            }
        }
        File.Move(tmp, Cache, overwrite: true);
    }

    public Dados Carregar()
    {
        using var fs = new FileStream(Cache, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var r = new BinaryReader(fs);
        if (r.ReadString() != Magic) throw new InvalidDataException("cache invalido");
        var d = new Dados { DumpPath = r.ReadString() };
        r.ReadInt64(); r.ReadInt64();

        int nt = r.ReadInt32();
        d.Tipos = new List<Tipo>(nt);
        for (int i = 0; i < nt; i++)
        {
            d.Tipos.Add(new Tipo
            {
                Id = r.ReadInt32(), Tdi = r.ReadInt32(), Image = r.ReadString(), Ns = r.ReadString(),
                Kind = r.ReadString(), Nome = r.ReadString(), Base = r.ReadString(), Ifaces = r.ReadString(),
                Start = r.ReadInt32(), End = r.ReadInt32(), NFields = r.ReadInt32(), NProps = r.ReadInt32(),
                NMethods = r.ReadInt32(), TotalLines = r.ReadInt32(),
                Dominio = r.ReadString(), Sub = r.ReadString(), Conf = r.ReadString(),
                Why = r.ReadString(), Tags = r.ReadString(),
                Gerado = r.ReadBoolean(), Aninhada = r.ReadBoolean(), Jogo = r.ReadBoolean(),
            });
        }
        int nm = r.ReadInt32();
        d.Membros = new List<Membro>(nm);
        for (int i = 0; i < nm; i++)
        {
            d.Membros.Add(new Membro
            {
                TipoId = r.ReadInt32(), Kind = r.ReadString(), Nome = r.ReadString(),
                Sig = r.ReadString(), Rva = r.ReadString(), Line = r.ReadInt32(), Papel = r.ReadString(),
            });
        }
        d.Indexar();
        return d;
    }

    /// <summary>Le o dump, classifica com as regras do jogo e grava o cache.</summary>
    public Dados Indexar(string dumpPath, string slugDoJogo, IProgress<string> prog = null, CancellationToken ct = default)
    {
        var tx = CarregarRegras(slugDoJogo);
        var d = ExParser.Parse(dumpPath, prog, ct);
        Classificador.Classificar(d, tx, prog);
        AplicarOverrides(d, tx);
        Salvar(d);
        return d;
    }

    /// <summary>Reclassifica com as regras atuais (depois de editar/importar regras.json) sem reler o dump.</summary>
    public void Reclassificar(Dados d, string slugDoJogo, IProgress<string> prog = null)
    {
        var tx = CarregarRegras(slugDoJogo);
        Classificador.Classificar(d, tx, prog);
        AplicarOverrides(d, tx);
        Salvar(d);
    }

    // ------------------------------------------------------------------ overrides (mudancas manuais de dominio)
    public Dictionary<string, string> LerOverrides()
    {
        try { if (File.Exists(Overrides)) return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Overrides)) ?? new(); }
        catch { }
        return new();
    }

    public void SalvarOverride(string nome, string dominio)
    {
        Garantir();
        var dic = LerOverrides(); dic[nome] = dominio;
        File.WriteAllText(Overrides, JsonSerializer.Serialize(dic, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void AplicarOverrides(Dados d, Taxonomia tx)
    {
        var dic = LerOverrides();
        if (dic.Count == 0) return;
        foreach (var t in d.Tipos)
            if (dic.TryGetValue(t.Nome, out var dom) && !string.IsNullOrEmpty(dom))
            {
                t.Dominio = dom; t.Sub = tx.Canonizar(dom, t.Nome, t.BaseSimples); t.Conf = "alta"; t.Why = "manual (app)";
            }
    }
}
