// Controller rumble (#91571fbe); what it does and why is in rumble.h.
//
// Hooks. XInputSetState and sendto are the game exe's own import slots (pe_imports.h), so other
// modules' calls (overlays, SimHub plugins) pass untouched. XInputGetState already has an owner,
// the seat menu's filter (seat_input.cpp), whose detour tells this file about each game read.
//
// Keeping the motors current. GRID Autosport calls XInputSetState every frame. Should DiRT 3 call
// it less often (only on changes, or not in the pause menu), a motor would keep whatever was sent
// last, engine rumble included. So each game read of a pad also checks that pad: when the game
// hasn't sent for 100 ms and the mix of its last rumble and the engine and braking rumble now
// differs from what the motors have, DiRT3VR sends that mix itself. A pad the game never vibrates
// (its vibration option off, say) counts as the game sending nothing, so a pad driven with still
// gets engine and braking rumble. The 10 s log line counts those sends, which shows DiRT 3's own
// cadence.
//
// The log (native-<pid>.log, on in every launcher session that installs the renderer): the
// configuration and each hook, the first send to each controller with its result (1167: no
// controller there), the first telemetry packet with its size and engine range, then for each
// 10 s in which a controller vibrated, got engine or braking rumble or failed: sends, how many
// vibrated, each motor's peak and average while on as the game sent them (0-65535, before the
// strength; left is the heavy motor), the engine and braking peaks, locks, packets, failures,
// DiRT3VR's own sends and whether it is in use.
#include <winsock2.h>
#include "rumble.h"
#include "pe_imports.h"
#include "seat_input.h"
#include <atomic>
#include <cstdint>
#include <cstring>
#include <mutex>

namespace dirt3vr::rumble {
namespace {
using SetStateFn=DWORD (WINAPI*)(DWORD,XINPUT_VIBRATION*);
using SendToFn=int (WINAPI*)(SOCKET,const char*,int,int,const sockaddr*,int);
SetStateFn stockSetState{};
SendToFn stockSendTo{};
void (*logLine)(const char*,...){};

double strength=1.0;      // the game's rumble, g
Telemetry telemetry;      // engine and braking; port 0 without them

// Controllers in use: the game's own rumble reached it, or its input moved lately.
std::atomic<bool> gameRumbled[XUSER_MAX_COUNT];
std::atomic<ULONGLONG> lastInput[XUSER_MAX_COUNT];

// The latest telemetry packet, written on the game's network thread.
SRWLOCK telemetryLock=SRWLOCK_INIT;
float packet[PacketFloats];
int packetFloats;
ULONGLONG received,timeMoved;
EngineRange range;
std::atomic<unsigned> packets;

uint16_t Port(const sockaddr_in& address) { return static_cast<uint16_t>((address.sin_port>>8)|(address.sin_port<<8)); }

int WINAPI ObservedSendTo(SOCKET socket,const char* buffer,int length,int flags,const sockaddr* to,int toLength) {
    if(to && toLength>=int(sizeof(sockaddr_in)) && to->sa_family==AF_INET && buffer && length>=0 &&
       Port(*reinterpret_cast<const sockaddr_in*>(to))==telemetry.port) {
        if(length>=UsedFloats*4) {
            const ULONGLONG now=GetTickCount64();
            const int floats=std::min(length/4,PacketFloats);
            float next[PacketFloats]{};
            std::memcpy(next,buffer,size_t(floats)*4);
            double idle{},max{};
            bool learned{},known{};
            AcquireSRWLockExclusive(&telemetryLock);
            if(next[Time]!=packet[Time]) timeMoved=now;
            std::memcpy(packet,next,sizeof(packet));
            packetFloats=floats; received=now;
            range.Observe(next,floats);
            known=range.Range(next,floats,idle,max,learned);
            ReleaseSRWLockExclusive(&telemetryLock);
            if(++packets==1 && logLine)
                logLine("Rumble telemetry: first packet on port %u (%s), %d bytes, time=%.2f speed=%.1f, engine rate=%.1f max=%.1f idle=%.1f (%s), gears=%.0f",
                        unsigned(telemetry.port),telemetry.session ? "the session's, kept on this PC" : "the player's own, passed on",
                        length,Value(next,floats,Time),Value(next,floats,Speed),Value(next,floats,EngineRate),max,idle,
                        !known ? "not known yet" : learned ? "learned while driving" : "from the packet",Value(next,floats,Gears));
        } else {
            static std::atomic<bool> told;
            if(!told.exchange(true) && logLine)
                logLine("Rumble telemetry: %d-byte packets on port %u; engine and braking rumble need extradata=\"3\" (264 bytes)",length,unsigned(telemetry.port));
        }
        if(telemetry.session) return length;
    }
    return stockSendTo(socket,buffer,length,flags,to,toLength);
}

Extra ExtraNow(ULONGLONG now) {
    if(!telemetry.port || (telemetry.engine<=0.0 && telemetry.brake<=0.0)) return {};
    float f[PacketFloats];
    int floats;
    ULONGLONG at,moved;
    EngineRange known;
    AcquireSRWLockShared(&telemetryLock);
    std::memcpy(f,packet,sizeof(f));
    floats=packetFloats; at=received; moved=timeMoved; known=range;
    ReleaseSRWLockShared(&telemetryLock);
    if(!Fresh(now,at,moved)) return {};
    return Effects(f,floats,telemetry.engine,telemetry.brake,known,now);
}

bool InUseNow(DWORD user,ULONGLONG now) {
    return user<XUSER_MAX_COUNT && InUse(gameRumbled[user].load(),lastInput[user].load(),now);
}

// Per controller, under motorLock: what the game sent last (strength applied), what the motors
// have, and the 10 s log window.
struct Motor { WORD gameLeft{},gameRight{},left{},right{}; ULONGLONG gameSent{},checked{}; bool known{},seen{}; };
struct Window { unsigned sends{},on{},failed{},locks{},kept{}; DWORD lastError{}; WORD peakLeft{},peakRight{}; unsigned long long sumLeft{},sumRight{}; double engine{},brake{}; };
SRWLOCK motorLock=SRWLOCK_INIT;
Motor motors[XUSER_MAX_COUNT];
Window windows[XUSER_MAX_COUNT];
ULONGLONG windowStart;
constexpr ULONGLONG KeepAfter=100,KeepEvery=20,WindowLength=10000;

// Caller holds motorLock.
void Record(DWORD user,const Extra& extra,ULONGLONG now) {
    Window& window=windows[user];
    window.engine=std::max(window.engine,extra.engine);
    window.brake=std::max(window.brake,extra.brake);
    if(extra.locked) ++window.locks;
    if(!windowStart) windowStart=now;
    if(now-windowStart<WindowLength) return;
    for(DWORD i=0;i<XUSER_MAX_COUNT;++i) {
        const Window& w=windows[i];
        if(logLine && (w.on || w.engine>0.0 || w.brake>0.0 || (w.failed && w.lastError!=ERROR_DEVICE_NOT_CONNECTED)))
            logLine("Rumble controller %lu, last %.0f s: %u sends, %u vibrating, peak left=%u right=%u, average while on left=%llu right=%llu, "
                    "engine peak=%.0f%% braking peak=%.0f%% (%u locked), telemetry packets=%u, failed=%u (last %lu), kept up by DiRT3VR=%u, strength=%.0f%%, %s",
                    i,(now-windowStart)/1000.0,w.sends,w.on,unsigned(w.peakLeft),unsigned(w.peakRight),
                    w.on ? w.sumLeft/w.on : 0ull,w.on ? w.sumRight/w.on : 0ull,w.engine*100.0,w.brake*100.0,w.locks,
                    packets.load(),w.failed,w.lastError,w.kept,strength*100.0,
                    gameRumbled[i] ? "in use (the game rumbles it)" : InUseNow(i,now) ? "in use (input)" : "not in use");
        windows[i]={};
    }
    windowStart=now;
}

DWORD WINAPI RumbleSetState(DWORD user,XINPUT_VIBRATION* vibration) {
    if(!vibration || user>=XUSER_MAX_COUNT) return stockSetState(user,vibration);
    const ULONGLONG now=GetTickCount64();
    const WORD left=vibration->wLeftMotorSpeed,right=vibration->wRightMotorSpeed;
    if(left || right) gameRumbled[user]=true;
    const Extra extra=InUseNow(user,now) ? ExtraNow(now) : Extra{};
    AcquireSRWLockExclusive(&motorLock);
    Motor& motor=motors[user];
    motor.gameLeft=Boosted(left,strength); motor.gameRight=Boosted(right,strength);
    XINPUT_VIBRATION sent{Mixed(motor.gameLeft,extra.heavy),Mixed(motor.gameRight,extra.light)};
    const DWORD result=stockSetState(user,&sent);
    motor.left=sent.wLeftMotorSpeed; motor.right=sent.wRightMotorSpeed;
    motor.gameSent=motor.checked=now; motor.known=true;
    if(!motor.seen) {
        motor.seen=true;
        if(logLine) logLine("Rumble: the game sends vibration to controller %lu, result=%lu%s",user,result,
                            result==ERROR_SUCCESS ? "" : result==ERROR_DEVICE_NOT_CONNECTED ? " (no controller connected there)" : "");
    }
    Window& window=windows[user];
    ++window.sends;
    if(result!=ERROR_SUCCESS) { ++window.failed; window.lastError=result; }
    if(left || right) {
        ++window.on;
        window.peakLeft=std::max(window.peakLeft,left); window.peakRight=std::max(window.peakRight,right);
        window.sumLeft+=left; window.sumRight+=right;
    }
    Record(user,extra,now);
    ReleaseSRWLockExclusive(&motorLock);
    return result;
}

// Each of the game's pad reads (seat_input.cpp): input stamps the controller in use, and a motor
// the game left alone for a while gets the current mix (see the top of this file).
void ObservedInput(DWORD user,const XINPUT_GAMEPAD& pad) {
    if(user>=XUSER_MAX_COUNT) return;
    const ULONGLONG now=GetTickCount64();
    if(Moved(pad)) lastInput[user]=now;
    if(!stockSetState) return;
    AcquireSRWLockExclusive(&motorLock);
    Motor& motor=motors[user];
    if((!motor.known || now-motor.gameSent>=KeepAfter) && now-motor.checked>=KeepEvery) {
        motor.checked=now;
        const Extra extra=InUseNow(user,now) ? ExtraNow(now) : Extra{};
        XINPUT_VIBRATION sent{Mixed(motor.gameLeft,extra.heavy),Mixed(motor.gameRight,extra.light)};
        if(sent.wLeftMotorSpeed!=motor.left || sent.wRightMotorSpeed!=motor.right) {
            if(stockSetState(user,&sent)==ERROR_SUCCESS) { motor.left=sent.wLeftMotorSpeed; motor.right=sent.wRightMotorSpeed; }
            ++windows[user].kept;
        }
        Record(user,extra,now);
    }
    ReleaseSRWLockExclusive(&motorLock);
}

bool HookGameImport(const char* dll,WORD ordinal,void* replacement,void** original) {
    auto* image=reinterpret_cast<const uint8_t*>(GetModuleHandleW(nullptr));
    return peimports::SwapImportSlot(peimports::FindImportSlot(image,dll,ordinal),replacement,original);
}

bool Variable(const wchar_t* name,wchar_t (&value)[64]) {
    const DWORD length=GetEnvironmentVariableW(name,value,64);
    return length && length<64;
}
}

bool Requested() {
    wchar_t value[64]{};
    return Variable(L"DIRT3VR_RUMBLE",value) || Variable(L"DIRT3VR_RUMBLE_FX",value);
}

void Install(void (*log)(const char*,...)) {
    static std::once_flag once;
    std::call_once(once,[log] {
        logLine=log;
        wchar_t value[64]{};
        if(Variable(L"DIRT3VR_RUMBLE",value) && !ParseStrength(value,strength)) {
            strength=1.0;
            log("Rumble: DIRT3VR_RUMBLE is not 100-400; the game's own rumble strength is kept");
        }
        if(Variable(L"DIRT3VR_RUMBLE_FX",value)) {
            Telemetry requested;
            if(!ParseTelemetry(value,requested)) {
                log("Rumble: DIRT3VR_RUMBLE_FX is not ENGINE,BRAKE,PORT,session|own; no engine or braking rumble");
            } else if(requested.engine>0.0 || requested.brake>0.0) {
                // The SimHub-patched exe imports Winsock as WSmock.dll; the ordinals are the same.
                const char* winsock="ws2_32.dll";
                telemetry=requested;
                bool hooked=HookGameImport(winsock,20,reinterpret_cast<void*>(&ObservedSendTo),reinterpret_cast<void**>(&stockSendTo));
                if(!hooked) {
                    winsock="wsmock.dll";
                    hooked=HookGameImport(winsock,20,reinterpret_cast<void*>(&ObservedSendTo),reinterpret_cast<void**>(&stockSendTo));
                }
                if(!hooked) telemetry={};
                log("Rumble: engine=%.0f%% braking=%.0f%% from the game's motion telemetry on port %u (%s), sendto watched=%d (%s)",
                    requested.engine*100.0,requested.brake*100.0,unsigned(requested.port),
                    requested.session ? "the session's, kept on this PC" : "the player's own",int(hooked),hooked ? winsock : "no game import");
            }
        }
        // Input decides which controller is in use; DiRT3VR's own sends ride on the game's reads too.
        const bool input=seatinput::ObserveXbox(&ObservedInput);
        const bool setState=HookGameImport("xinput1_3.dll",3,reinterpret_cast<void*>(&RumbleSetState),reinterpret_cast<void**>(&stockSetState));
        log("Rumble: XInputSetState watched=%d strength=%.0f%%, controller input watched=%d (engine and braking rumble only for a controller in use)",
            int(setState),strength*100.0,int(input));
    });
}
}
