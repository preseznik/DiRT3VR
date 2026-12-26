#pragma once
#include "cockpit_start.h"
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <iterator>
#include <string_view>

// Direct practice starts in the view the player last chose (#cfa9482d). DiRT 3 keeps that view's name in
// its data store as "current_camera": it saves the name with the profile and selects that view on the
// player's car when a race starts (0x5c3fb0, from the race's reset 0x69c790). A direct start loads no
// profile, so the name is the data default, "chase_close" (0x59fb31; docs/research/start-view.md).
// DIRT3VR_START_VIEW changes that default. DiRT 3 does the rest, as with a saved view.
//
// DIRT3VR_VIEW_FILE is where the view chosen with Change View goes, for the next start. The player's
// camera controller (0xb368e0) calls "next view" (0xb0a190) at 0xb36ab3 only for that button, so views
// DiRT 3 picks by itself (the start and finish cameras, replays, looking back) are never recorded.
namespace dirt3vr::startview {

struct View { std::string_view name; uintptr_t rva; }; // The name's own string in the executable.
inline constexpr View views[]{
    {"chase_close",cockpitstart::chaseCloseRva},{"chase_far",0xaa536c},{"bumper",0xa85524},
    {"bonnet",0xa76fe8},{"head-cam",cockpitstart::headCamRva}};
inline int Find(std::string_view name) noexcept {
    for(size_t i=0;i<std::size(views);++i) if(views[i].name==name) return static_cast<int>(i);
    return -1;
}

inline constexpr uintptr_t nextViewRva=0x70a190,changeViewRva=0x736aa7;
inline constexpr uint8_t nextView[]{0x53,0x8b,0xdc,0x83,0xec,0x08,0x83,0xe4,0xf0};
// cmp byte [edi+0x58c],0; jne; push edi (the car's views); mov ecx,esi; call 0xb0a190; mov ecx,[ebp-0xc].
inline constexpr uint8_t changeView[]{0x80,0xbf,0x8c,0x05,0x00,0x00,0x00,0x75,0x08,0x57,0x8b,0xce,0xe8,0xd8,0x36,0xfd,0xff,0x8b,0x4d,0xf4};
inline constexpr uintptr_t changeViewReturnRva=changeViewRva+17;
// The selected view: push the flag; call 0x975b50; mov eax,[eax]. 0x975b50 reads the index at +0x140.
inline constexpr uintptr_t selectedRva=0x5806d0,selectedEntryRva=0x575b50;
inline constexpr uint8_t selected[]{0x55,0x8b,0xec,0x8b,0x45,0x08,0x50,0xe8,0x74,0x54,0xff,0xff,0x8b,0x00,0x5d,0xc2,0x04,0x00};
inline constexpr uint8_t selectedEntry[]{0x55,0x8b,0xec,0x8b,0x51,0x04,0x56,0x8b,0xb1,0x40,0x01,0x00,0x00};
// DiRT 3 saving the selected view's name as current_camera: add eax,0xa1 (the name); push eax; lea ecx,[esi+8].
inline constexpr uintptr_t savedNameRva=0x157f80;
inline constexpr uint8_t savedName[]{0x05,0xa1,0x00,0x00,0x00,0x50,0x8d,0x4e,0x08};
inline constexpr unsigned nameOffset=0xa1;

inline bool StartMatches(const uint8_t* image,uintptr_t loadedBase,const View& view) {
    return cockpitstart::DefaultMatches(image,loadedBase,cockpitstart::chaseCloseRva) &&
           std::memcmp(image+view.rva,view.name.data(),view.name.size())==0 && image[view.rva+view.name.size()]==0;
}
inline bool ChangeViewMatches(const uint8_t* image) {
    return std::memcmp(image+changeViewRva,changeView,sizeof(changeView))==0 &&
           std::memcmp(image+nextViewRva,nextView,sizeof(nextView))==0 &&
           std::memcmp(image+selectedRva,selected,sizeof(selected))==0 &&
           std::memcmp(image+selectedEntryRva,selectedEntry,sizeof(selectedEntry))==0 &&
           std::memcmp(image+savedNameRva,savedName,sizeof(savedName))==0;
}

// DIRT3VR_START_VIEW: one of the five names; -1 without it, with another one, or when
// DIRT3VR_START_IN_COCKPIT already decides the view.
int RequestedStart();
// Both change nothing and log why when the game's code differs.
bool InstallStart(void (*log)(const char*,...));
bool InstallRecorder(void (*log)(const char*,...));

}
