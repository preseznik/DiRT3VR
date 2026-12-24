#include "hide_driver.h"
#include <windows.h>
#include <MinHook.h>
#include <mutex>

namespace dirt3vr::hidedriver {
namespace {
using ShowFn=void (__thiscall*)(void*,uint8_t*);
using DrawFn=void (__thiscall*)(void*,uint32_t,uint32_t,uint32_t);
ShowFn show{};
DrawFn draw{};
uintptr_t base{};
Options options;
Hidden hidden;
void (*logger)(const char*,...){};
std::atomic<bool> reportedCoDriver{},reported[PartCount]{},failed{};
void __fastcall Show(void* drivers,void*,uint8_t* camera) {
    show(drivers,camera);
    if(failed.load()) return;
    __try {
        if(Choose(base,static_cast<uint8_t*>(drivers),camera,options,hidden) && !reportedCoDriver.exchange(true)) logger("Hide driver: this car has a co-driver");
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        for(auto& part:hidden.parts) part=0;
        if(!failed.exchange(true)) logger("Hide driver stopped: the cockpit's people could not be read; everyone is shown");
    }
}
void __fastcall Draw(void* model,void*,uint32_t a,uint32_t b,uint32_t pass) {
    const int part=Left(hidden,model);
    if(part==PartCount) { draw(model,a,b,pass); return; }
    static constexpr const char* names[]{"driver","co-driver","pace notes"};
    if(!reported[part].exchange(true)) logger("Hide driver: left the %s out of the cockpit view",names[part]);
}
bool Set(const wchar_t* name) {
    wchar_t value[8]{};
    return GetEnvironmentVariableW(name,value,8)==1 && value[0]==L'1';
}
}
bool Requested(Options& result) {
    const Options asked{Set(L"DIRT3VR_HIDE_DRIVER"),Set(L"DIRT3VR_HIDE_CODRIVER")};
    if(!asked.driver && !asked.coDriver) return false;
    result=asked; return true;
}
bool Install(const Options& requested,void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[&] {
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        if(!SitesMatch(image)) { log("Hide driver refused: camera or drawing instructions differ; everyone is shown"); return; }
        auto status=MH_Initialize();
        if(status!=MH_OK && status!=MH_ERROR_ALREADY_INITIALIZED) { log("Hide driver refused: MinHook initialization failed (%s)",MH_StatusToString(status)); return; }
        base=reinterpret_cast<uintptr_t>(image); options=requested; logger=log;
        const struct { uint8_t* target; void* hook; void** original; } hooks[]{
            {image+drawRva,reinterpret_cast<void*>(Draw),reinterpret_cast<void**>(&draw)},
            {image+showRva,reinterpret_cast<void*>(Show),reinterpret_cast<void**>(&show)}};
        for(size_t i=0;i<2;++i) {
            status=MH_CreateHook(hooks[i].target,hooks[i].hook,hooks[i].original);
            if(status==MH_OK) { status=MH_EnableHook(hooks[i].target); if(status!=MH_OK) MH_RemoveHook(hooks[i].target); }
            if(status!=MH_OK) {
                for(size_t j=0;j<i;++j) { MH_DisableHook(hooks[j].target); MH_RemoveHook(hooks[j].target); }
                log("Hide driver refused: hook failed (%s); everyone is shown",MH_StatusToString(status)); return;
            }
        }
        installed=true;
        log("Hide driver: asked to hide %s in the cockpit view",options.driver && options.coDriver ? "the driver and the co-driver" : options.driver ? "the driver" : "the co-driver");
    });
    return installed;
}
}
