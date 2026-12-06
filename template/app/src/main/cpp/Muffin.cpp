//
// Created by Laughing Muffin on 18.09.2023
// Integrado com ByNameModding + ShadowHook + KittyMemory (bibliotecas da pasta ModMenu)
//
//======================================================================================================================
#include <Globals.h>
#include <Natives.h>   // inclui Menu.h -> Hacks.h
#include <Hooks.h>
#include <shadowhook.h>
#include <sys/system_properties.h>
#include <cstring>
//======================================================================================================================
JNIEXPORT jint JNICALL JNI_OnLoad(JavaVM *vm, void *reserved) {

    if (vm->GetEnv(reinterpret_cast<void **>(&global_env), JNI_VERSION_1_6) != JNI_OK) {
        return -1;
    }

    if (registerNativeFunctions(global_env) != 0) {
        return -1;
    }

    // 1) ShadowHook primeiro: o BNM e o hook de toque do IMGUI dependem dele.
    //    Versao 1.0.10 em modo UNIQUE (a do template ModMenu que funciona no MuMu Player). A 2.0.1 falhava no
    //    init com errno 12 (INIT_LINKER) sob a traducao ARM do MuMu (ro.dalvik.vm.native.bridge = libnb.so).
    //    UNIQUE = um hook por endereco; os hooks do template (toque, il2cpp_init do BNM, mods) nao dividem endereco.
    //    Se o init falhar mesmo assim, NAO derrubamos o app: menu e toque via Java seguem, so os hooks ficam OFF.
    const int shadowHookResult = shadowhook_init(SHADOWHOOK_MODE_UNIQUE, false);
    const bool shadowHookOk = (shadowHookResult == 0);
    if (!shadowHookOk) {
        Error_Log("ShadowHook init falhou: %d (%s). Menu, toque (via Java) e BNM (sem hook) continuam; so os hooks ficam OFF.",
                  shadowHookResult, shadowhook_to_errmsg(shadowHookResult));
    }

    // 2) Mods + ByNameModding: registra os mods (Mods.h) e inicia o BNM. Com ShadowHook o BNM carrega cedo
    //    (hook no il2cpp_init); sem ele espera o IL2CPP iniciar e carrega sem hook (so leitura/chamadas).
    ModInit(shadowHookOk);

    // Sob traducao ARM (native bridge: MuMu, LDPlayer...), a libinput.so que o codigo arm64 enxerga e a copia
    // traduzida; o sistema entrega o toque pela libinput x86 nativa, entao o hook nunca dispararia e o Java
    // (que para de enviar quando ha hook) deixaria o menu sem toque. Nesses casos o toque fica no TouchBridge.
    char nativeBridge[PROP_VALUE_MAX] = {0};
    __system_property_get("ro.dalvik.vm.native.bridge", nativeBridge);
    const bool translatedArm = nativeBridge[0] != '\0' && strcmp(nativeBridge, "0") != 0;
    if (translatedArm) Info_Log("Native bridge '%s' (ARM traduzido): hook de libinput desligado, toque via Java.", nativeBridge);

    if (shadowHookOk && !translatedArm) {
        // 3) Hook de toque para o IMGUI (do template original)
        Debug_Log("| 1 | dl_open libinput");
        void *g_Input = xdl_open(OBFUSCATE("libinput.so"), 0);
        if (g_Input) {
            void *inputSymbolPointer = (void *) xdl_sym(g_Input, OBFUSCATE(
                    "_ZN7android13InputConsumer21initializeMotionEventEPNS_11MotionEventEPKNS_12InputMessageE"),
                                                        nullptr);
            if (inputSymbolPointer) {
                // Unico hook neste endereco (modo UNIQUE do shadowhook_init acima).
                g_InputHookStub = shadowhook_hook_func_addr(
                        inputSymbolPointer,
                        reinterpret_cast<void *>(hook_Input),
                        reinterpret_cast<void **>(&orig_Input));
                if (!g_InputHookStub) {
                    const int hookError = shadowhook_get_errno();
                    Error_Log("Input hook failed: %d (%s)", hookError,
                              shadowhook_to_errmsg(hookError));
                }
            } else {
                Warning_Log("Simbolo InputConsumer::initializeMotionEvent nao existe nesta versao do Android.");
            }
            xdl_close(g_Input);
        } else {
            Warning_Log("libinput.so nao abriu.");
        }
    }
    // Sem hook de libinput o toque vem do Java (TouchBridge), que e quem manda eventos ao ImGui.
    Info_Log("Toque: %s", g_InputHookStub ? "hook nativo (libinput)" : "via Java (TouchBridge)");

    // setup path once
    setupConfigFile();

    return JNI_VERSION_1_6;
}
//======================================================================================================================
