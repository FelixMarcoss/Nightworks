//======================================================================================================================
// Mods.h - SEUS MODS (BNM + ShadowHook). Os controles do menu ficam em MenuUI.h.
//
// Receita:  1) aba Dump: ache a classe e o metodo   2) copie namespace, classe e metodo
//           3) no exemplo abaixo, troque ExemploClasse / PegarNumero... pelos nomes reais   4) salve e clique em Atualizar mods
//
// Cada hook tem 2 partes:   old_X = ponteiro para o metodo ORIGINAL do jogo (o BNM preenche)
//                           new_X = a SUA funcao, que roda no lugar dele
// Assinatura: metodo de instancia => (void *self, parametros...);  estatico => (parametros...).
// Com o mod desligado, devolva sempre o original: return old_X(...).
// Para escrever no log:  print("dano=%d vida=%f", dano, vida);   (aparece em "Log ao vivo")
// Em metodo chamado todo frame:  print_cada(1000, "vida=%f", vida);   (no maximo 1 vez por segundo)
//
// HookMethod(rotulo, metodo, new_X, old_X) = BasicHook do BNM (hook inline via ShadowHook) + diagnostico no log (e no menu, se o MenuUI.h chamar DrawModsTab()):
//   [HOOK OK] instalado | [RESOLVIDO] achado, mas sem motor de hook (emulador x86) | [METODO?] nome errado ou removido
//   pelo stripping | [FALHOU] o ShadowHook recusou. Sem diagnostico:  BasicHook(metodo, new_X, old_X);
//======================================================================================================================
#pragma once
//======================================================================================================================
#include <ModApi.h>

/*  ----- EXEMPLOS: tire os marcadores de comentario, renomeie para o seu jogo e ligue os controles em MenuUI.h -----

// ===== 1. ESTADO: variaveis que o menu liga/desliga =====
bool ligar_exemplo_1 = false;
int  valor_exemplo_2 = 100;

// ===== 2. HOOKS =====

// EXEMPLO 1 - trocar um valor devolvido (metodo de instancia, retorna int)
//   no jogo:  int ExemploClasse.PegarNumero()
int (*old_PegarNumero)(void *self);
int new_PegarNumero(void *self) {
    if (self && ligar_exemplo_1) return valor_exemplo_2;   // devolve o SEU numero
    return old_PegarNumero(self);                          // senao, o original
}

// EXEMPLO 2 - bloquear uma acao (metodo void com parametro)
//   no jogo:  void ExemploClasse.FazerAlgo(int quantidade)
void (*old_FazerAlgo)(void *self, int quantidade);
void new_FazerAlgo(void *self, int quantidade) {
    if (ligar_exemplo_1) return;                           // nao chama o original: a acao nao acontece
    old_FazerAlgo(self, quantidade);
}

// EXEMPLO 3 - metodo estatico (sem self)
//   no jogo:  static bool ExemploClasse.EstaAtivo()
bool (*old_EstaAtivo)();
bool new_EstaAtivo() { return true; }                      // sempre "sim"

// ===== 3. INSTALACAO: acha cada metodo PELO NOME e instala o hook =====
static void ModsOnBnmLoaded() {
    using namespace BNM;
    Class classe("", "ExemploClasse");                     // (namespace, nome da classe); "" = sem namespace
    HookMethod("ExemploClasse.PegarNumero", classe.GetMethod("PegarNumero"),  new_PegarNumero, old_PegarNumero);
    HookMethod("ExemploClasse.FazerAlgo",   classe.GetMethod("FazerAlgo", 1), new_FazerAlgo,   old_FazerAlgo);   // 1 = n. de parametros
    HookMethod("ExemploClasse.EstaAtivo",   classe.GetMethod("EstaAtivo"),    new_EstaAtivo,   old_EstaAtivo);
}
*/

//======================================================================================================================
// SEUS MODS AQUI  (apague este bloco se descomentar os exemplos acima: so pode haver um ModsOnBnmLoaded)
//======================================================================================================================
static void ModsOnBnmLoaded() {
}

static void ModsInit() {}      // roda antes do BNM carregar (raro precisar)
static void ModsOnFrame() {}   // todo frame, mesmo com o menu fechado (ex.: ESP com DrawUtils.h)
//======================================================================================================================
