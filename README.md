# Nightworks

[Português](README.pt-BR.md) · English

**A Windows desktop app that turns a Unity IL2CPP Android game into a game with your own in-game mod menu, and gives you the tools to figure out what to hook.** It automates the tedious pipeline (unpack the APK, measure the game, inject a [Dear ImGui](https://github.com/ocornut/imgui) menu with [ByNameModding (BNM)](https://github.com/ByNameModding/BNM-Android) and [ShadowHook](https://github.com/bytedance/android-inline-hook), rebuild, sign, install) and adds a code explorer for the IL2CPP dump, so you spend your time writing mods instead of fighting tooling.

![Explore: types, fields and offsets](docs/screenshots/explore-fields.png)

> All screenshots use a **fictional demo game** generated for this repository. No real game content is shown.

## What it does

| Tab | What you get |
|---|---|
| **Workflow** | Pick an APK/XAPK → *Prepare game* (unpacks it, detects package, Unity version, ABIs, `global-metadata.dat` version, and looks for anti-tamper) → *Install on device* (builds the menu `.so`, injects it, signs and installs with `adb`). *⚡ Update mods* rebuilds only the native library in seconds. *Game updated* swaps in a new APK in place and regenerates the dump, keeping your `Mods.h` / `MenuUI.h`. |
| **Dump** | Runs [Il2CppDumper](https://github.com/Perfare/Il2CppDumper) and lets you search classes, methods and fields of `dump.cs`, with syntax highlighting. |
| **Explore** | Classifies the (often thousands of) classes by purpose (UI, battle, network, data…) using their *names*; one tab per class; members with RVA/offsets; **click a type name to open it, expand a field into its sub-fields with offsets already summed** (like dnSpy); **who uses a type**; generates a **log hook** for any method. |
| **Environment** | Checks the machine (JDK, Android SDK/NDK, CMake, adb) and sets up a portable environment inside the app folder if something is missing (~1.3 GB download, SHA-256 checked). |

It also has a **log pane** (pause, clear, filter by text and level, auto-scroll, copy, save) that shows the game's live logcat, plus light/dark themes and Portuguese/English UI.

### Explore the dump

Open a class, expand struct fields in place (offsets are added up for you), and click any type to jump to it:

![Explore fields](docs/screenshots/explore-fields.png)

Generate a ready-to-paste hook that logs a method's arguments and result and then calls the original:

![Log hook](docs/screenshots/explore-hook.png)

Find where a type is used (field, parameter, return, inheritance):

![Usages](docs/screenshots/explore-usages.png)

### Workflow and live log

![Workflow with log toolbar](docs/screenshots/workflow-log.png)

Light theme, with the game info the tool measured:

![Workflow, light theme](docs/screenshots/workflow-light.png)

## How a mod is written

You only touch two files of the generated project (`<Game>_Menu/app/src/main/cpp/includes/`):

- `Mods.h`: your logic (hooks via BNM `HookMethod`, field reads/writes, ...).
- `MenuUI.h`: the look of the ImGui menu.

Click **⚡ Update mods** after saving: only the `.so` is rebuilt and swapped into the APK.

## Requirements

- Windows 10/11 x64. The released exe is self-contained (no .NET install needed).
- An Android device or emulator reachable by `adb` for installing.
- The app downloads what is missing on first run (apktool, baksmali, APKEditor, Il2CppDumper, JDK 21, Android SDK/NDK/CMake) **into its own folder**, after you accept the Android SDK terms. First Gradle build needs internet too.
- Keep the folder path short (≈70 characters; not under `Program Files`): the NDK has very long paths.

## Build from source

Requires the [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release                 # compile
powershell -File Publicar.ps1           # self-contained single-file exe -> dist\Nightworks.exe
dotnet run --project Tests -c Release   # isolated checks (no game needed)
```

When run from a clone, the app uses the repository root as its working root (`template/` is versioned; `tools/`, `env/`, `work/` are created there and git-ignored).

### Layout

| Path | Contents |
|---|---|
| `UI/` | WPF windows and pages ([ModernWpfUI](https://github.com/Kinnara/ModernWpf)). |
| `Core/` | Logic: `Workflow`, `Injector`, `NewProject`, `Il2CppDump`, `EnvSetup`, `GameUpdate`, `LogBuffer`, … |
| `Core/Explorer/` | dump parser, classifier (JSON rules), usages, hook generator. |
| `Tests/` | console test runner (`dotnet run --project Tests -c Release -- <mode>`). |
| `template/` | the Android project (ImGui + BNM + ShadowHook) copied per game. |
| `docs/screenshots/` | README images. |

Test-only flags of the exe: `--light/--dark`, `--lang pt|en`, `--page flow|dump|explore|env`, `--snap <png>`, `--readme <prefix>` (the screenshots above, from a demo project), `--sem-setup`. They never save the settings.

## Scope and caveats

- Targets **Unity IL2CPP on Android** (arm64-v8a / armeabi-v7a). Mono games are not supported.
- The tool **reports** anti-tamper protections it finds (e.g. PairIP, NetmarbleS); it does **not** bypass them.
- `Core/Explorer/regras.legends.json` is a game-specific rule set tuned on one title; every other game uses the generic rules (about two thirds of classes classified; refine per game with the *AI profile* / *Import AI rules* buttons).
- Not verified in this repository's public tests: a fresh-PC setup on every Windows version, and every Unity version. Treat the first run on a new machine as a test.
- Use it only on software you own or are allowed to modify.

## License

[MIT](LICENSE). Bundled third-party code in `template/` keeps its own licenses: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). The Android template derives from the Laughing Muffin ImGui template (MIT, `template/license.txt`).
