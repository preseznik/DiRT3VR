#pragma once
#include <windows.h>
#include <xinput.h>
#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <cwchar>

// Controller rumble (#91571fbe), ported from GRID Autosport VR 0.2.16 (its
// docs/controller-rumble-port.md; DiRT 3 runs the same EGO force feedback and telemetry).
//
// The game's rumble. DiRT 3 drives an Xbox controller's two motors through XInputSetState
// (xinput1_3 ordinal 3). forcefeedback/effectsetup.xml scales most effects far down for a pad
// (surfaces 0.1-0.3 and only the rumble strip has a pad sample, scrapes 0.07; collisions 0.8-1.0),
// so players feel hard hits and little else. DIRT3VR_RUMBLE=PERCENT (100-400, the launcher's
// Controller rumble) sets a strength g = PERCENT / 100: each motor's x (0-1) becomes
// 1 - (1 - x)^g, weak rumble about g times stronger, strong rumble easing towards full.
//
// Engine and braking. DiRT 3 has no engine rumble while driving (FFBRevs plays only standing
// still in neutral) and none for braking. DIRT3VR_RUMBLE_FX=ENGINE,BRAKE,PORT,session|own (0-100
// percent each) makes them from the game's motion telemetry: with <motion extradata="3"> in
// hardware_settings_config.xml DiRT 3 sends a packet of floats each frame through ws2_32 sendto
// (ordinal 20; WSmock.dll's in the SimHub-patched exe). session: the launcher's session file
// points it at 127.0.0.1:PORT and the packets stay on this PC (the stock exe's own sendto fails
// anyway: its socket is invalid, which is what SimHub's WSmock.dll works around); own: the
// player's telemetry already sends extradata 3 to PORT, and each packet goes on unchanged.
//
// Only a controller in use gets engine and braking: one the game's own rumble reached this
// session, or whose buttons, triggers or sticks moved in the last 20 s (GRID Autosport sends
// zeros to controller 0 every frame even in keyboard races, and an idle pad hummed).
namespace dirt3vr::rumble {

// Telemetry fields (Codemasters extradata 3, GRID Autosport's layout; DiRT 3's to be confirmed
// by the first-packet log line): [0] game time, stops in pause; [7] speed m/s; [25-28] wheel
// speeds; [29] throttle and [31] brake 0-1; [37] engine rate; [63] max and [64] idle engine rate
// in the same unit; [65] gears.
enum Field : int { Time=0, Speed=7, WheelFirst=25, WheelLast=28, Throttle=29, Brake=31, EngineRate=37, MaxRate=63, IdleRate=64, Gears=65 };
inline constexpr int PacketFloats=66;   // extradata 3: 264 bytes
inline constexpr int UsedFloats=38;     // fields 0-37: all engine and braking need
inline constexpr ULONGLONG PacketHold=200, TimeHold=250, InputHold=20000;
// Learned engine range (no max and idle in the packet): the highest rate seen, but at least
// this many times idle until the revs have gone higher.
inline constexpr double LearnedSpan=5.0;

// at is a GetTickCount64 stamp; a stamp from another thread may be a little after now.
inline bool Within(ULONGLONG now,ULONGLONG at,ULONGLONG hold) { return at && (now<=at || now-at<=hold); }

// The game's rumble with strength g; zero stays zero and any rumble stays at least 1.
inline WORD Boosted(WORD speed,double strength) {
    if(!speed || strength==1.0) return speed;
    const double x=speed/65535.0;
    return WORD(std::clamp(std::lround((1.0-std::pow(1.0-x,strength))*65535.0),1L,65535L));
}
// The stronger of the game's (boosted) value and the extra rumble (0-1).
inline WORD Mixed(WORD game,double extra) {
    return std::max(game,WORD(std::clamp(std::lround(std::clamp(extra,0.0,1.0)*65535.0),0L,65535L)));
}

inline bool Moved(const XINPUT_GAMEPAD& pad) {
    return pad.wButtons || pad.bLeftTrigger>XINPUT_GAMEPAD_TRIGGER_THRESHOLD || pad.bRightTrigger>XINPUT_GAMEPAD_TRIGGER_THRESHOLD ||
           std::abs(pad.sThumbLX)>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE || std::abs(pad.sThumbLY)>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE ||
           std::abs(pad.sThumbRX)>XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE || std::abs(pad.sThumbRY)>XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE;
}
inline bool InUse(bool gameRumbled,ULONGLONG lastInput,ULONGLONG now) { return gameRumbled || Within(now,lastInput,InputHold); }

// The extra rumble stops when no packet came for 0.2 s or the game time stood still for 0.25 s
// (menus, loading, pause).
inline bool Fresh(ULONGLONG now,ULONGLONG received,ULONGLONG timeMoved) { return Within(now,received,PacketHold) && Within(now,timeMoved,TimeHold); }

inline double Value(const float* f,int floats,int index) {
    if(index>=floats) return 0.0;
    const double value=f[index];
    return std::isfinite(value) ? value : 0.0;
}

// The engine's idle and maximum rate: the packet's own (fields 64 and 63) when it fills them,
// otherwise learned from the stream: idle the lowest rate seen standing still, max the highest
// seen (at least LearnedSpan x idle). The formula uses only their ratio, so the unit of field 37
// (rpm / 10 in GRID Autosport, rad/s in DiRT 2) doesn't matter.
struct EngineRange {
    double lowest{},highest{};
    static bool FromPacket(const float* f,int floats,double& idle,double& max) {
        idle=Value(f,floats,IdleRate); max=Value(f,floats,MaxRate);
        return idle>0.0 && max>idle+1.0;
    }
    void Observe(const float* f,int floats) {
        double idle{},max{};
        if(FromPacket(f,floats,idle,max)) return;
        const double rate=Value(f,floats,EngineRate);
        if(rate<=0.0) return;
        if(std::fabs(Value(f,floats,Speed))<0.5 && (lowest==0.0 || rate<lowest)) lowest=rate;
        highest=std::max(highest,rate);
    }
    // Whether a range is known; learned says it isn't the packet's.
    bool Range(const float* f,int floats,double& idle,double& max,bool& learned) const {
        learned=false;
        if(FromPacket(f,floats,idle,max)) return true;
        if(lowest<=0.0) return false;
        learned=true; idle=lowest; max=std::max(highest,lowest*LearnedSpan);
        return max>idle+1.0;
    }
};

// Engine and braking rumble now: heavy (left) and light (right) motor, 0-1.
struct Extra { double heavy{},light{},engine{},brake{}; bool locked{}; };
inline Extra Effects(const float* f,int floats,double engineShare,double brakeShare,const EngineRange& range,ULONGLONG now) {
    Extra extra;
    if(floats<UsedFloats) return extra;
    const double speed=std::fabs(Value(f,floats,Speed)),throttle=std::clamp(Value(f,floats,Throttle),0.0,1.0),
                 brake=std::clamp(Value(f,floats,Brake),0.0,1.0),rate=Value(f,floats,EngineRate);
    double idle{},max{};
    bool learned{};
    // Engine, on the light motor: ENGINE x (0.15 + 0.85 r^2), r the engine's place between idle
    // and max; at the limiter (r > 0.97 with the throttle down) an 8 Hz pulse on the heavy motor.
    if(engineShare>0.0 && rate>0.0 && range.Range(f,floats,idle,max,learned)) {
        const double r=std::clamp((rate-idle)/(max-idle),0.0,1.0);
        extra.engine=engineShare*(0.15+0.85*r*r);
        extra.light=extra.engine;
        if(r>0.97 && throttle>0.8 && (now/62)%2) extra.heavy=engineShare*0.35;
    }
    // Braking, on the heavy motor: BRAKE x 0.6 x brake x min(1, speed / 20 m/s); a wheel turning at
    // under 60% of the car's speed while braking hard (a lock, or ABS working) adds a 12 Hz pulse.
    if(brakeShare>0.0 && brake>0.05 && speed>1.0) {
        extra.brake=brakeShare*0.6*brake*std::min(1.0,speed/20.0);
        double slowest=1e9;
        for(int i=WheelFirst;i<=WheelLast;++i) slowest=std::min(slowest,std::fabs(Value(f,floats,i)));
        if(brake>0.2 && speed>3.0 && slowest<0.6*speed) {
            extra.locked=true;
            const double pulse=brakeShare*((now/40)%2 ? 1.0 : 0.35);
            extra.brake=std::max(extra.brake,pulse);
            extra.light=std::max(extra.light,pulse*0.8);
        }
        extra.heavy=std::max(extra.heavy,extra.brake);
    }
    return extra;
}

// A decimal from at (digits only, no sign or spaces) within low..high; at moves past it.
inline bool Number(const wchar_t*& at,long low,long high,long& value) {
    if(!at || *at<L'0' || *at>L'9') return false;
    wchar_t* end{};
    value=wcstol(at,&end,10);
    if(end==at || value<low || value>high) return false;
    at=end;
    return true;
}
// DIRT3VR_RUMBLE: "PERCENT", 100-400.
inline bool ParseStrength(const wchar_t* text,double& strength) {
    long value{};
    if(!Number(text,100,400,value) || *text) return false;
    strength=value/100.0;
    return true;
}
// DIRT3VR_RUMBLE_FX: "ENGINE,BRAKE,PORT,session|own", 0-100 percent each.
struct Telemetry { double engine{},brake{}; unsigned short port{}; bool session{}; };
inline bool ParseTelemetry(const wchar_t* text,Telemetry& telemetry) {
    long engine{},brake{},port{};
    if(!Number(text,0,100,engine) || *text++!=L',' || !Number(text,0,100,brake) || *text++!=L',' ||
       !Number(text,1,65535,port) || *text++!=L',') return false;
    const bool session=!wcscmp(text,L"session");
    if(!session && wcscmp(text,L"own")) return false;
    telemetry={engine/100.0,brake/100.0,static_cast<unsigned short>(port),session};
    return true;
}

// Whether the launcher asked for anything (DIRT3VR_RUMBLE or DIRT3VR_RUMBLE_FX).
bool Requested();
// Installs once, after the supported-exe check; the hooks stay for the process.
void Install(void (*log)(const char*,...));
}
