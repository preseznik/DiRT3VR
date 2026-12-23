#include "seat_pause.h"
#include "head_camera.h"
#include <windows.h>
#include <MinHook.h>
#include <atomic>
#include <cstdint>
#include <cstring>
#include <iterator>
#include <mutex>

// Addresses are RVAs of the supported dirt3_game.exe; each use is listed in docs/research/seat-pause.md.
namespace dirt3vr::seatpause {
namespace {
using UpdateFn=void (__thiscall*)(void* state,float seconds,void* input);
using LeaveFn=void (__thiscall*)(void* state);
using OnlineFn=bool (__thiscall*)(void* network);
using LookupFn=void** (__thiscall*)(void** handle,const char* name);
using SendFn=int (__thiscall*)(void* broadcaster,const void* message);
using ReleaseFn=void (__thiscall*)(void** handle);
using SoundFn=void (__thiscall*)(void* sound,bool paused);

constexpr uintptr_t MonitorTable=0xaa32c0,UpdateRva=0x15fd60,LeaveRva=0x11d400;
constexpr uintptr_t OnlineRva=0x2b4000,LookupRva=0x5d4c90,SendRva=0x12a680,ReleaseRva=0x365f20,SoundRva=0x253a0;
constexpr uintptr_t MessageTable=0xa9e0a0,BroadcasterName=0xa785a4,MessageName=0xa7858c;
// Indexes into the services table at [context+4], and into the race's own at [game+4].
constexpr uintptr_t NetworkSlot=0xbe4644,GameSlot=0xbe4530,SoundSlot=0xbe45bc,RaceSlot=0xbf6724;
// StatePauseMonitor: its context, DiRT 3's own pause request, and whether pausing is allowed now.
constexpr unsigned Context=0x28,Requested=0x2c,Allowed=0x38,AllowedIn=0x3c;
// The race: paused.
constexpr unsigned RacePaused=0x1060;
// The cameras: a car's camera manager updates its view every step of the race, and every frame the
// controller copies the view of the manager at +0x24 for drawing, also while the race is paused.
constexpr uintptr_t CameraUpdateRva=0x590c70,ViewCopyRva=0x736860;
constexpr unsigned ControllerManager=0x24;

struct PauseMessage { const void* table; unsigned zero,state; };
struct Services { OnlineFn online; LookupFn lookup; SendFn send; ReleaseFn release; SoundFn sound; } services{};
UpdateFn update{};
LeaveFn leave{};
uint8_t* image{};
void (*logger)(const char*,...){};
std::function<bool()>* menuOpen{}; // Leaked: the hooks live for the process.
// The monitor whose race the menu paused. Written on the game's update thread only.
std::atomic<void*> owner{};
bool stopped{};  // The race has reported itself paused since.
bool yielded{};  // DiRT 3 paused or resumed by itself: nothing more until the menu closes.
uint64_t sampled{};

template<class T> T Field(const void* object,uintptr_t offset) {
    T value{};
    std::memcpy(&value,static_cast<const uint8_t*>(object)+offset,sizeof(value));
    return value;
}
void* Service(void* holder,uintptr_t slot) {
    auto* table=holder ? Field<void*>(holder,4) : nullptr;
    const auto index=Field<uint32_t>(image,slot);
    return table && index<4096 ? Field<void*>(table,index*sizeof(void*)) : nullptr;
}
bool Broadcast(bool pause) {
    void* handle{};
    services.lookup(&handle,reinterpret_cast<const char*>(image+BroadcasterName));
    if(!handle) return false;
    const PauseMessage message{image+MessageTable,0,pause ? 1u : 2u}; // The queue keeps its own copy.
    const int status=services.send(handle,&message);
    services.release(&handle);
    return status==0;
}
// On the monitor the seat moves DiRT 3's own head camera, which stands still with the race: while the
// menu holds the pause, a changed seat or view angle updates the player's cameras once with no time
// passing (DiRT 3's own smoothing takes that as "copy", 0x710946), just before the view is copied.
struct CameraStep { float seconds,offset; uint32_t flags; void* world; };
using CameraUpdateFn=void (__thiscall*)(void* manager,const CameraStep* step);
using ViewCopyFn=void (__thiscall*)(void* controller);
CameraUpdateFn cameraUpdate{};
ViewCopyFn viewCopy{};
struct Stepped { void* manager; CameraStep step; uint64_t at; };
SRWLOCK steppedLock=SRWLOCK_INIT;
Stepped steps[32]{}; // Each car's manager with its last step's own arguments.
unsigned nextStep{};
HeadCamera shown{}; // The seat the paused picture shows. Written by the view copy only.
bool viewFailed{};
constexpr uint64_t StepsIdle=100; // No step for this long: the race really stands still.

bool ReadSelf(uintptr_t address,void* output,size_t bytes) {
    SIZE_T copied{};
    return address && ReadProcessMemory(GetCurrentProcess(),reinterpret_cast<const void*>(address),output,bytes,&copied) && copied==bytes;
}
void Remember(void* manager,const CameraStep& step,uint64_t now) {
    AcquireSRWLockExclusive(&steppedLock);
    auto* slot=steps;
    while(slot!=std::end(steps) && slot->manager!=manager) ++slot;
    if(slot==std::end(steps)) slot=&steps[nextStep++%std::size(steps)];
    *slot={manager,step,now};
    ReleaseSRWLockExclusive(&steppedLock);
}
bool LastStep(void* manager,Stepped& out) {
    AcquireSRWLockShared(&steppedLock);
    bool found{};
    for(const auto& slot:steps) if(slot.manager==manager) { out=slot; found=true; break; }
    ReleaseSRWLockShared(&steppedLock);
    return found;
}
void FollowSeat(void* controller,uint64_t now) {
    HeadCamera head; Stepped last{};
    if(!HeadCamera::Find(reinterpret_cast<uintptr_t>(image),ReadSelf,head) || head.manager!=Field<uintptr_t>(controller,ControllerManager)) return;
    if(head.owner!=shown.owner) { shown=head; return; } // The pause has just begun.
    if(!std::memcmp(head.eye,shown.eye,sizeof(head.eye)) && head.fov==shown.fov) return;
    auto* const manager=reinterpret_cast<void*>(head.manager);
    if(!LastStep(manager,last) || now-last.at<StepsIdle) return;
    shown=head;
    last.step.seconds=0;
    cameraUpdate(manager,&last.step);
}
void GuardedFollow(void* controller) noexcept {
    __try { FollowSeat(controller,GetTickCount64()); }
    __except(EXCEPTION_EXECUTE_HANDLER) { viewFailed=true; logger("Seat pause: the paused view can't follow the seat"); }
}
void __fastcall CameraUpdate(void* manager,void*,const CameraStep* step) {
    if(step) Remember(manager,*step,GetTickCount64());
    cameraUpdate(manager,step);
}
void __fastcall ViewCopy(void* controller,void*) {
    if(!owner) shown.owner=0;
    else if(controller && !viewFailed) GuardedFollow(controller);
    viewCopy(controller);
}
void Drop() { owner=nullptr; stopped=false; }
void Resume(void* context,const char* why) {
    const bool sent=Broadcast(false);
    if(auto* sound=Service(context,SoundSlot)) services.sound(sound,false);
    Drop();
    logger("Seat pause: race resumed (%s) sent=%u",why,unsigned(sent));
}
// One tick of the monitor, after DiRT 3's own work. A null race or network leaves everything as it is.
void Tick(void* state,bool open) {
    auto* context=Field<void*>(state,Context);
    auto* race=Service(Service(context,GameSlot),RaceSlot);
    void* const held=owner;
    if(held && held!=state) Drop(); // That race is gone.
    if(!open) yielded=false;
    if(Field<uint8_t>(state,Requested)) {
        yielded=true;
        if(owner) {
            // The pause menu puts the sound mix on again as it opens and takes it off with Continue.
            if(auto* sound=Service(context,SoundSlot)) services.sound(sound,false);
            Drop(); logger("Seat pause: DiRT 3's own pause takes over");
        }
        return;
    }
    if(!race) return;
    const bool racePaused=Field<uint8_t>(race,RacePaused)!=0;
    if(owner) {
        if(!open) { Resume(context,"menu closed"); return; }
        if(racePaused) stopped=true;
        else if(stopped) { // Something else resumed it, e.g. a restart.
            yielded=true; Resume(context,"DiRT 3 resumed it"); return;
        }
        const auto now=GetTickCount64();
        if(now-sampled>=1000) { sampled=now; logger("Seat pause: held paused=%u",unsigned(racePaused)); }
        return;
    }
    // DiRT 3 allows no pause at times (its own button does nothing then); ask again every tick.
    if(!open || yielded || racePaused || !Field<uint8_t>(state,Allowed) || Field<float>(state,AllowedIn)>0) return;
    auto* network=Service(context,NetworkSlot);
    if(!network || services.online(network)) return;
    if(!Broadcast(true)) { yielded=true; logger("Seat pause: DiRT 3 didn't take the pause; the race runs on"); return; }
    if(auto* sound=Service(context,SoundSlot)) services.sound(sound,true);
    owner=state; stopped=false; sampled=GetTickCount64();
    logger("Seat pause: race paused");
}
void GuardedTick(void* state,bool open) noexcept {
    __try { Tick(state,open); }
    __except(EXCEPTION_EXECUTE_HANDLER) { Drop(); yielded=true; logger("Seat pause: race services unavailable"); }
}
void GuardedLeave(void* state) noexcept {
    __try { Resume(Field<void*>(state,Context),"race left"); }
    __except(EXCEPTION_EXECUTE_HANDLER) { Drop(); logger("Seat pause: race services unavailable on leaving"); }
}
bool MenuOpen() noexcept { try { return menuOpen && (*menuOpen)(); } catch(...) { return false; } }
void __fastcall Update(void* state,void*,float seconds,void* input) {
    update(state,seconds,input);
    const bool open=MenuOpen();
    if(open || owner || yielded) GuardedTick(state,open);
}
// Many of DiRT 3's states share this function: only the monitor that holds the pause matters.
void __fastcall Leave(void* state,void*) {
    if(state && state==owner) GuardedLeave(state);
    leave(state);
}

// Everything used above, checked through ReadProcessMemory so that another executable only fails.
struct Sites {
    static bool read(uintptr_t rva,void* output,size_t bytes) { return ReadSelf(reinterpret_cast<uintptr_t>(image)+rva,output,bytes); }
    static bool bytes(uintptr_t rva,const char* expected,size_t size) {
        uint8_t actual[32]{};
        return size<=sizeof(actual) && read(rva,actual,size) && !std::memcmp(actual,expected,size);
    }
    static bool absolute(uintptr_t at,uintptr_t rva) {
        uint32_t value{};
        return read(at,&value,sizeof(value)) && value==static_cast<uint32_t>(reinterpret_cast<uintptr_t>(image)+rva);
    }
    static bool calls(uintptr_t at,uintptr_t rva) {
        uint8_t opcode{}; int32_t relative{};
        return read(at,&opcode,1) && opcode==0xe8 && read(at+1,&relative,sizeof(relative)) &&
            at+5+static_cast<uintptr_t>(static_cast<intptr_t>(relative))==rva;
    }
    static bool Pause() { return
        // The monitor's methods: update, leave, and its entry, which finds the race as Tick does.
        absolute(MonitorTable+13*4,UpdateRva) && absolute(MonitorTable+10*4,LeaveRva) &&
        absolute(MonitorTable+3*4,0x1574a0) && absolute(MonitorTable+8*4,0x145d90) &&
        bytes(UpdateRva,"\x55\x8b\xec\x56\x8b\xf1\x8b\x46\x24\xa8\x10",11) && bytes(0x15fd8b,"\x80\x7e\x2c\x00",4) &&
        bytes(LeaveRva,"\x8b\x41\x24\xa9\x00\x01\x00\x00",8) &&
        bytes(0x1574ad,"\x8b\x41\x28\x8b\x50\x04\xa1",7) && absolute(0x1574b4,GameSlot) && absolute(0x1574c0,RaceSlot) &&
        bytes(0x1574ca,"\xc6\x80\xd5\x1d\x00\x00\x00\xc6\x41\x38\x01",11) &&
        // Its pause: the online check, the broadcaster and the message.
        absolute(0x145dd1,NetworkSlot) && calls(0x145dd8,OnlineRva) &&
        bytes(OnlineRva,"\x8b\xc1\x8b\x88\xf4\x20\x00\x00\x8b\x80\x24\x10\x00\x00",14) &&
        absolute(0x145de2,BroadcasterName) && bytes(BroadcasterName,"game broadcaster",17) && absolute(0x145df3,MessageTable) &&
        calls(0x145dfe,LookupRva) && calls(0x145e11,SendRva) && calls(0x145e19,ReleaseRva) &&
        absolute(MessageTable+4,0x11d2e0) && absolute(0x11d2e1,MessageName) && bytes(MessageName,"BroadcastMessage_Pause",23) &&
        // The race's answer to it, and the pause menu's sound mix.
        bytes(0x29d35e,"\x8a\x8e\x60\x10\x00\x00",6) && bytes(0x29d38a,"\xc6\x86\x60\x10\x00\x00\x01",7) &&
        absolute(0x15fb08,SoundSlot) && calls(0x15fb11,SoundRva) && calls(0x170083,SoundRva) &&
        bytes(SoundRva,"\x55\x8b\xec\x8b\x49\x04\x5d\xe9",8);
    }
    static bool View() { return
        // The race's step over its cars' camera managers, and the arguments it builds for each.
        absolute(0xb134a4,0x591fa0) && bytes(0x591fd9,"\xf3\x0f\x11\x45\xf0\x89\x45\xfc",8) && bytes(0x592000,"\x8d\x55\xf0\x52",4) &&
        calls(0x592004,CameraUpdateRva) && bytes(CameraUpdateRva,"\x53\x8b\xdc\x83\xec\x08\x83\xe4\xf0",9) &&
        // It updates the selected camera (slot 0x4c, the head camera's own), which takes no time as "copy".
        bytes(0x5912a8,"\x8b\x52\x4c\x8d\x46\x10\x50\x8b\x43\x08\x50",11) && absolute(HeadCamera::HeadVtableRva+0x4c,0x72cef0) &&
        bytes(0x710954,"\x0f\x2f\x43\x08",4) && bytes(0x71095c,"\x72\x15\x8b\x43\x10\x0f\x28\x00\x0f\x29\x46\x10",12) &&
        // The frame's copy of that view.
        calls(0x1c1e7b,ViewCopyRva) && bytes(ViewCopyRva,"\x53\x8b\xdc\x83\xec\x08\x83\xe4\xf0",9) &&
        bytes(0x7368b0,"\x8b\x4e\x24",3) && calls(0x7368b3,0x575e10);
    }
};
// Without these the pause still works, but the monitor shows a moved seat only once the race runs on.
void FollowOnMonitor() {
    if(!Sites::View()) { logger("Seat pause: DiRT 3's camera code differs; the paused view doesn't follow the seat"); return; }
    auto* const updating=image+CameraUpdateRva; auto* const copying=image+ViewCopyRva;
    // Remembering a step changes nothing by itself, so that hook may stay if the other one fails.
    auto status=MH_CreateHook(updating,reinterpret_cast<void*>(CameraUpdate),reinterpret_cast<void**>(&cameraUpdate));
    if(status==MH_OK) status=MH_EnableHook(updating);
    if(status==MH_OK) status=MH_CreateHook(copying,reinterpret_cast<void*>(ViewCopy),reinterpret_cast<void**>(&viewCopy));
    if(status==MH_OK) status=MH_EnableHook(copying);
    if(status!=MH_OK) { MH_RemoveHook(copying); logger("Seat pause: the paused view doesn't follow the seat (%s)",MH_StatusToString(status)); return; }
    logger("Seat pause: the paused view follows the seat");
}
void UseGameServices() {
    services={reinterpret_cast<OnlineFn>(image+OnlineRva),reinterpret_cast<LookupFn>(image+LookupRva),
        reinterpret_cast<SendFn>(image+SendRva),reinterpret_cast<ReleaseFn>(image+ReleaseRva),reinterpret_cast<SoundFn>(image+SoundRva)};
}
}
bool Active() noexcept { return owner.load()!=nullptr; }
bool Install(std::function<bool()> open,bool monitor,void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[&] {
        wchar_t value[4]{};
        if(GetEnvironmentVariableW(L"DIRT3VR_SEAT_PAUSE",value,4)==1 && value[0]==L'0') { log("Seat pause off: DIRT3VR_SEAT_PAUSE=0"); return; }
        image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr)); logger=log;
        if(!Sites::Pause()) { log("Seat pause refused: DiRT 3's pause code differs; the race runs on under the seat menu"); return; }
        auto status=MH_Initialize();
        if(status!=MH_OK && status!=MH_ERROR_ALREADY_INITIALIZED) { log("Seat pause refused: MinHook initialization failed (%s)",MH_StatusToString(status)); return; }
        menuOpen=new std::function<bool()>(std::move(open));
        UseGameServices();
        // Leave first: a pause must never be possible without the way out of it.
        auto* const leaving=image+LeaveRva; auto* const updating=image+UpdateRva;
        status=MH_CreateHook(leaving,reinterpret_cast<void*>(Leave),reinterpret_cast<void**>(&leave));
        if(status==MH_OK) status=MH_EnableHook(leaving);
        if(status==MH_OK) status=MH_CreateHook(updating,reinterpret_cast<void*>(Update),reinterpret_cast<void**>(&update));
        if(status==MH_OK) status=MH_EnableHook(updating);
        if(status!=MH_OK) {
            // A leave hook alone does nothing, so it may stay if it can't be removed.
            MH_RemoveHook(updating); MH_RemoveHook(leaving);
            log("Seat pause refused: hook failed (%s); the race runs on under the seat menu",MH_StatusToString(status)); return;
        }
        installed=true;
        log("Seat pause: the seat menu pauses single-player races");
        if(monitor) FollowOnMonitor();
    });
    return installed;
}
}
