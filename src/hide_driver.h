#pragma once
#include "head_camera.h"
#include <cstddef>
#include <cstdint>
#include <cstring>

// Hides the driver in the cockpit view (Controls > Seat, and the cockpit wheel's Hide driver;
// docs/research/cockpit-wheel-rotation.md). The camera files have a switch for it, DisableDriver, but a
// race writes its own choice over the camera's every frame: shown in every view except the bumper's.
// This puts the hidden driver back for the cockpit view just before the game reads it.
namespace dirt3vr::hidedriver {
inline constexpr uintptr_t showRva=0x820790, readRva=0x82086d, storeRva=0x1b0621;
inline constexpr size_t cameraName=0xa1, cameraHidden=0x14e;
inline constexpr uint8_t entry[]{0x55,0x8b,0xec,0x83,0xec,0x0c,0x56,0x8b,0xf1,0x8b,0x86,0xe4,0x00,0x00,0x00};
inline constexpr uint8_t read[]{0x80,0xbf,0x4e,0x01,0x00,0x00,0x00};
// mov [eax+14eh],cl; mov ecx,ebx; call showRva
inline constexpr uint8_t store[]{0x88,0x88,0x4e,0x01,0x00,0x00,0x8b,0xcb,0xe8,0x62,0x01,0x67,0x00};
inline bool SitesMatch(const uint8_t* image) noexcept {
    return image && !std::memcmp(image+showRva,entry,sizeof(entry)) &&
        !std::memcmp(image+readRva,read,sizeof(read)) && !std::memcmp(image+storeRva,store,sizeof(store));
}
// Marks the driver hidden for the cockpit camera only, so the other views keep what the game chose.
inline bool Hide(uintptr_t base,uint8_t* camera) noexcept {
    uint32_t table{};
    if(!camera || (std::memcpy(&table,camera,4),table!=uint32_t(base+HeadCamera::HeadVtableRva)) || std::memcmp(camera+cameraName,"head-cam",9)) return false;
    camera[cameraHidden]=1; return true;
}
bool Requested(); // DIRT3VR_HIDE_DRIVER=1
// Caller must first verify the supported executable profile, as for the other native features.
bool Install(void (*log)(const char*,...));
}
