#nullable disable
using System.Text.RegularExpressions;

namespace ModMenuTool.Explorer;

/// <summary>Um TypeDef do dump (classe, struct, enum ou interface).</summary>
public sealed class Tipo
{
    public int Id;
    public int Tdi;
    public string Image = "";
    public string Ns = "";
    public string Kind = "";
    public string Nome = "";
    public string Base = "";
    public string Ifaces = "";
    public int Start;
    public int End;
    public int NFields;
    public int NProps;
    public int NMethods;
    public int TotalLines;
    public string Dominio = "";
    public string Sub = "";
    public string Conf = "";
    public string Why = "";
    public string Tags = "";

    public bool Jogo;      // pertence ao assembly do jogo (Assembly-CSharp*), nao a Unity/.NET/SDK
    public bool Gerado;
    public bool Aninhada;

    public string BaseSimples
    {
        get
        {
            var b = Base;
            if (string.IsNullOrEmpty(b)) return "";
            int i = b.IndexOf('<');
            return (i >= 0 ? b[..i] : b).Trim();
        }
    }

    public string NomeExibicao => Nome;
}

/// <summary>Um campo, propriedade ou metodo do dump.</summary>
public sealed class Membro
{
    public int TipoId { get; set; }
    public string Kind { get; set; } = "";   // field | property | method
    public string Nome { get; set; } = "";
    public string Sig { get; set; } = "";
    public string Rva { get; set; } = "";
    public int Line { get; set; }
    public string Papel { get; set; } = "";
}

/// <summary>Papeis estimados para um metodo (heuristica por nome/assinatura).</summary>
public static class Papeis
{
    private static readonly Regex ReCoroutine = new(@"^Co[A-Z]", RegexOptions.Compiled);
    private static readonly Regex ReCallback = new(@"^On[A-Z]", RegexOptions.Compiled);
    private static readonly Regex ReComunicacao = new("(Request|Response|Send|Receive|Connect|Disconnect|Api|API|Rpc|Socket)", RegexOptions.Compiled);
    private static readonly Regex ReConsulta = new(@"^(Get|Find|Is|Has|Can|Check|Calc|Convert|Create|Make|Build)[A-Z]", RegexOptions.Compiled);
    private static readonly Regex ReCiclo = new(@"^(Init|Initialize|Setup|SetUp|Load|Unload|Open|Close|Dispose|Destroy|Clear|Release|Attach|Apply)", RegexOptions.Compiled);
    private static readonly Regex ReExec = new(@"^(Update|Refresh|Exec|Execute|Do|Proc|Run|Play|Start|Stop|Begin|End|Finish)", RegexOptions.Compiled);

    private static readonly HashSet<string> Vida = new()
    {
        "Awake", "Start", "Update", "LateUpdate", "FixedUpdate", "OnEnable", "OnDisable",
        "OnDestroy", "OnApplicationPause", "OnApplicationFocus", "OnGUI", "Reset", "OnValidate"
    };

    public static string De(string nome, string assinatura)
    {
        if (nome is ".ctor" or ".cctor") return "construtor";
        if (nome.StartsWith("get_") || nome.StartsWith("set_") || nome.StartsWith("add_") || nome.StartsWith("remove_"))
            return "propriedade/evento";
        if (Vida.Contains(nome)) return "ciclo de vida Unity";
        if (assinatura.Contains("IEnumerator") || nome.Contains("Coroutine") || ReCoroutine.IsMatch(nome))
            return "corrotina/fluxo";
        if (ReCallback.IsMatch(nome)) return "callback/evento";
        if (ReComunicacao.IsMatch(nome)) return "comunicacao";
        if (ReConsulta.IsMatch(nome)) return "consulta/regra";
        if (ReCiclo.IsMatch(nome)) return "ciclo/fluxo";
        if (ReExec.IsMatch(nome)) return "execucao/update";
        return "logica/outros";
    }
}

/// <summary>Pacote de dados carregado na memoria.</summary>
public sealed class Dados
{
    public string DumpPath = "";
    public List<Tipo> Tipos = new();
    public List<Membro> Membros = new();
    public Dictionary<int, Tipo> PorId = new();
    public Dictionary<int, List<Membro>> MembrosPorTipo = new();

    public void Indexar()
    {
        PorId = new Dictionary<int, Tipo>(Tipos.Count);
        MembrosPorTipo = new Dictionary<int, List<Membro>>(Tipos.Count);
        foreach (var t in Tipos)
        {
            PorId[t.Id] = t;
            MembrosPorTipo[t.Id] = new List<Membro>(8);
        }
        foreach (var m in Membros)
        {
            if (MembrosPorTipo.TryGetValue(m.TipoId, out var l)) l.Add(m);
        }
    }

    public IEnumerable<Tipo> DoJogo => Tipos.Where(t => t.Jogo);
}
