//
// Hacks.h - cola entre o framework (ModApi.h) e os seus arquivos (Mods.h, MenuUI.h). NAO EDITE.
//======================================================================================================================
#pragma once
//======================================================================================================================
#include <ModApi.h>
#include <Mods.h>
//======================================================================================================================
// Chamado pelo JNI_OnLoad: roda o seu ModsInit() e inicia o BNM (com ou sem ShadowHook).
static void ModInit(bool shadowHookOk) {
    ModsInit();
    StartBnm(shadowHookOk);
}
//======================================================================================================================
