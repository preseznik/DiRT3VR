#include "wheel_rotation.h"
#include "head_camera.h"
#include <windows.h>
#include <MinHook.h>
#include <intrin.h>
#include <atomic>
#include <mutex>

namespace dirt3vr::wheelrotation {
namespace {
// The driver object: its car's animations, its car, the steering the game last set, and whether an
// animation of its own (the end of a race) has the wheel.
constexpr size_t driverAnim=0x24,driverCar=0x28,driverSteering=0x264,driverBusy=0xc94;
// The car's animations: its car, the ten pose buffers, the steering clip's player and the pose writer.
constexpr size_t animCar=0x20,animPose=0x1d8,animPlayer=0x210,animWriter=0x218,playerTime=0x28,playerFrame=0x30,playerDuration=0x2c,nodeLocal=0x30;
constexpr size_t gameCars=0x10b8,carsBegin=0x58,carsEnd=0x5c,carVehicle=0x30,cameraTarget=0x108,targetCar=0xc;
constexpr int steeringInput=6;
using SetPartFn=void (__thiscall*)(void*,int,float*);
using SetterFn=void (__thiscall*)(void*,float);
using SetTimeFn=void (__thiscall*)(void*,float);
using EvaluateFn=void (__thiscall*)(void*,int,void*,int);
using WriteFn=void (__thiscall*)(void*,void*,int);
using PosedNodeFn=uint8_t* (__thiscall*)(void*,int);
using InputFn=float (__thiscall*)(void*,int);
SetPartFn setPart{};
SetterFn setter{};
uintptr_t base{};
Options options;
void (*logger)(const char*,...){};
std::atomic<bool> failed{};
// The clip learnt, for one car's animations: the wheel's hook writes it, the driver's reads these two.
Clip clip;
std::atomic<uintptr_t> learntAnim{};
std::atomic<float> clipAngles[sampleCount]{};
uintptr_t refusedAnim{};
float logged{};
unsigned frames{},unmatched{};

// Everything below runs inside the hooks' __try.
template<class T> T At(uintptr_t address) { T value; std::memcpy(&value,reinterpret_cast<const void*>(address),sizeof(value)); return value; }
bool Read(uintptr_t address,void* output,size_t bytes) { std::memcpy(output,reinterpret_cast<const void*>(address),bytes); return true; }
// The race's entry for the car the player sits in while the cockpit view is live, else 0.
uintptr_t PlayerCar() {
    HeadCamera camera;
    if(!HeadCamera::Find(base,Read,camera)) return 0;
    const auto target=At<uint32_t>(camera.owner+cameraTarget);
    return target ? At<uint32_t>(target+targetCar) : 0;
}
uintptr_t Car(int car) {
    const uintptr_t cars=At<uint32_t>(At<uint32_t>(At<uint32_t>(base+HeadCamera::RootRva)+8)+gameCars);
    if(!cars) return 0;
    const uintptr_t begin=At<uint32_t>(cars+carsBegin),end=At<uint32_t>(cars+carsEnd);
    if(car<0 || end<begin || uintptr_t(car)>=(end-begin)/4) return 0;
    return At<uint32_t>(begin+uintptr_t(car)*4);
}
// The steering input as the game has it, before its own correction and smoothing of the animation.
float Input(uintptr_t car) { return reinterpret_cast<InputFn>(base+inputRva)(reinterpret_cast<void*>(uintptr_t(At<uint32_t>(car+carVehicle))),steeringInput); }

// Reads the clip by posing it at each SamplePoint with the game's own steps for a frame (0x849752..0x84977d),
// then poses it at the frame's own time again. Once per car.
bool Sample(void* anim,uintptr_t player,float duration,float (&poses)[sampleCount][16]) {
    const auto writer=At<uint32_t>(uintptr_t(anim)+animWriter);
    if(!writer) return false;
    const float time=At<float>(player+playerTime),frame=At<float>(player+playerFrame);
    const auto pose=[&] {
        reinterpret_cast<EvaluateFn>(base+evaluateRva)(anim,0,reinterpret_cast<void*>(player),0);
        const auto write=reinterpret_cast<WriteFn>(uintptr_t(At<uint32_t>(At<uint32_t>(writer)+0x24)));
        write(reinterpret_cast<void*>(uintptr_t(writer)),reinterpret_cast<void*>(uintptr_t(At<uint32_t>(uintptr_t(anim)+animPose))),0);
        return reinterpret_cast<PosedNodeFn>(base+posedNodeRva)(anim,0);
    };
    bool read=true;
    for(size_t i=0;i<sampleCount && read;++i) {
        reinterpret_cast<SetTimeFn>(base+setTimeRva)(reinterpret_cast<void*>(player),(SamplePoint(i)+1.f)*.5f*duration);
        const auto* node=pose();
        if(node) std::memcpy(poses[i],node+nodeLocal,sizeof(poses[i])); else read=false;
    }
    std::memcpy(reinterpret_cast<void*>(player+playerTime),&time,sizeof(time));
    std::memcpy(reinterpret_cast<void*>(player+playerFrame),&frame,sizeof(frame));
    pose();
    return read;
}
void TurnWheel(void* animation,float* matrix) {
    const auto anim=uintptr_t(animation),car=PlayerCar();
    if(!car || anim==refusedAnim) return;
    if(const int index=At<int>(anim+animCar); Car(index)!=car) {
        // Other cars are normal; never finding the player's own is worth a line.
        if(!learntAnim.load() && ++unmatched==3600) logger("Cockpit wheel: no car of the race is the cockpit's (%08X; car %d is %08X)",unsigned(car),index,unsigned(Car(index)));
        return;
    }
    const uintptr_t player=At<uint32_t>(anim+animPlayer);
    if(!player) return;
    const float time=At<float>(player+playerTime),duration=At<float>(player+playerDuration);
    if(!(duration>0) || !std::isfinite(duration) || !std::isfinite(time)) return;
    const float x=std::clamp(2.f*time/duration-1.f,-1.f,1.f);
    if(anim!=learntAnim.load() || !Matches(clip,x,matrix)) {
        learntAnim=0;
        float poses[sampleCount][16]{};
        if(!Sample(animation,player,duration,poses) || !Learn(poses,clip) || !Matches(clip,x,matrix)) {
            refusedAnim=anim;
            logger("Cockpit wheel: this car's steering animation is not a plain turn; the game's own wheel is kept (x %.3f)",x);
            return;
        }
        for(size_t i=0;i<sampleCount;++i) clipAngles[i]=clip.angles[i];
        refusedAnim=0; learntAnim=anim; logged=0;
        logger("Cockpit wheel: car %d, the game's full lock %.1f/%.1f degrees about %.3f %.3f %.3f, up to %.2f degrees from even",
            At<int>(anim+animCar),clip.fullLock*180/pi,clip.otherLock*180/pi,clip.axis[0],clip.axis[1],clip.axis[2],clip.bend*180/pi);
    }
    const float input=Input(car);
    if(!std::isfinite(input)) return;
    const float real=WheelAngle(input,options.degrees),game=PoseAngle(clip,x,matrix);
    if(!options.follow) Turned(clip,real,matrix);
    if(std::fabs(input)>=logged+.2f || ++frames>=3600) {
        logger("Cockpit wheel: steering %.3f, the real wheel at %.1f degrees, the game's at %.1f, shown at %.1f",input,real*180/pi,game*180/pi,(options.follow ? game : real)*180/pi);
        logged=std::fmax(logged,std::fabs(input)); frames=0;
    }
}
bool FollowSteering(void* component,float& steering) {
    const auto driver=uintptr_t(component),anim=uintptr_t(At<uint32_t>(driver+driverAnim));
    if(!anim || anim!=learntAnim.load() || At<uint8_t>(driver+driverBusy)) return false;
    const auto car=PlayerCar();
    if(!car || Car(At<int>(driver+driverCar))!=car) return false;
    const float input=Input(car);
    if(!std::isfinite(input)) return false;
    float angles[sampleCount]; for(size_t i=0;i<sampleCount;++i) angles[i]=clipAngles[i];
    if(!(angles[sampleCount-1]>0) || !(angles[0]<0)) return false;
    steering=ClipSteering(input,options.degrees,angles);
    return true;
}
void Fail(const char* what) {
    if(!failed.exchange(true)) logger("Cockpit wheel stopped: %s could not be read; the game's own wheel is kept",what);
}
void __fastcall SetPart(void* anim,void*,int part,float* matrix) {
    if(part==0 && anim && matrix && !failed.load() && reinterpret_cast<uintptr_t>(_ReturnAddress())==base+wheelCallRva+5) {
        __try { TurnWheel(anim,matrix); }
        __except(EXCEPTION_EXECUTE_HANDLER) { Fail("the wheel's animation"); }
    }
    setPart(anim,part,matrix);
}
void __fastcall SetSteering(void* driver,void*,float x) {
    float steering=x; bool follow{};
    if(driver && !failed.load()) {
        __try { follow=FollowSteering(driver,steering); }
        __except(EXCEPTION_EXECUTE_HANDLER) { follow=false; Fail("the driver"); }
    }
    setter(driver,follow ? steering : x);
    // The game smooths its own steering from the value kept here, so that one stays the game's.
    if(follow) std::memcpy(static_cast<uint8_t*>(driver)+driverSteering,&x,sizeof(x));
}
}
bool Requested(Options& result) {
    wchar_t value[32]{};
    const auto length=GetEnvironmentVariableW(L"DIRT3VR_COCKPIT_WHEEL",value,32);
    return length>0 && length<32 && Parse({value,length},result);
}
bool Install(const Options& requested,void (*log)(const char*,...)) {
    static std::once_flag once;
    static bool installed{};
    std::call_once(once,[&] {
        auto* image=reinterpret_cast<uint8_t*>(GetModuleHandleW(nullptr));
        if(!SitesMatch(image)) { log("Cockpit wheel refused: animation instructions differ; the game's own wheel is kept"); return; }
        auto status=MH_Initialize();
        if(status!=MH_OK && status!=MH_ERROR_ALREADY_INITIALIZED) { log("Cockpit wheel refused: MinHook initialization failed (%s)",MH_StatusToString(status)); return; }
        base=reinterpret_cast<uintptr_t>(image); options=requested; logger=log;
        const struct { uint8_t* target; void* hook; void** original; } hooks[]{
            {image+setPartRva,reinterpret_cast<void*>(SetPart),reinterpret_cast<void**>(&setPart)},
            {image+setterRva,reinterpret_cast<void*>(SetSteering),reinterpret_cast<void**>(&setter)}};
        const size_t count=options.follow ? 2 : 1;
        for(size_t i=0;i<count;++i) {
            status=MH_CreateHook(hooks[i].target,hooks[i].hook,hooks[i].original);
            if(status==MH_OK) { status=MH_EnableHook(hooks[i].target); if(status!=MH_OK) MH_RemoveHook(hooks[i].target); }
            if(status!=MH_OK) {
                for(size_t j=0;j<i;++j) { MH_DisableHook(hooks[j].target); MH_RemoveHook(hooks[j].target); }
                log("Cockpit wheel refused: hook failed (%s); the game's own wheel is kept",MH_StatusToString(status)); return;
            }
        }
        installed=true;
        log("Cockpit wheel: turns with the player's wheel, %d degrees lock to lock, %s",options.degrees,options.follow ? "up to the game's full lock" : "all the way");
    });
    return installed;
}
}
