#include "cockpit_start.h"
#include "code_patch.h"
#include <mutex>

namespace dirt3vr::cockpitstart {
bool Requested() {
    wchar_t value[8]{};
    return GetEnvironmentVariableW(L"DIRT3VR_START_IN_COCKPIT",value,8)==1 && value[0]==L'1';
}

bool Install(void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{},requested{};
    std::call_once(once,[log] {
        requested=Requested();
        if(!requested) return;
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        const auto base=reinterpret_cast<uintptr_t>(image);
        if(!SitesMatch(image,base)) { log("Cockpit start refused: chase-view instructions differ; races start in the chase view"); return; }
        uint8_t push[5],headCam[5],jump[5],stored[6];
        Push(base,push); Push(base,headCam,headCamRva); Jump(sequence,jump); Stored(base,stored);
        // All or none: put back what was already changed.
        if(!WriteCodeBytes(image+storedRva,stored)) { log("Cockpit start refused: the code change could not be completed"); return; }
        if(!WriteCodeBytes(image+sequence.rva,jump)) {
            WriteCodeBytes(image+storedRva,storedOriginal);
            log("Cockpit start refused: the code change could not be completed");
            return;
        }
        if(!WriteCodeBytes(image+defaultRva,headCam)) {
            WriteCodeBytes(image+sequence.rva,push); WriteCodeBytes(image+storedRva,storedOriginal);
            log("Cockpit start refused: the code change could not be completed");
            return;
        }
        installed=true;
        log("Cockpit start: the start sequence stores head-cam as the view to return to (0x53bcbd) and skips its chase-view switches (0x53bcc9), and current_camera defaults to head-cam (0x59fb31); the race setup and the menus' car keep DiRT 3's chase view");
    });
    return installed || !requested;
}

}
