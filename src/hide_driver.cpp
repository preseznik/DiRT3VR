#include "hide_driver.h"
#include <windows.h>
#include <MinHook.h>
#include <atomic>
#include <mutex>

namespace dirt3vr::hidedriver {
namespace {
using ShowFn=void (__thiscall*)(void*,uint8_t*);
ShowFn show{};
uintptr_t base{};
void (*logger)(const char*,...){};
std::atomic<bool> reported{},failed{};
void __fastcall Show(void* drivers,void*,uint8_t* camera) {
    if(!failed.load()) {
        __try { if(Hide(base,camera) && !reported.exchange(true)) logger("Hide driver: hidden in the cockpit view"); }
        __except(EXCEPTION_EXECUTE_HANDLER) { if(!failed.exchange(true)) logger("Hide driver stopped: the camera could not be read; the driver is shown"); }
    }
    show(drivers,camera);
}
}
bool Requested() {
    wchar_t value[8]{};
    return GetEnvironmentVariableW(L"DIRT3VR_HIDE_DRIVER",value,8)==1 && value[0]==L'1';
}
bool Install(void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[&] {
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        if(!SitesMatch(image)) { log("Hide driver refused: camera instructions differ; the driver is shown"); return; }
        auto status=MH_Initialize();
        if(status!=MH_OK && status!=MH_ERROR_ALREADY_INITIALIZED) { log("Hide driver refused: MinHook initialization failed (%s)",MH_StatusToString(status)); return; }
        base=reinterpret_cast<uintptr_t>(image); logger=log;
        status=MH_CreateHook(image+showRva,reinterpret_cast<void*>(Show),reinterpret_cast<void**>(&show));
        if(status==MH_OK) { status=MH_EnableHook(image+showRva); if(status!=MH_OK) MH_RemoveHook(image+showRva); }
        if(status!=MH_OK) { log("Hide driver refused: hook failed (%s); the driver is shown",MH_StatusToString(status)); return; }
        installed=true;
        log("Hide driver: the cockpit view is drawn without the driver");
    });
    return installed;
}
}
