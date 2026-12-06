#nullable disable
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModMenuTool.Explorer;

public sealed class DominioDef
{
    public string Chave { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Desc { get; set; } = "";
}

public sealed class RegraDef
{
    public string Tipo { get; set; } = "";
    public string Valor { get; set; } = "";
    public double Peso { get; set; }
    public string Dominio { get; set; } = "";
    public string Sub { get; set; } = "";
    public string Nota { get; set; } = "";
    // compilado
    public Regex Regex { get; set; }
}

public sealed class OverrideDef
{
    public string Nome { get; set; } = "";
    public string Dominio { get; set; } = "";
    public string Sub { get; set; } = "";
    public string Nota { get; set; } = "";
}

public sealed class TagDef
{
    public string Tag { get; set; } = "";
    public string Regex { get; set; } = "";
    public Regex Compilado { get; set; }
}

/// <summary>Taxonomia + regras de classificacao (regras.json).</summary>
public sealed class Taxonomia
{
    public int Versao { get; set; }
    public List<DominioDef> Dominios { get; set; } = new();
    public List<RegraDef> Regras { get; set; } = new();
    public List<OverrideDef> Overrides { get; set; } = new();
    public List<TagDef> Tags { get; set; } = new();
    public Dictionary<string, List<List<string>>> Canon { get; set; } = new();
    public Dictionary<string, List<string>> Evidencia { get; set; } = new();
    public List<List<string>> FeaturePrefix { get; set; } = new();

    public Dictionary<string, DominioDef> PorChave { get; } = new();
    public Dictionary<string, OverrideDef> OverridePorNome { get; } = new();

    public static Taxonomia Carregar(string caminho)
    {
        var json = File.ReadAllText(caminho);
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var t = JsonSerializer.Deserialize<Taxonomia>(json, opts)
                ?? throw new InvalidDataException("regras.json invalido");

        foreach (var r in t.Regras)
        {
            r.Tipo = (r.Tipo ?? "").Trim();
            if (r.Tipo == "name_re")
                r.Regex = new Regex(r.Valor, RegexOptions.Compiled);
        }
        foreach (var g in t.Tags)
            g.Compilado = new Regex(g.Regex, RegexOptions.Compiled);

        foreach (var d in t.Dominios) t.PorChave[d.Chave] = d;
        foreach (var o in t.Overrides) t.OverridePorNome[o.Nome] = o;

        if (!t.Canon.ContainsKey("OUTRO"))
            t.Canon["OUTRO"] = new List<List<string>> { new() { ".", "Nao classificado" } };

        return t;
    }

    /// <summary>Subdominio canonico (mesma tabela usada na analise).</summary>
    public string Canonizar(string dominio, string nome, string baseSimples)
    {
        if (!Canon.TryGetValue(dominio, out var regras) || regras.Count == 0)
            return "Geral";

        var cands = new List<string> { nome };
        int lt = nome.IndexOf('<');
        if (lt > 0) cands.Add(nome[..lt]);
        int dot = nome.IndexOf('.');
        if (dot > 0) cands.Add(nome[..dot]);

        foreach (var c in cands)
            foreach (var par in regras)
                if (par.Count >= 2 && Regex.IsMatch(c, par[0]))
                    return par[1];

        if (!string.IsNullOrEmpty(baseSimples))
            foreach (var par in regras)
                if (par.Count >= 2 && Regex.IsMatch(baseSimples, par[0]))
                    return par[1];

        return "Geral";
    }
}
