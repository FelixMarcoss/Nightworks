cmake_minimum_required(VERSION 3.22.1)

project("imgui")

# ======================================================================================================================
# ShadowHook 1.0.10 (.so do AAR com.bytedance.android:shadowhook:1.0.10 em third_party/shadowhook/libs).
# O header em include/ e o da 2.0.1: as funcoes que o template usa (init, hook_func_addr, unhook, get_errno,
# to_errmsg) tem a mesma assinatura na 1.0.10. Funcao que so existe na 2.x da erro de LINK (undefined symbol).
# Nao usamos Prefab: o Prefab CLI falha quando o Gradle roda no JDK 25 do Android Studio.
# ======================================================================================================================
set(SHADOWHOOK_DIR ${CMAKE_CURRENT_SOURCE_DIR}/third_party/shadowhook)
add_library(shadowhook::shadowhook SHARED IMPORTED)
set_target_properties(shadowhook::shadowhook PROPERTIES
        IMPORTED_LOCATION ${SHADOWHOOK_DIR}/libs/${ANDROID_ABI}/libshadowhook.so
        INTERFACE_INCLUDE_DIRECTORIES ${SHADOWHOOK_DIR}/include)

# ======================================================================================================================
# ByNameModding (copiado da pasta ModMenu/app/src/main/jni/ByNameModding)
# Os alvos de biblioteca sao declarados ANTES das flags globais do template (-fno-rtti etc.),
# para que BNM e KittyMemory compilem com as flags padrao do NDK.
# ======================================================================================================================
set(BNM_DIR ${CMAKE_CURRENT_SOURCE_DIR}/third_party/ByNameModding)
file(GLOB BNM_SOURCES CONFIGURE_DEPENDS ${BNM_DIR}/src/*.cpp)
add_library(BNM STATIC ${BNM_SOURCES})
target_compile_features(BNM PUBLIC cxx_std_20)
target_compile_options(BNM PRIVATE -w -fexceptions -fvisibility=hidden)
target_include_directories(BNM
        PUBLIC
        ${BNM_DIR}/include
        ${BNM_DIR}/external
        ${BNM_DIR}/external/include
        ${BNM_DIR}/external/utf8
        PRIVATE
        ${BNM_DIR}/src/private)
target_link_libraries(BNM PUBLIC shadowhook::shadowhook log)

# ======================================================================================================================
# KittyMemory (copiado da pasta ModMenu/app/src/main/jni/KittyMemory) - patches de memoria por offset/hex
# Compilado sem Keystone (kNO_KEYSTONE): use MemoryPatch::createWithHex / createWithBytes.
# ======================================================================================================================
set(KITTY_DIR ${CMAKE_CURRENT_SOURCE_DIR}/third_party/KittyMemory)
file(GLOB KITTY_SOURCES CONFIGURE_DEPENDS ${KITTY_DIR}/*.cpp)
add_library(KittyMemory STATIC ${KITTY_SOURCES})
target_compile_features(KittyMemory PUBLIC cxx_std_17)
target_compile_options(KittyMemory PRIVATE -w)
target_compile_definitions(KittyMemory PUBLIC kNO_KEYSTONE)
target_include_directories(KittyMemory PUBLIC ${KITTY_DIR})
target_link_libraries(KittyMemory PUBLIC log)

# ======================================================================================================================
# Menu IMGUI (template Android IMGUI Surface)
# ======================================================================================================================
set(CMAKE_CXX_STANDARD 20)

set(LINKER_FLAGS "-ffixed-x18 -Wl,--hash-style=both")
set(C_FLAGS "-Werror=format -fdata-sections -ffunction-sections -std=c2x -Wno-error=format-security -w -fno-rtti -fpermissive")
set(CXX_FLAGS "${CXX_FLAGS} -Wno-error=format-security -ffunction-sections -fdata-sections -w -Werror -s -std=c++20 -Wno-error=c++20-narrowing -fms-extensions -fno-rtti -fpermissive")

set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} ${C_FLAGS} -O0")
set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} ${C_FLAGS} ${CXX_FLAGS} -O0")

set(CMAKE_SHARED_LINKER_FLAGS "${CMAKE_SHARED_LINKER_FLAGS} ${LINKER_FLAGS}")
set(CMAKE_MODULE_LINKER_FLAGS "${CMAKE_MODULE_LINKER_FLAGS} ${LINKER_FLAGS}")

include_directories(${CMAKE_CURRENT_SOURCE_DIR}/includes
        ${CMAKE_CURRENT_SOURCE_DIR}/misc
        ${CMAKE_CURRENT_SOURCE_DIR}/misc/json
        ${CMAKE_CURRENT_SOURCE_DIR}/misc/imgui
        ${CMAKE_CURRENT_SOURCE_DIR}/misc/xdl
        ${CMAKE_CURRENT_SOURCE_DIR}/misc/imgui/backends
        )

add_library(imgui SHARED
        Muffin.cpp
        misc/imgui/imgui.cpp
        misc/imgui/imgui_draw.cpp
        misc/imgui/imgui_tables.cpp
        misc/imgui/imgui_widgets.cpp
        misc/imgui/backends/imgui_impl_android.cpp
        misc/imgui/backends/imgui_impl_opengl3.cpp
        misc/xdl/xdl.c
        misc/xdl/xdl_iterate.c
        misc/xdl/xdl_linker.c
        misc/xdl/xdl_lzma.c
        misc/xdl/xdl_util.c
        )

target_link_libraries(imgui android EGL GLESv3 log BNM KittyMemory shadowhook::shadowhook)
