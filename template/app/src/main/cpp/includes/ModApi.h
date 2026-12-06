//
// ModApi.h - FRAMEWORK dos mods (ByNameModding). NAO EDITE: os seus mods ficam em Mods.h.
//
// O que ele faz por voce:
//   - carrega o BNM com hook (ShadowHook) ou, se o ShadowHook nao iniciar neste aparelho, SEM hook,
//     esperando o IL2CPP terminar de iniciar. Sem hook voce ainda resolve classes/metodos/campos e chama metodos.
//   - resolve cada hook pelo NOME (namespace, classe, metodo, numero de parametros) e instala quando o BNM estiver pronto
//   - mostra no menu o estado de cada hook (instalado / resolvido / classe nao achada / ...), com o RVA do metodo
//   - roda um autoteste do BNM (le Application.productName do jogo) na aba "BNM"
//   - chama os callbacks onReady / onDraw / onFrame dos seus mods
//
// Estados de hook:
//   HOOK OK      instalado pelo ShadowHook
//   RESOLVIDO    o metodo foi achado pelo nome (o RVA aparece), mas nao ha motor de hook (ShadowHook nao iniciou)
//   CLASSE?      a classe nao existe neste jogo/versao (confira namespace e nome no dump.cs)
//   METODO?      a classe existe, mas nao ha metodo com esse nome e numero de parametros
//   FALHOU       o ShadowHook recusou o hook (o motivo aparece no menu)
//======================================================================================================================
#pragma once
//======================================================================================================================
#include <Globals.h>
#include <dlfcn.h>
#include <atomic>
#include <chrono>
#include <csetjmp>
#include <cstring>
#include <csignal>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include <BNM/UserSettings/GlobalSettings.hpp>
#include <BNM/Loading.hpp>
#include <BNM/Class.hpp>
#include <BNM/Field.hpp>
#include <BNM/Method.hpp>
#include <BNM/Property.hpp>
#include <BNM/Operators.hpp>
#include <BNM/BasicMonoStructures.hpp>
#include <BNM/Utils.hpp>

#include <KittyInclude.hpp>
//======================================================================================================================
enum class HookState { Waiting, Hooked, Resolved, ClassNotFound, MethodNotFound, HookFailed };

struct HookDef {
    const char *ns;        // namespace da classe ("" se nao tiver)
    const char *cls;       // nome da classe
    const char *method;    // nome do metodo
    int params;            // numero de parametros do metodo, sem o this (-1 = qualquer sobrecarga)
    void *hookFn;          // sua funcao hook
    void **origSlot;       // onde guardar o ponteiro do metodo original
    HookState state = HookState::Waiting;
    std::string detail;    // motivo da falha / informacao extra
    uintptr_t rva = 0;     // endereco do metodo dentro da libil2cpp.so (quando resolvido)
};

struct IntSlider   { const char *label; int *value;   int lo;   int hi; };
struct FloatSlider { const char *label; float *value; float lo; float hi; };

struct ModDef {
    std::string name;
    bool *enabled = nullptr;
    std::vector<IntSlider> intSliders;
    std::vector<FloatSlider> floatSliders;
    std::vector<HookDef> hooks;
    void (*onDraw)() = nullptr;    // desenha ImGui extra dentro do cartao do mod (aba Mods)
    void (*onReady)() = nullptr;   // BNM pronto: resolva classes/campos aqui
    void (*onFrame)() = nullptr;   // todo frame, mesmo com o menu fechado (ex.: ESP com DrawUtils.h)
};

struct ModEngine {
    std::deque<ModDef> mods;               // registro opcional (Mod(...)); deque: enderecos estaveis
    std::deque<HookDef> adhoc;             // hooks feitos com HookMethod() em ModsOnBnmLoaded()
    std::atomic<int> phase{0};             // 0 parado, 1 aguardando IL2CPP, 2 pronto, 3 falhou
    bool shadowHookOk = false;
    bool hookedLoad = false;               // BNM carregado pelo hook do il2cpp_init (senao: sem hook)
    std::mutex mu;                         // protege as strings e o estado dos hooks
    std::string error, productName, version, unityVersion, selfTest;
    uintptr_t il2cppBase = 0;
};

static ModEngine &Engine() { static ModEngine e; return e; }

// Funcoes que VOCE escreve (Mods.h e MenuUI.h); o framework so chama.
static void ModsInit();          // Mods.h: antes do BNM carregar
static void ModsOnBnmLoaded();   // Mods.h: BNM pronto -> faca os hooks aqui (como o hack_thread do LGL)
static void ModsOnFrame();       // Mods.h: todo frame (ESP etc.)
static void DrawMods();          // MenuUI.h: seus controles ImGui da aba Mods

//======================================================================================================================
// API de registro (use em RegisterMods() dentro de Mods.h)
//======================================================================================================================
class ModBuilder {
    ModDef *d;
public:
    explicit ModBuilder(ModDef *def) : d(def) {}

    ModBuilder &toggle(bool *v) { d->enabled = v; return *this; }
    ModBuilder &slider(const char *label, int *v, int lo, int hi) { d->intSliders.push_back({label, v, lo, hi}); return *this; }
    ModBuilder &slider(const char *label, float *v, float lo, float hi) { d->floatSliders.push_back({label, v, lo, hi}); return *this; }

    // hook por nome: .hook("", "PlayerStats", "get_Gold", 0, hook_GetGold, &orig_GetGold)
    template<class H, class O>
    ModBuilder &hook(const char *ns, const char *cls, const char *method, int params, H hookFn, O *orig) {
        d->hooks.push_back(HookDef{ns, cls, method, params, (void *) hookFn, (void **) orig});
        return *this;
    }

    ModBuilder &onDraw(void (*f)()) { d->onDraw = f; return *this; }
    ModBuilder &onReady(void (*f)()) { d->onReady = f; return *this; }
    ModBuilder &onFrame(void (*f)()) { d->onFrame = f; return *this; }
};

static ModBuilder Mod(const char *name) {
    auto &e = Engine();
    e.mods.emplace_back();
    e.mods.back().name = name;
    return ModBuilder(&e.mods.back());
}

//======================================================================================================================
// Internos
//======================================================================================================================
static const char *HookStateText(HookState s) {
    switch (s) {
        case HookState::Waiting:        return "AGUARDANDO";
        case HookState::Hooked:         return "HOOK OK";
        case HookState::Resolved:       return "RESOLVIDO";
        case HookState::ClassNotFound:  return "CLASSE?";
        case HookState::MethodNotFound: return "METODO?";
        case HookState::HookFailed:     return "FALHOU";
    }
    return "?";
}

static uintptr_t RvaOf(void *p) {
    Dl_info info;
    if (p && dladdr(p, &info) && info.dli_fbase) return (uintptr_t) p - (uintptr_t) info.dli_fbase;
    return 0;
}

static void ResolveAndHook(HookDef &h) {
    auto &e = Engine();
    BNM::Class cls(h.ns, h.cls);
    if (!cls.IsValid()) { h.state = HookState::ClassNotFound; h.detail = "classe nao encontrada"; return; }
    BNM::MethodBase m = cls.GetMethod(h.method, h.params);
    if (!m.IsValid()) { h.state = HookState::MethodNotFound; h.detail = "metodo nao encontrado com " + std::to_string(h.params) + " parametro(s)"; return; }
    void *target = (void *) m._data->methodPointer;
    if (!target) { h.state = HookState::MethodNotFound; h.detail = "metodo sem corpo (abstrato/generico)"; return; }
    h.rva = RvaOf(target);
    if (!e.shadowHookOk) { h.state = HookState::Resolved; h.detail = "sem motor de hook (ShadowHook nao iniciou neste aparelho)"; return; }
    void *stub = shadowhook_hook_func_addr(target, h.hookFn, h.origSlot);
    if (!stub) {
        h.state = HookState::HookFailed;
        h.detail = shadowhook_to_errmsg(shadowhook_get_errno());
    } else {
        h.state = HookState::Hooked;
    }
}

// Hook estilo LGL/BNM, COM diagnostico no menu e no log:
//   HookMethod("ExemploClasse.PegarNumero", Class("", "ExemploClasse").GetMethod("PegarNumero"), new_PegarNumero, old_PegarNumero);
// Equivale a  BasicHook(Class(...).GetMethod(...), mod_x, orig_x)  do template LGL, mas diz se funcionou.
// `orig` e o seu ponteiro de funcao (lvalue); `label` aparece no menu (sem espacos no log: vira '_').
template<class H, class O>
static bool HookMethod(const char *label, BNM::MethodBase m, H hookFn, O &orig) {
    auto &e = Engine();
    std::lock_guard<std::mutex> lk(e.mu);
    e.adhoc.push_back(HookDef{"", "", label, 0, (void *) hookFn, (void **) &orig});
    HookDef &h = e.adhoc.back();
    if (!m.IsValid()) {
        h.state = HookState::MethodNotFound;
        h.detail = "classe ou metodo nao encontrado (confira nomes no dump.cs; pode ter sido removido por stripping)";
    } else if (void *target = (void *) m._data->methodPointer) {
        h.rva = RvaOf(target);
        if (!e.shadowHookOk) {
            h.state = HookState::Resolved;
            h.detail = "sem motor de hook (ShadowHook nao iniciou neste aparelho)";
        } else if (void *stub = shadowhook_hook_func_addr(target, h.hookFn, h.origSlot)) {
            (void) stub;
            h.state = HookState::Hooked;
        } else {
            h.state = HookState::HookFailed;
            h.detail = shadowhook_to_errmsg(shadowhook_get_errno());
        }
    } else {
        h.state = HookState::MethodNotFound;
        h.detail = "metodo sem corpo (abstrato/generico)";
    }
    std::string tag = label;
    for (auto &c: tag) if (c == ' ') c = '_';
    Info_Log("MOD %s | %s | %s %s (rva 0x%lx)", label, tag.c_str(), HookStateText(h.state), h.detail.c_str(), (unsigned long) h.rva);
    return h.state == HookState::Hooked;
}

// Autoteste do BNM. Por padrao so RESOLVE os metodos (nao executa nada do jogo). Chamar funcoes do motor Unity a partir
// da thread do BNM derrubou um jogo logo apos "BNM pronto" (SIGSEGV dentro da chamada), por isso fica desligado.
// 1 = o autoteste tambem CHAMA Application.get_productName/version/unityVersion (so para depurar).
#ifndef MOD_SELFTEST_CALL
#define MOD_SELFTEST_CALL 0
#endif

static std::string CallStringGetter(BNM::Class &cls, const char *name) {
    try {
        auto m = cls.GetMethod(name, 0);
        if (!m.IsValid()) return "(nao existe neste build: o jogo pode ter removido por stripping)";
#if MOD_SELFTEST_CALL
        BNM::Structures::Mono::String *s = m.cast<BNM::Structures::Mono::String *>()();
        return s ? s->str() : "(null)";
#else
        return "resolvido";
#endif
    } catch (...) {
        return "(excecao)";
    }
}

// Autoteste: usa so classes que existem em todo jogo Unity (UnityEngine.CoreModule)
static void BnmSelfTest() {
    auto &e = Engine();
    BNM::Class app("UnityEngine", "Application");
    std::lock_guard<std::mutex> lk(e.mu);
    if (!app.IsValid()) { e.selfTest = "FALHOU: UnityEngine.Application nao encontrada (UNITY_VER errado?)"; return; }
    e.productName = CallStringGetter(app, "get_productName");
    e.version = CallStringGetter(app, "get_version");
    e.unityVersion = CallStringGetter(app, "get_unityVersion");
    e.selfTest = "OK";
}

// BNM pronto (chamado pelo proprio BNM, em thread ja ligada ao IL2CPP)
static void OnBnmReady() {
    auto &e = Engine();
    static std::atomic<bool> once{false};
    if (once.exchange(true)) return;   // carga com hook e fallback sem hook nunca rodam os mods duas vezes
    BNM::AttachIl2Cpp();
    if (void *h = dlopen("libil2cpp.so", RTLD_NOLOAD | RTLD_LAZY)) {
        Dl_info di;
        void *sym = dlsym(h, "il2cpp_init");
        if (sym && dladdr(sym, &di)) e.il2cppBase = (uintptr_t) di.dli_fbase;
    }
    Info_Log("BNM pronto (%s). ShadowHook: %s", e.hookedLoad ? "carga com hook" : "carga sem hook", e.shadowHookOk ? "ativo" : "indisponivel");
    BnmSelfTest();
    Info_Log("BNM autoteste: %s | produto='%s' versao='%s' unity='%s'", e.selfTest.c_str(), e.productName.c_str(), e.version.c_str(), e.unityVersion.c_str());
    for (auto &m: e.mods) {
        for (auto &h: m.hooks) {
            {
                std::lock_guard<std::mutex> lk(e.mu);
                ResolveAndHook(h);
            }
            Info_Log("MOD %s | %s.%s::%s | %s %s (rva 0x%lx)", m.name.c_str(), h.ns, h.cls, h.method,
                     HookStateText(h.state), h.detail.c_str(), (unsigned long) h.rva);
        }
        if (m.onReady) m.onReady();
    }
    ModsOnBnmLoaded();   // seus hooks (estilo LGL)
    e.phase = 2;
}

static constexpr int kNoHookInitialDelayMs = 8000;
static constexpr int kHookedLoadWaitMs = 15000;   // tempo para o jogo chamar o il2cpp_init depois do hook

static void *BnmDlsymFinder(const char *name, void *handle) { return dlsym(handle, name); }

//----------------------------------------------------------------------------------------------------------------------
// Sondagem protegida: com o libil2cpp.so carregado mas o IL2CPP ainda NAO iniciado, chamar il2cpp_domain_get()
// derruba o processo (ponteiro nulo dentro do VM). Aqui a chamada roda sob um handler de SIGSEGV que volta
// com siglongjmp; se falhar, o IL2CPP simplesmente ainda nao esta pronto. O handler anterior (ex.: o da Unity)
// e restaurado logo depois e recebe qualquer falha que nao seja desta sondagem.
//----------------------------------------------------------------------------------------------------------------------
typedef void *(*DomainGetFn)();
typedef void *(*CorlibFn)();
typedef void *(*ThreadAttachFn)(void *);

struct ProbeCtx { DomainGetFn domainGet; CorlibFn corlib; void *domain; void *corlibImage; };

static thread_local sigjmp_buf gProbeJmp;
static thread_local volatile sig_atomic_t gProbeActive = 0;
static struct sigaction gProbeOldSegv;

static void ProbeSegvHandler(int sig, siginfo_t *info, void *ctx) {
    if (gProbeActive) {
        gProbeActive = 0;
        siglongjmp(gProbeJmp, 1);
    }
    // nao e da sondagem: repassa ao handler anterior
    if (gProbeOldSegv.sa_flags & SA_SIGINFO) gProbeOldSegv.sa_sigaction(sig, info, ctx);
    else if (gProbeOldSegv.sa_handler != SIG_DFL && gProbeOldSegv.sa_handler != SIG_IGN) gProbeOldSegv.sa_handler(sig);
    else { signal(sig, SIG_DFL); }
}

static void ProbeBody(ProbeCtx *c) {
    c->domain = c->domainGet();
    if (c->domain && c->corlib) c->corlibImage = c->corlib();
}

// true se terminou sem falha de memoria (c->domain/c->corlibImage preenchidos), false se o VM ainda nao esta pronto
static bool ProbeIl2cppReady(ProbeCtx *c) {
    struct sigaction sa;
    memset(&sa, 0, sizeof(sa));
    sa.sa_sigaction = ProbeSegvHandler;
    sa.sa_flags = SA_SIGINFO | SA_ONSTACK;
    sigemptyset(&sa.sa_mask);
    sigaction(SIGSEGV, &sa, &gProbeOldSegv);
    bool completed = false;
    if (sigsetjmp(gProbeJmp, 1) == 0) {
        gProbeActive = 1;
        ProbeBody(c);
        completed = true;
    }
    gProbeActive = 0;
    sigaction(SIGSEGV, &gProbeOldSegv, nullptr);
    return completed && c->domain && c->corlibImage;
}

// Inicia o BNM. Se o ShadowHook funciona: hook no il2cpp_init (carga cedo). Senao: espera o IL2CPP iniciar e carrega sem hook.
static void StartBnm(bool shadowHookOk) {
    auto &e = Engine();
    e.shadowHookOk = shadowHookOk;
    e.phase = 1;
    BNM::Loading::AddOnLoadedEvent(OnBnmReady);
    std::thread([shadowHookOk] {
        auto &e = Engine();
        // Sem ShadowHook nao da pra pegar o il2cpp_init: NAO toque no IL2CPP enquanto o jogo o inicializa (chamar
        // funcoes do VM em paralelo com o il2cpp_init derruba a Unity). Espera um tempo antes da 1a sondagem.
        if (!shadowHookOk) {
            Debug_Log("BNM: sem ShadowHook, esperando %d ms antes de sondar o IL2CPP", kNoHookInitialDelayMs);
            std::this_thread::sleep_for(std::chrono::milliseconds(kNoHookInitialDelayMs));
        }
        for (int i = 0; i < 240; ++i) {   // ~120 s
            void *h = dlopen("libil2cpp.so", RTLD_NOLOAD | RTLD_LAZY);
            if (!h) {
                if (i % 10 == 0) Debug_Log("BNM: aguardando libil2cpp.so (%d)", i);
            } else {
                // Com ShadowHook: hook no il2cpp_init SEM sondar antes. Chamar il2cpp_domain_get() antes do il2cpp_init
                // inicializa o GC nesta thread; depois o UnityMain coleta e o GC aborta com "Collecting from unknown
                // thread" (medido: SIGABRT no MuMu, DBL / Unity 6000.3). Se o hook nao disparar (IL2CPP ja estava
                // iniciada quando o menu carregou), cai na carga sem hook abaixo, que so sonda com o VM ja de pe.
                if (shadowHookOk && !e.hookedLoad && BNM::Loading::TryLoadByDlfcnHandle(h)) {
                    e.hookedLoad = true;
                    Info_Log("BNM: hook no il2cpp_init instalado, aguardando o jogo iniciar o IL2CPP.");
                    for (int w = 0; w < kHookedLoadWaitMs / 250 && e.phase != 2; ++w)
                        std::this_thread::sleep_for(std::chrono::milliseconds(250));
                    if (e.phase == 2) return;
                    Warning_Log("BNM: o il2cpp_init nao foi chamado em %d ms (IL2CPP ja iniciada?): carregando sem hook.", kHookedLoadWaitMs);
                }
                ProbeCtx c{(DomainGetFn) dlsym(h, "il2cpp_domain_get"), (CorlibFn) dlsym(h, "il2cpp_get_corlib"), nullptr, nullptr};
                auto attach = (ThreadAttachFn) dlsym(h, "il2cpp_thread_attach");
                if (!c.domainGet || !attach) {
                    if (i % 10 == 0) Debug_Log("BNM: simbolos il2cpp_* ausentes na libil2cpp.so");
                } else if (!ProbeIl2cppReady(&c)) {
                    if (i % 10 == 0) Debug_Log("BNM: IL2CPP carregada, aguardando o jogo inicia-la (%d)", i);
                } else {
                    // IL2CPP ja iniciada: folga de 1 s para o runtime terminar de subir, depois carrega sem hook
                    Debug_Log("BNM: IL2CPP iniciada (dominio %p); carregando sem hook", c.domain);
                    std::this_thread::sleep_for(std::chrono::milliseconds(1000));
                    attach(c.domain);
                    BNM::Loading::SetMethodFinder(BnmDlsymFinder, h);
                    BNM::Loading::TrySetupByUsersFinder();
                    return;
                }
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(500));
        }
        std::lock_guard<std::mutex> lk(e.mu);
        e.error = "libil2cpp.so nao iniciou em 120 s";
        e.phase = 3;
        Error_Log("BNM: %s", e.error.c_str());
    }).detach();
}

// Chamado todo frame (thread do GL), dentro do frame ImGui. Liga o thread ao IL2CPP na primeira vez,
// entao voce pode chamar BNM dentro de onDraw/onFrame.
static void ModFrame() {
    auto &e = Engine();
    if (e.phase != 2) return;
    static thread_local bool attached = false;
    if (!attached) { BNM::AttachIl2Cpp(); attached = true; }
    for (auto &m: e.mods) if (m.onFrame) m.onFrame();
    ModsOnFrame();
}

//======================================================================================================================
// Abas do menu
//======================================================================================================================
static ImVec4 HookColor(HookState s) {
    switch (s) {
        case HookState::Hooked:   return ImVec4(0.20f, 0.85f, 0.35f, 1);
        case HookState::Resolved: return ImVec4(0.35f, 0.75f, 1.00f, 1);
        case HookState::Waiting:  return ImVec4(0.75f, 0.75f, 0.75f, 1);
        default:                  return ImVec4(1.00f, 0.35f, 0.30f, 1);
    }
}

static void DrawHookLine(const HookDef &h) {
    ImGui::TextColored(HookColor(h.state), "[%s]", HookStateText(h.state));
    ImGui::SameLine();
    if (h.cls[0]) ImGui::TextWrapped("%s%s%s::%s", h.ns, h.ns[0] ? "." : "", h.cls, h.method);
    else ImGui::TextWrapped("%s", h.method);
    if (h.rva) ImGui::TextDisabled("    RVA 0x%lx na libil2cpp.so", (unsigned long) h.rva);
    if (!h.detail.empty()) ImGui::TextDisabled("    %s", h.detail.c_str());
}

static void DrawModsTab() {
    auto &e = Engine();
    ImGui::Spacing();
    const int ph = e.phase;
    if (ph == 1) ImGui::TextColored(ImVec4(1, 0.65f, 0, 1), "BNM: aguardando o jogo iniciar o IL2CPP...");
    else if (ph == 3) ImGui::TextColored(ImVec4(1, 0.35f, 0.3f, 1), "BNM falhou: %s", e.error.c_str());
    for (auto &m: e.mods) {   // registro opcional Mod(...)
        ImGui::PushID(&m);
        ImGui::SeparatorText(m.name.c_str());
        if (m.enabled) ImGui::Checkbox("Ativar", m.enabled);
        for (auto &s: m.intSliders) ImGui::SliderInt(s.label, s.value, s.lo, s.hi);
        for (auto &s: m.floatSliders) ImGui::SliderFloat(s.label, s.value, s.lo, s.hi);
        if (m.onDraw) m.onDraw();
        {
            std::lock_guard<std::mutex> lk(e.mu);
            for (auto &h: m.hooks) DrawHookLine(h);
        }
        ImGui::PopID();
    }
    DrawMods();   // MenuUI.h: os seus controles
    {
        std::lock_guard<std::mutex> lk(e.mu);
        if (!e.adhoc.empty()) {
            ImGui::SeparatorText("Hooks");
            for (auto &h: e.adhoc) DrawHookLine(h);
        }
    }
}

static void DrawBnmTab() {
    auto &e = Engine();
    std::lock_guard<std::mutex> lk(e.mu);
    ImGui::Spacing();
    const int ph = e.phase;
    ImGui::Text("BNM:");
    ImGui::SameLine();
    if (ph == 2) ImGui::TextColored(ImVec4(0.2f, 0.85f, 0.35f, 1), "pronto (%s)", e.hookedLoad ? "carga com hook" : "carga sem hook");
    else if (ph == 3) ImGui::TextColored(ImVec4(1, 0.35f, 0.3f, 1), "falhou");
    else ImGui::TextColored(ImVec4(1, 0.65f, 0, 1), "aguardando IL2CPP");
    ImGui::Text("ShadowHook:");
    ImGui::SameLine();
    if (e.shadowHookOk) ImGui::TextColored(ImVec4(0.2f, 0.85f, 0.35f, 1), "ativo: hooks funcionam");
    else ImGui::TextColored(ImVec4(1, 0.65f, 0, 1), "indisponivel: hooks desligados, mas BNM le e chama metodos");
    ImGui::Text("Toque: %s", g_InputHookStub ? "hook nativo (libinput)" : "via Java (TouchBridge)");
    ImGui::Text("Jogo: %s | Unity (config): %s", GAME_NAME, GAME_UNITY_VERSION);
    if (!e.error.empty()) ImGui::TextColored(ImVec4(1, 0.35f, 0.3f, 1), "%s", e.error.c_str());
    ImGui::SeparatorText("Autoteste do BNM");
    if (ph != 2) { ImGui::TextDisabled("(roda quando o BNM ficar pronto)"); return; }
    ImGui::Text("Resultado: %s", e.selfTest.c_str());
    ImGui::Text("Application.productName: %s", e.productName.c_str());
    ImGui::Text("Application.version: %s", e.version.c_str());
    ImGui::Text("Application.unityVersion: %s", e.unityVersion.c_str());
    ImGui::TextWrapped("'resolvido' = o BNM achou a classe e o metodo (o autoteste nao executa nada do jogo).");
}
//======================================================================================================================
