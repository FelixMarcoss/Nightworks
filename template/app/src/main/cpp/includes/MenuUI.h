//
// MenuUI.h - APARENCIA DO MENU (ImGui). Edite a vontade: titulo, abas, botoes, sliders, textos, cores.
// Os mods (BNM) ficam em Mods.h; aqui voce so desenha os controles que ligam as variaveis deles.
//
// Receita rapida (cole dentro de DrawMods(), na aba "Mods"):
//   ImGui::Checkbox("Ligar exemplo 1", &ligar_exemplo_1);                 // liga/desliga uma variavel bool (de Mods.h)
//   ImGui::SliderInt("Valor", &valor_exemplo_2, 0, 9999);                 // slider de int   (SliderFloat para float)
//   if (ImGui::Button("Meu botao", ImVec2(0, 60))) { /* acao */ }         // botao (largura 0 = automatica)
//   ImGui::SeparatorText("Secao");                                        // titulo de secao
//   ImGui::TextColored(ImVec4(0, 1, 0, 1), "texto verde");                // texto colorido (R,G,B,A de 0 a 1)
//   ImGui::SameLine();                                                    // proximo item na mesma linha
// Para uma aba nova: copie o bloco "Extras" em DrawColumnsDrivenMenu() e crie a sua funcao DrawMinhaAba().
//======================================================================================================================
#pragma once
//======================================================================================================================
#include <Globals.h>
//======================================================================================================================
// Titulo da janela do menu (padrao: "<Jogo> - Mod Menu", vindo do GameConfig.h)
#define MENU_TITLE GAME_MENU_TITLE
// #define MENU_TITLE "Meu Menu v1"

//======================================================================================================================
// Aba "Mods": os SEUS controles
//======================================================================================================================
static void DrawMods() {
    // Exemplo (as variaveis vem do exemplo de Mods.h: descomente os dois):
    // ImGui::SeparatorText("Exemplo");
    // ImGui::Checkbox("Ligar exemplo 1", &ligar_exemplo_1);
    // ImGui::SliderInt("Valor", &valor_exemplo_2, 0, 9999);
}

//======================================================================================================================
// Aba "Estilo": escolher o tema do ImGui (salvo no aparelho)
//======================================================================================================================
[[maybe_unused]] static void DrawStyleEditor() {
    ImGui::Spacing();
    ImGui::Text(OBFUSCATE("Tema do menu"));
    ImGui::Combo(OBFUSCATE("##Default Style Picker"), &StyleVars.style_selection, style_list,
                 IM_ARRAYSIZE(style_list), 15);
    ImGui::Spacing();
    if (ImGui::Button(OBFUSCATE("Salvar"), ImVec2(170, 50))) {
        SaveStyle(StyleVars);
    }
}

//======================================================================================================================
// Abas do menu. Por padrao so existe a aba "Mods", EM BRANCO: o que aparece nela e so o que voce escrever em DrawMods().
// Para adicionar uma aba: copie um bloco BeginTabItem/EndTabItem. As duas abas abaixo (comentadas) sao opcionais.
//======================================================================================================================
void DrawColumnsDrivenMenu() {
    if (ImGui::BeginTabBar("_tab_bar", ImGuiTabBarFlags_FittingPolicyScroll)) {
        if (ImGui::BeginTabItem("Mods")) {
            DrawMods();                // SEUS controles (a funcao DrawMods() la em cima). Vazia por padrao.
            // DrawModsTab();          // alternativa: o mesmo, mais o estado de cada hook ([HOOK OK], [METODO?]...) e do BNM
            ImGui::EndTabItem();
        }
        // if (ImGui::BeginTabItem("BNM")) {              // diagnostico: BNM, ShadowHook, toque e autoteste
        //     DrawBnmTab();
        //     ImGui::EndTabItem();
        // }
        // if (ImGui::BeginTabItem("Estilo")) {           // escolher o tema do ImGui (salvo no aparelho)
        //     DrawStyleEditor();
        //     ImGui::EndTabItem();
        // }
        // if (ImGui::BeginTabItem("Extras")) {           // exemplo de aba sua
        //     ImGui::Text("Minha aba");
        //     ImGui::EndTabItem();
        // }
        ImGui::EndTabBar();
    }
}
//======================================================================================================================
