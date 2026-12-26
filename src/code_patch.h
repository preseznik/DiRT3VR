#pragma once
#include <windows.h>
#include <cstddef>
#include <cstdint>
#include <cstring>

namespace dirt3vr {
// Writes a few bytes of the game's code; on any failure the original bytes go back.
template<size_t N> bool WriteCodeBytes(uint8_t* target,const uint8_t (&bytes)[N]) {
    DWORD protection{},ignored{};
    if(!VirtualProtect(target,N,PAGE_EXECUTE_READWRITE,&protection)) return false;
    uint8_t original[N];
    std::memcpy(original,target,N);
    std::memcpy(target,bytes,N);
    const bool flushed=FlushInstructionCache(GetCurrentProcess(),target,N)!=FALSE;
    const bool restored=VirtualProtect(target,N,protection,&ignored)!=FALSE;
    if(flushed && restored) return true;
    if(VirtualProtect(target,N,PAGE_EXECUTE_READWRITE,&protection)) {
        std::memcpy(target,original,N);
        FlushInstructionCache(GetCurrentProcess(),target,N);
        VirtualProtect(target,N,protection,&ignored);
    }
    return false;
}
}
