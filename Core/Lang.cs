using System.Globalization;

namespace ModMenuTool.Core;

/// <summary>
/// Idioma do app (portugues ou ingles). Textos montados no codigo usam L.S("pt", "en"). Os dados da classificacao
/// (dominios, subdominios, papeis...) ficam em portugues no cache e nas regras e so sao traduzidos na hora de mostrar.
/// O painel de log tecnico fica em portugues de proposito: o painel de Resultado e montado lendo essas linhas.
/// Definido uma vez na abertura; trocar de idioma reinicia o app.
/// </summary>
public static class L
{
    public static bool En { get; private set; }

    public static string S(string pt, string en) => En ? en : pt;

    /// <summary>"pt" ou "en". Vazio = segue o idioma do Windows (portugues se o Windows estiver em portugues; senao ingles).</summary>
    public static string Resolve(string? setting) =>
        setting is "pt" or "en" ? setting : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt" : "en";

    public static void Set(string lang) => En = lang == "en";

    // ------------------------------------------------------------------ dados da classificacao (so exibicao)
    static string Lookup(Dictionary<string, string> map, string value) => En && map.TryGetValue(value, out var v) ? v : value;

    public static string Domain(string key, string namePt) => En && Domains.TryGetValue(key, out var v) ? v : namePt;
    public static string Sub(string sub) => Lookup(Subs, sub);
    /// <summary>Codigo curto do dominio na tela (a chave guardada continua a mesma).</summary>
    public static string Code(string key) => Lookup(Codes, key);
    /// <summary>Tags separadas por "|", traduzidas para a tela.</summary>
    public static string Tags(string tags) => !En || tags.Length == 0 ? tags : string.Join("|", tags.Split('|').Select(t => Lookup(TagNames, t)));

    static readonly Dictionary<string, string> Codes = new()
    {
        ["CENA"] = "SCENE", ["REDE"] = "NET", ["DADOS"] = "DATA", ["MISSAO"] = "MISSION", ["HIST"] = "STORY", ["EVENTO"] = "EVENT",
        ["GRAF"] = "GFX", ["IA"] = "AI", ["OUTRO"] = "OTHER",
    };

    static readonly Dictionary<string, string> TagNames = new()
    {
        ["GUILDA"] = "GUILD", ["LOJA"] = "SHOP", ["MISSAO"] = "MISSION", ["HISTORIA"] = "STORY", ["BATALHA"] = "BATTLE", ["TATICA"] = "TACTICS",
        ["PERSONAGEM"] = "CHARACTER", ["EVENTO"] = "EVENT", ["GRAFICO"] = "GRAPHICS", ["LOCALIZACAO"] = "LOCALIZATION", ["REDE"] = "NETWORK", ["IA"] = "AI",
    };

    /// <summary>Valores do GAME_INFO.md (o arquivo fica em portugues; so a exibicao e traduzida).</summary>
    public static string GameInfo(string value) => !En ? value : value
        .Replace("nao detectado", "not detected").Replace("(nao encontrado)", "(not found)").Replace("versao ", "version ")
        .Replace("**SIM**", "**YES**").Replace("SIM:", "YES:").Replace("criptografado/ofuscado", "encrypted/obfuscated")
        .Replace("Il2CppDumper direto nao vai ler", "Il2CppDumper cannot read it directly");

    public static string Role(string role) => Lookup(Roles, role);
    public static string Use(string how) => Lookup(Uses, how);

    public static string Confidence(string conf) => !En ? conf : conf switch
    {
        "alta" => "high", "media" => "medium", "baixa" => "low", "sem sinal" => "no signal", _ => conf,
    };

    /// <summary>"Por que esta aqui": traduz as justificativas geradas pelo classificador (as notas das regras ficam como estao).</summary>
    public static string Why(string why)
    {
        if (!En) return why;
        if (why.StartsWith("herda de ")) return "inherits from " + why[9..];
        return why switch
        {
            "prefixo de feature" => "feature prefix", "tipos usados nos membros" => "types used by its members",
            "nenhuma regra casou" => "no rule matched", "manual (app)" => "changed by hand (app)", _ => why,
        };
    }

    static readonly Dictionary<string, string> Domains = new()
    {
        ["UI"] = "UI / Interface", ["CENA"] = "Scenes & Navigation", ["BTL"] = "Action Battle", ["TACT"] = "Tactical Battle",
        ["PVP"] = "PvP & Multiplayer", ["REDE"] = "Network & Protocol", ["DADOS"] = "Master Data", ["SAVE"] = "Save, Account & Session",
        ["CHAR"] = "Characters & Equipment", ["GACHA"] = "Gacha, Shop & Monetization", ["MISSAO"] = "Missions & Progression",
        ["HIST"] = "Story", ["EVENTO"] = "Events & Special Modes", ["AUDIO"] = "Audio", ["GRAF"] = "Graphics & Production",
        ["L10N"] = "Localization", ["IA"] = "Artificial Intelligence", ["SDK"] = "SDKs & Platform", ["UTIL"] = "Utilities & Infra",
        ["ASSET"] = "Assets & Resources", ["EXT"] = "External Libraries", ["OUTRO"] = "Unclassified",
    };

    static readonly Dictionary<string, string> Roles = new()
    {
        ["construtor"] = "constructor", ["propriedade/evento"] = "property/event", ["ciclo de vida Unity"] = "Unity lifecycle",
        ["corrotina/fluxo"] = "coroutine/flow", ["callback/evento"] = "callback/event", ["comunicacao"] = "communication",
        ["consulta/regra"] = "query/rule", ["ciclo/fluxo"] = "cycle/flow", ["execucao/update"] = "execution/update",
        ["logica/outros"] = "logic/other", ["campo"] = "field", ["propriedade"] = "property",
    };

    static readonly Dictionary<string, string> Uses = new()
    {
        ["campo"] = "field", ["propriedade"] = "property", ["parâmetro"] = "parameter", ["retorno"] = "return",
        ["retorno + parâmetro"] = "return + param", ["herda de"] = "inherits", ["implementa"] = "implements",
    };

    static readonly Dictionary<string, string> Subs = new()
    {
        ["API e protocolo"] = "API & protocol", ["Agregadores"] = "Aggregators", ["Amistoso"] = "Friendly match",
        ["Animacao e prefabs"] = "Animation & prefabs", ["Animacao e transicao"] = "Animation & transitions",
        ["Aprimoramento (Plenty)"] = "Enhancement (Plenty)", ["AssetBundles e download"] = "AssetBundles & download",
        ["Assets de sprite e dados gerais"] = "Sprite assets & general data", ["Assets diversos"] = "Misc assets",
        ["Audio diversos"] = "Misc audio", ["Bibliotecas externas"] = "External libraries", ["Botoes e controles"] = "Buttons & controls",
        ["Carregamento"] = "Loading", ["Categorias e traducao"] = "Categories & translation", ["Cenas"] = "Scenes",
        ["Chaves de texto"] = "Text keys", ["Compras (IAP)"] = "Purchases (IAP)", ["Compras e login de loja"] = "Purchases & store login",
        ["Conquistas"] = "Achievements", ["Conta e takeover"] = "Account & takeover", ["Controladores de cena"] = "Scene controllers",
        ["DTOs e tipos de protocolo"] = "DTOs & protocol types", ["Dados e configuracoes"] = "Data & settings",
        ["Debug e log"] = "Debug & log", ["Dialogos e popups"] = "Dialogs & popups", ["Diarias e login bonus"] = "Dailies & login bonus",
        ["Equipamento"] = "Equipment", ["Estruturas de dados"] = "Data structures", ["Eventos diversos"] = "Misc events",
        ["Eventos gerais"] = "General events", ["Fluxos de tela"] = "Screen flows", ["Fluxos e tutorial"] = "Flows & tutorial",
        ["Funcoes e regras PvP"] = "PvP functions & rules", ["Gacha e loja diversos"] = "Misc gacha & shop",
        ["Gacha e sorteios"] = "Gacha & draws", ["Guilda (Cargo)"] = "Guild (Cargo)", ["GvG (guerra de guilda)"] = "GvG (guild war)",
        ["HUD de batalha"] = "Battle HUD", ["HUD, dialogos e ranking"] = "HUD, dialogs & ranking",
        ["Habilidades, arts e dano"] = "Abilities, arts & damage", ["Historia diversos"] = "Misc story",
        ["Historia e episodios"] = "Story & episodes", ["Holders de asset"] = "Asset holders", ["IA de batalha"] = "Battle AI",
        ["Icones, listas e itens"] = "Icons, lists & items", ["Idioma"] = "Language", ["Infra diversos"] = "Misc infra",
        ["Invasao"] = "Invasion", ["Listas e menus"] = "Lists & menus", ["Localizacao diversos"] = "Misc localization",
        ["Loja e trocas"] = "Shop & exchange", ["Managers e singletons"] = "Managers & singletons",
        ["Mapa, nos e party"] = "Map, nodes & party", ["Matching e P2P"] = "Matching & P2P", ["Missoes"] = "Missions",
        ["Missoes diversos"] = "Misc missions", ["Motor ADV (Utage)"] = "ADV engine (Utage)", ["Nao classificado"] = "Unclassified",
        ["Navegacao e raiz"] = "Navigation & root", ["Objetos e suporte de cena"] = "Scene objects & support",
        ["Party e deck"] = "Party & deck", ["Persistencia diversos"] = "Misc persistence", ["Personagem"] = "Character",
        ["Personagem e equip diversos"] = "Misc character & equipment", ["Personagem, movimento e camera"] = "Character, movement & camera",
        ["Plano de missao (passe)"] = "Mission plan (pass)", ["Plataforma diversos"] = "Misc platform",
        ["Producao e captura"] = "Production & capture", ["Proxies de dados"] = "Data proxies",
        ["Rating e temporadas"] = "Rating & seasons", ["Registro e replay"] = "Recording & replay",
        ["Render, camera e pos-processamento"] = "Rendering, camera & post-processing", ["Replay e canal"] = "Replay & channel",
        ["Requisicoes (DTO)"] = "Requests (DTO)", ["Respostas (DTO)"] = "Responses (DTO)", ["Resultado"] = "Result",
        ["Save local"] = "Local save", ["Serializacao"] = "Serialization", ["Sessao e login"] = "Session & login",
        ["Simulacao e progresso"] = "Simulation & progress", ["Sincronizacao/netcode"] = "Sync/netcode",
        ["Sistemas da batalha tatica"] = "Tactical battle systems", ["Sistemas de batalha"] = "Battle systems",
        ["Social (Facebook/Twitter/BNID)"] = "Social (Facebook/Twitter/BNID)", ["Tabelas master"] = "Master tables",
        ["Telas e janelas"] = "Screens & windows", ["Textos e numeros"] = "Texts & numbers", ["Time e status"] = "Team & status",
        ["Torneio e online"] = "Tournament & online", ["Torre"] = "Tower", ["Trend (party de outro jogador)"] = "Trend (other player's party)",
        ["Unico (producao)"] = "Unico (production)", ["UserData (servidor/local)"] = "UserData (server/local)",
        ["Utilitarios e extensoes"] = "Utilities & extensions", ["VFX e efeitos"] = "VFX & effects", ["Views e paineis"] = "Views & panels",
        ["Vozes"] = "Voices", ["Widgets diversos"] = "Misc widgets", ["Widgets e telas de UI"] = "UI widgets & screens",
        ["Logica da feature"] = "Feature logic", ["Evidencia em membros"] = "Evidence from members", ["Sem sinal"] = "No signal",
        ["Geral"] = "General",
    };
}
