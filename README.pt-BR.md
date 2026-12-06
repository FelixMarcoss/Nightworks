# Nightworks

Português · [English](README.md)

**App de Windows que transforma um jogo Unity IL2CPP de Android em um jogo com menu de mods próprio, e dá as ferramentas para descobrir o que hookar.** Ele automatiza o processo chato (desempacotar o APK, medir o jogo, injetar um menu [Dear ImGui](https://github.com/ocornut/imgui) com [ByNameModding (BNM)](https://github.com/ByNameModding/BNM-Android) e [ShadowHook](https://github.com/bytedance/android-inline-hook), recompilar, assinar, instalar) e traz um explorador de código para o dump IL2CPP, para você gastar tempo escrevendo mods e não brigando com ferramentas.

![Explorar: tipos, campos e offsets](docs/screenshots/pt-explore-fields.png)

> Todos os prints usam um **jogo fictício de demonstração** gerado para este repositório. Nenhum conteúdo de jogo real aparece.

## O que faz

| Aba | O que você tem |
|---|---|
| **Fluxo** | Escolha o APK/XAPK → *Preparar jogo* (desempacota, detecta pacote, versão da Unity, ABIs, versão do `global-metadata.dat` e procura anti-tamper) → *Instalar no aparelho* (compila a `.so` do menu, injeta, assina e instala com `adb`). *⚡ Atualizar mods* recompila só a biblioteca nativa em segundos. *Jogo atualizou* troca o APK no mesmo lugar e gera o dump de novo, mantendo seu `Mods.h` / `MenuUI.h`. |
| **Dump** | Roda o [Il2CppDumper](https://github.com/Perfare/Il2CppDumper) e permite buscar classes, métodos e campos do `dump.cs`, com realce de sintaxe. |
| **Explorar** | Separa as (muitas) classes por função (UI, batalha, rede, dados…) pelos **nomes**; uma aba por classe; membros com RVA/offset; **clique no nome de um tipo para abri-lo, expanda um campo em subcampos com os offsets já somados** (como no dnSpy); **quem usa um tipo**; gera um **hook de log** de qualquer método. |
| **Ambiente** | Confere o PC (JDK, Android SDK/NDK, CMake, adb) e monta um ambiente portátil na pasta do app se faltar algo (~1,3 GB de download, conferido por SHA-256). |

Também tem um **painel de log** (pausar, limpar, filtrar por texto e nível, rolar sozinho, copiar, salvar) com o logcat do jogo ao vivo, temas claro/escuro e interface em português/inglês.

![Fluxo com a barra do log](docs/screenshots/pt-workflow-log.png)

Tema claro, com os dados do jogo medidos pela ferramenta:

![Fluxo, tema claro](docs/screenshots/workflow-light.png)

Mais prints (em inglês): [hook de log](docs/screenshots/explore-hook.png) e [quem usa um tipo](docs/screenshots/explore-usages.png).

## Como se escreve um mod

Você só mexe em dois arquivos do projeto gerado (`<Jogo>_Menu/app/src/main/cpp/includes/`):

- `Mods.h`: a lógica (hooks via `HookMethod` do BNM, leitura/escrita de campos, ...).
- `MenuUI.h`: a aparência do menu ImGui.

Depois de salvar, clique em **⚡ Atualizar mods**: só a `.so` é recompilada e trocada no APK.

## Requisitos

- Windows 10/11 x64. O exe publicado é autocontido (não precisa instalar o .NET).
- Um aparelho ou emulador Android acessível pelo `adb` para instalar.
- No primeiro uso o app baixa o que falta (apktool, baksmali, APKEditor, Il2CppDumper, JDK 21, Android SDK/NDK/CMake) **para dentro da própria pasta**, depois de você aceitar os termos do Android SDK. A primeira compilação do Gradle também precisa de internet.
- Mantenha o caminho da pasta curto (≈70 caracteres; fora de `Program Files`): o NDK tem caminhos muito longos.

## Compilar do código-fonte

Requer o [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release                 # compilar
powershell -File Publicar.ps1           # exe autocontido de arquivo único -> dist\Nightworks.exe
dotnet run --project Tests -c Release   # checagens isoladas (sem jogo)
```

Rodando de um clone, o app usa a raiz do repositório como raiz de trabalho (`template/` é versionado; `tools/`, `env/` e `work/` são criados ali e ignorados pelo git).

Opções só para teste do exe: `--light/--dark`, `--lang pt|en`, `--page flow|dump|explore|env`, `--snap <png>`, `--readme <prefixo>` (os prints acima, a partir de um projeto de demonstração), `--sem-setup`. Elas nunca gravam as configurações.

## Escopo e ressalvas

- Mira **Unity IL2CPP no Android**. Jogos Mono não são suportados.
- A ferramenta **informa** as proteções anti-tamper que encontra (ex.: PairIP, NetmarbleS); ela **não** as contorna.
- `Core/Explorer/regras.legends.json` é um conjunto de regras específico, afinado em um título; os demais jogos usam as regras genéricas (cerca de 2/3 das classes classificadas; afine por jogo com *Perfil para IA* / *Importar regras da IA*).
- Não verificado nos testes públicos: setup em PC zerado em todas as versões do Windows e em todas as versões da Unity. Trate a primeira execução em uma máquina nova como um teste.
- Use apenas em software seu ou que você tenha permissão para modificar.

## Licença

[MIT](LICENSE). O código de terceiros embutido em `template/` mantém as próprias licenças: veja [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). O template Android deriva do template ImGui do Laughing Muffin (MIT, `template/license.txt`).
