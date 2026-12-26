#include "start_view.h"
#include "code_patch.h"
#include <MinHook.h>
#include <intrin.h>
#include <atomic>
#include <mutex>
#include <string>

namespace dirt3vr::startview {
namespace {
using NextViewFn=void (__thiscall*)(void* controller,void* carViews);
using SelectedFn=void* (__thiscall*)(void* carViews,bool own);
NextViewFn original{};
SelectedFn selectedView{};
uintptr_t returnAddress{};
void (*logger)(const char*,...){};
std::wstring* file{}; // Leaked: the hook lives for the process.
std::atomic<int> chosen{-1};
SRWLOCK fileLock=SRWLOCK_INIT;

// On a thread pool thread, so that a slow disk never holds up the race. The last writer writes the last choice.
void CALLBACK Save(PTP_CALLBACK_INSTANCE,void*) {
    AcquireSRWLockExclusive(&fileLock);
    const auto name=views[chosen.load()].name;
    const HANDLE output=CreateFileW(file->c_str(),GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
    DWORD written{},error=GetLastError();
    bool saved=false;
    if(output!=INVALID_HANDLE_VALUE) {
        saved=WriteFile(output,name.data(),static_cast<DWORD>(name.size()),&written,nullptr) && written==name.size();
        error=GetLastError();
        CloseHandle(output);
    }
    ReleaseSRWLockExclusive(&fileLock);
    if(!saved) logger("Start view: the chosen view could not be saved (error %lu)",error);
}
int Selected(void* carViews) noexcept {
    __try {
        const auto* view=static_cast<const char*>(selectedView(carViews,true));
        char name[16]{};
        std::memcpy(name,view+nameOffset,sizeof(name)-1);
        return Find(name);
    } __except(EXCEPTION_EXECUTE_HANDLER) { return -1; }
}
void __fastcall NextView(void* controller,void*,void* carViews) {
    const bool button=reinterpret_cast<uintptr_t>(_ReturnAddress())==returnAddress;
    original(controller,carViews);
    if(!button || !carViews) return;
    const int view=Selected(carViews);
    if(view<0 || chosen.exchange(view)==view) return;
    logger("Start view: the player chose %s",views[view].name.data());
    if(!TrySubmitThreadpoolCallback(Save,nullptr,nullptr)) logger("Start view: the chosen view could not be saved");
}
}

int RequestedStart() {
    if(cockpitstart::Requested()) return -1;
    char text[16]{};
    const auto length=GetEnvironmentVariableA("DIRT3VR_START_VIEW",text,sizeof(text));
    return length>0 && length<sizeof(text) ? Find(text) : -1;
}

bool InstallStart(void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[log] {
        const int index=RequestedStart();
        if(index<0) return;
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        const auto base=reinterpret_cast<uintptr_t>(image);
        const auto& view=views[index];
        if(!StartMatches(image,base,view)) { log("Start view refused: DiRT 3's default view differs; the race starts in the chase view"); return; }
        uint8_t push[5]; cockpitstart::Push(base,push,view.rva);
        if(!WriteCodeBytes(image+cockpitstart::defaultRva,push)) { log("Start view refused: the code change could not be completed"); return; }
        installed=true;
        log("Start view: current_camera defaults to %s",view.name.data());
    });
    return installed;
}

bool InstallRecorder(void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[log] {
        wchar_t path[1024]{};
        const auto length=GetEnvironmentVariableW(L"DIRT3VR_VIEW_FILE",path,1024);
        if(length==0 || length>=1024) return;
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        if(!ChangeViewMatches(image)) { log("Start view: Change View's code differs; the chosen view isn't remembered"); return; }
        auto status=MH_Initialize();
        if(status!=MH_OK && status!=MH_ERROR_ALREADY_INITIALIZED) { log("Start view: MinHook initialization failed (%s); the chosen view isn't remembered",MH_StatusToString(status)); return; }
        file=new std::wstring(path,length); logger=log;
        returnAddress=reinterpret_cast<uintptr_t>(image)+changeViewReturnRva;
        selectedView=reinterpret_cast<SelectedFn>(image+selectedRva);
        auto* const target=image+nextViewRva;
        status=MH_CreateHook(target,reinterpret_cast<void*>(NextView),reinterpret_cast<void**>(&original));
        if(status==MH_OK) status=MH_EnableHook(target);
        if(status!=MH_OK) { MH_RemoveHook(target); log("Start view: hook failed (%s); the chosen view isn't remembered",MH_StatusToString(status)); return; }
        installed=true;
        log("Start view: the view chosen with Change View is remembered");
    });
    return installed;
}
}
