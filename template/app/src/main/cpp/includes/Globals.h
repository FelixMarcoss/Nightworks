//
// Created by Laughing Muffin on 18.09.2023
//
//======================================================================================================================
#pragma once
//======================================================================================================================
//GENERIC INCLUDES =====================================================================================================
#include <jni.h>
#include <string>
#include <fstream>
//======================================================================================================================
//ANDROID INCLUDES =====================================================================================================
#include <android/log.h>
#include <cstdarg>
#include <chrono>
#include <android/native_window_jni.h>
//======================================================================================================================
//OPENGL INCLUDES ======================================================================================================
#include <EGL/egl.h>
#include <GLES3/gl3.h>
//======================================================================================================================
//MISC INCLUDES ========================================================================================================
#include <Obfuscate.h>
#include <GameConfig.h>
//======================================================================================================================
//IMGUI INCLUDES =======================================================================================================
#include <imgui.h>
#include <imgui_impl_android.h>
#include <imgui_impl_opengl3.h>
//======================================================================================================================
//FONT INCLUDES ========================================================================================================
#include <json.hpp>
//======================================================================================================================
//JSON =================================================================================================================
#include <MyFont.hpp>
//======================================================================================================================
//HOOKERS ==============================================================================================================
#include <xdl.h>
#include <shadowhook.h>
//======================================================================================================================
//DEFINE SOME USEFUL STUFF =============================================================================================
#define LOG_TAG OBFUSCATE("MUFFIN") //logger tag
#define DEBUG_BUILD //used to toggle logging
//======================================================================================================================
//MORE USEFUL STUFF ====================================================================================================
#ifdef DEBUG_BUILD
#define Debug_Log(...) __android_log_print(ANDROID_LOG_DEBUG, LOG_TAG, __VA_ARGS__);
#define Error_Log(...) __android_log_print(ANDROID_LOG_ERROR, LOG_TAG, __VA_ARGS__);
#define Warning_Log(...) __android_log_print(ANDROID_LOG_WARN, LOG_TAG, __VA_ARGS__);
#define Info_Log(...) __android_log_print(ANDROID_LOG_INFO, LOG_TAG, __VA_ARGS__);
#else
#define Debug_Log(...) //__android_log_print(ANDROID_LOG_DEBUG, LOG_TAG, __VA_ARGS__);
#define Error_Log(...) //__android_log_print(ANDROID_LOG_ERROR, LOG_TAG, __VA_ARGS__);
#define Warning_Log(...) //__android_log_print(ANDROID_LOG_WARN, LOG_TAG, __VA_ARGS__);
#define Info_Log(...) //__android_log_print(ANDROID_LOG_INFO, LOG_TAG, __VA_ARGS__);
#endif
//======================================================================================================================
// print("dano=%d", dano);  = mesmo log do Info_Log (aparece em "Log ao vivo"). Estilo printf: os valores entram pelos
// marcadores (%d int/bool, %f float, %lld long long, %p ponteiro, %s texto C). O compilador avisa se o tipo nao combinar.
__attribute__((format(printf, 1, 2)))
static inline void print(const char *fmt, ...) {
#ifdef DEBUG_BUILD
    va_list args;
    va_start(args, fmt);
    __android_log_vprint(ANDROID_LOG_INFO, LOG_TAG, fmt, args);
    va_end(args);
#else
    (void) fmt;
#endif
}
// print_cada(1000, "vida=%f", vida);  = no maximo 1 linha a cada 1000 ms NESTE ponto do codigo. Use em metodos chamados
// todo frame (Update etc.): sem isso o log inunda. Cada linha do codigo tem o seu proprio relogio.
#define print_cada(ms, ...) \
    do { \
        static std::chrono::steady_clock::time_point ultimo_print_{}; \
        const auto agora_print_ = std::chrono::steady_clock::now(); \
        if (agora_print_ - ultimo_print_ >= std::chrono::milliseconds(ms)) { ultimo_print_ = agora_print_; print(__VA_ARGS__); } \
    } while (0)
//======================================================================================================================
#define HOOK_DEF(ret, func, ...) \
  ret (*orig_##func)(__VA_ARGS__); \
  ret hook_##func(__VA_ARGS__)
//======================================================================================================================
//======================================================================================================================
ANativeWindow *g_NativeWindow;
bool g_Initialized = false;
int glWidth = 0, glHeight = 0;
JNIEnv *global_env;
void *g_InputHookStub = nullptr;
//======================================================================================================================
