#pragma once
#include "head_camera.h"
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <cstring>

// Hides the driver and/or the co-driver in the cockpit view (Controls > Seat, and the cockpit wheel's Hide
// driver; docs/research/hidden-driver.md). DiRT 3 has flags for it, but none that holds: a race writes its own
// choice over the camera files' driver switch every frame, nothing reads the co-driver's, and the models' own
// visible bits are set again for everyone near the camera. So nothing of the game's is changed: a race's camera
// step says whether the cockpit view is live, and then the hidden people's models are left out where the
// drivers are drawn, the co-driver's pace notes with the co-driver.
namespace dirt3vr::hidedriver {
inline constexpr uintptr_t showRva=0x820790, drawRva=0x81ccd0;
inline constexpr size_t cameraName=0xa1;
// The drivers' manager: the player's driver and co-driver. Each has a model; a co-driver has pace notes too.
inline constexpr size_t playerDriver=0x11c, playerCoDriver=0x120, personModel=0x18, coDriverNotes=0x158;
struct Site { uintptr_t rva; uint8_t bytes[16]; size_t size; };
// No absolute addresses among them, so they hold wherever the game is loaded.
inline constexpr Site sites[]{
    {showRva,{0x55,0x8b,0xec,0x83,0xec,0x0c,0x56,0x8b,0xf1,0x8b,0x86,0xe4,0x00,0x00,0x00},15},
    // A race's camera step calls it with the drivers and the camera: mov [eax+14eh],cl; mov ecx,ebx; call showRva
    {0x1b0621,{0x88,0x88,0x4e,0x01,0x00,0x00,0x8b,0xcb,0xe8,0x62,0x01,0x67,0x00},13},
    // There, the player's driver and its model, and the co-driver.
    {0x820851,{0x8b,0x86,0x1c,0x01,0x00,0x00,0x8b,0x7d,0x08,0x85,0xc0,0x74,0x37,0x8b,0x50,0x18},16},
    {0x820895,{0x8b,0xb6,0x20,0x01,0x00,0x00,0x85,0xf6,0x74,0x16},10},
    {drawRva,{0x55,0x8b,0xec,0xf6,0x81,0xd8,0x00,0x00,0x00,0x04},10},
    // Drawing a car's people: the driver's model, the co-driver's and the pace notes, each through drawRva.
    {0x85af7a,{0x8b,0x4e,0x18,0x8b,0xf8,0x85,0xc9,0x74,0x1e},9},
    {0x85af9c,{0xe8,0x2f,0x1d,0xfc,0xff},5},
    {0x85afac,{0x8b,0x4f,0x18,0x85,0xc9},5},
    {0x85afd0,{0xe8,0xfb,0x1c,0xfc,0xff,0x8b,0x8f,0x58,0x01,0x00,0x00},11},
    {0x85b018,{0xe8,0xb3,0x1c,0xfc,0xff,0x8b,0x8f,0x58,0x01,0x00,0x00},11}};
inline bool SitesMatch(const uint8_t* image) noexcept {
    if(!image) return false;
    for(const auto& site:sites) if(std::memcmp(image+site.rva,site.bytes,site.size)) return false;
    return true;
}

struct Options { bool driver{},coDriver{}; };
enum Part { DriverModel, CoDriverModel, PaceNotes, PartCount };
// The models to leave out, by address; 0 for none. The camera step writes them, drawing reads them.
struct Hidden { std::atomic<uint32_t> parts[PartCount]{}; };
inline uint32_t Read(uint32_t address) noexcept { uint32_t value{}; std::memcpy(&value,reinterpret_cast<const void*>(uintptr_t(address)),4); return value; }
// The cockpit camera only: not the look back, another kind of camera or none.
inline bool Cockpit(uintptr_t base,const uint8_t* camera) noexcept {
    uint32_t table{};
    if(camera) std::memcpy(&table,camera,4);
    return camera && table==uint32_t(base+HeadCamera::HeadVtableRva) && !std::memcmp(camera+cameraName,"head-cam",9);
}
// Once per camera step. True when the player's car has a co-driver, whoever is hidden.
inline bool Choose(uintptr_t base,const uint8_t* drivers,const uint8_t* camera,const Options& options,Hidden& hidden) noexcept {
    uint32_t parts[PartCount]{},coDriver{};
    if(drivers && Cockpit(base,camera)) {
        const auto at=uint32_t(reinterpret_cast<uintptr_t>(drivers));
        const uint32_t driver=Read(at+playerDriver); coDriver=Read(at+playerCoDriver);
        if(options.driver && driver) parts[DriverModel]=Read(driver+personModel);
        if(options.coDriver && coDriver) { parts[CoDriverModel]=Read(coDriver+personModel); parts[PaceNotes]=Read(coDriver+coDriverNotes); }
    }
    for(int i=0;i<PartCount;++i) hidden.parts[i]=parts[i];
    return coDriver!=0;
}
// Which hidden part a model is, or PartCount for one to draw.
inline int Left(const Hidden& hidden,const void* model) noexcept {
    const auto address=uint32_t(reinterpret_cast<uintptr_t>(model));
    int i{}; while(i<PartCount && (!address || hidden.parts[i].load()!=address)) ++i;
    return i;
}
bool Requested(Options& options); // DIRT3VR_HIDE_DRIVER=1, DIRT3VR_HIDE_CODRIVER=1; false without either
// Caller must first verify the supported executable profile, as for the other native features.
bool Install(const Options& options,void (*log)(const char*,...));
}
