# IMGUI + ShadowHook + ByNameModding (offline)

Projeto Android que junta o **Android IMGUI Surface Mod Menu Template** com as bibliotecas de
hooking da pasta **ModMenu**. O resultado é uma `libimgui.so` + algumas classes smali que você
injeta em outro app (jogo Unity/IL2CPP) para desenhar um menu IMGUI e alterar o jogo offline.

As pastas originais (`ModMenu` e `android_imgui_surface_mod_menu_template`) não foram alteradas.

## O que tem dentro

| Biblioteca | Origem | Onde está | Para que serve |
|---|---|---|---|
| Dear ImGui + backends Android/OpenGL3 | template IMGUI | `app/src/main/cpp/misc/imgui` | o menu na tela |
| ShadowHook 1.0.10 | .so do AAR `com.bytedance.android:shadowhook:1.0.10` (a do template ModMenu, que inicia no MuMu Player); header da 2.0.1, compatível nas funções usadas; empacotado via `jniLibs`; a 2.0.1 fica em `UnityModTemplate/tools/shadowhook_2.0.1_backup` | `app/src/main/cpp/third_party/shadowhook` | inline hook (usado pelo BNM e pelo hook de toque) |
| ByNameModding (BNM) | pasta `ModMenu/app/src/main/jni/ByNameModding` | `app/src/main/cpp/third_party/ByNameModding` | achar classes/métodos/campos do IL2CPP pelo nome e hookar |
| KittyMemory (sem Keystone) | pasta `ModMenu/app/src/main/jni/KittyMemory` | `app/src/main/cpp/third_party/KittyMemory` | patch de bytes por offset |
| xDL, json, Obfuscate | template IMGUI | `app/src/main/cpp/misc` | utilitários |

Tudo é ligado no `app/src/main/cpp/CMakeLists.txt` (alvos `BNM`, `KittyMemory` e `imgui`).
O Dobby e o AdMob do template foram removidos (não eram usados / o projeto é offline).

## Onde mexer

- `app/src/main/cpp/includes/Hacks.h`: **seus mods**. `InstallGameHooks()` roda quando o IL2CPP
  está pronto. Tem 3 exemplos: hook por nome com BNM (`DataManager.get_Jewel`, vindo do Main.cpp
  do ModMenu), hook por offset com ShadowHook e patch de bytes com KittyMemory.
- `DrawHacksTab()` no mesmo arquivo: os botões da aba **Hacks** do menu.
- `app/src/main/cpp/Muffin.cpp`: `JNI_OnLoad` (ordem: ShadowHook → BNM → hook de toque).
- `app/src/main/cpp/third_party/ByNameModding/include/BNM/UserSettings/GlobalSettings.hpp`:
  confira o `UNITY_VER` do jogo alvo (ex.: `222` = Unity 2022.2/2022.3) e que os hooks do BNM usam
  `shadowhook_hook_func_addr`.

## Compilar

1. Abra esta pasta no Android Studio (NDK + CMake 3.22.1 instalados).
2. `Build > Build APK(s)` (ou `gradlew assembleDebug`).
3. ABIs: `armeabi-v7a` e `arm64-v8a` (as suportadas pelo ShadowHook).
4. Toolchain testada: Gradle 9.3.1, AGP 8.11.1, compileSdk 36, NDK 28.2.13676358, CMake 3.31.6,
   JDK 25 do Android Studio (`JAVA_HOME=C:\Program Files\Android\Android Studio\jbr`).
   - ShadowHook 1.0.10 em modo UNIQUE: a 2.0.1 falhava no init com errno 12 (INIT_LINKER) na tradução ARM do MuMu.
     Em emulador com tradução ARM (native bridge) o hook de `libinput` é pulado e o toque vem do Java (TouchBridge).
   - Não chame `System.loadLibrary("shadowhook")` no Java: o `JNI_OnLoad` da ShadowHook procura a classe
     `com.bytedance.shadowhook.ShadowHook`, que o jogo não tem. A `libimgui.so` já carrega ela como dependência nativa.
   - O Prefab foi desligado porque o Prefab CLI falha no JDK 25 (aviso "restricted method" tratado como erro).

## Injetar em outro app

1. Compile e descompile o APK gerado (APKTool / APK Tool GUI).
2. Copie do APK gerado:
   - `lib/<abi>/libimgui.so` **e** `lib/<abi>/libshadowhook.so` → `lib/<abi>/` do app alvo
     (use só as ABIs que o jogo tem).
   - a pasta smali `org/muffin/imgui/muffin/` → smali do app alvo.
   - o StringFog está ligado (strings do pacote `org.muffin.imgui.muffin` são criptografadas), então copie
     também `org/muffin/imgui/StringFog.smali` e a pasta `com/github/megatronking/stringfog/`.
     (Se desligar o StringFog — `enable false` no `app/build.gradle` — só a pasta `muffin/` basta.)
3. No `AndroidManifest.xml` do app alvo:
   ```xml
   <uses-permission android:name="android.permission.SYSTEM_ALERT_WINDOW"/>
   <service android:name="org.muffin.imgui.muffin.MuffinService"
       android:enabled="true" android:exported="false" android:stopWithTask="true" />
   ```
4. No `onCreate` da activity principal (ex.: `UnityPlayerActivity`), depois do `invoke-super`:
   ```smali
   invoke-static {p0}, Lorg/muffin/imgui/muffin/Muffin;->start(Landroid/content/Context;)V
   ```
   (o nome exato do método está em `Muffin.java`.)
5. Recompile, assine e teste. Os logs saem com a tag `MUFFIN` no `adb logcat`.
