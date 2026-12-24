#pragma once
#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <string_view>

// The cockpit steering wheel turns as far as the player's own wheel (#c4357d34,
// docs/research/cockpit-wheel-rotation.md), as in GRID Autosport VR (bridge/wheel_rotation.cpp).
// DiRT 3 turns it with a per-car animation clip named "steering": the driver's update sets the clip's
// time to (x + 1) / 2 of its length for a steering of -1 to 1, so full lock is the clip's own angle
// whatever the real wheel's rotation.
//
// DIRT3VR_COCKPIT_WHEEL="<degrees> full": the wheel's matrix gets the real wheel's angle, any number of
// turns. The launcher uses it with the driver hidden (hide_driver.h).
// "<degrees> follow": the clip itself is set to the real wheel's angle, up to the clip's full lock, so
// the driver's arms and hands stay with the wheel in poses the game animates.
namespace dirt3vr::wheelrotation {
inline constexpr uintptr_t setPartRva=0x81c290, setterRva=0x825980, setTimeRva=0x3a2710, evaluateRva=0x81e1d0, posedNodeRva=0x81c240, inputRva=0x3cf8d0;
inline constexpr uintptr_t wheelCallRva=0x8497a9, evaluateCallRva=0x849752, clipCallRva=0x825ac8, driverCallRva=0x85b7e8, filterCallRva=0x848b2a, carRva=0x85b6a0, cameraCarRva=0x72b8da;
struct Site { uintptr_t rva; uint8_t bytes[20]; size_t size; };
// No absolute addresses among them, so they hold wherever the game is loaded.
inline constexpr Site sites[]{
    {setPartRva,{0x55,0x8b,0xec,0x8b,0x45,0x0c,0x56,0x57,0x8b,0x7d,0x08,0x8d,0x34,0xbd},14},
    {setterRva,{0x55,0x8b,0xec,0x83,0xec,0x0c,0x56,0x8b,0xf1,0x8b,0x46,0x24,0x85},13},
    {setTimeRva,{0x55,0x8b,0xec,0x8b,0x51,0x3c,0xf3,0x0f,0x10,0x55,0x08,0x83,0xec,0x08},14},
    {evaluateRva,{0x55,0x8b,0xec,0x56,0x8b,0xf1,0x8b,0x46,0x1c},9},
    {posedNodeRva,{0x55,0x8b,0xec,0x83,0x79,0x0c,0x00,0x74,0x2f,0x56,0x8b,0x75},12},
    {inputRva,{0x55,0x8b,0xec,0x8b,0x45,0x08,0xf3,0x0f,0x10,0x84,0x81,0xf0,0x12,0x00,0x00},15},
    {wheelCallRva,{0xe8,0xe2,0x2a,0xfd,0xff},5},
    // push 0; push player; push 0; mov ecx,anim; call evaluate; mov ecx,[anim+218h]; mov edx,[ecx]
    {evaluateCallRva,{0x6a,0x00,0x50,0x6a,0x00,0x8b,0xce,0xe8,0x72,0x4a,0xfd,0xff,0x8b,0x8e,0x18,0x02,0x00,0x00,0x8b,0x11},20},
    {clipCallRva,{0xe8,0x43,0xcc,0xb7,0xff},5},
    {driverCallRva,{0xe8,0x93,0xa1,0xfc,0xff},5},
    {filterCallRva,{0xe8,0x51,0xce,0xfd,0xff},5},
    // The driver's car: entry [driver+28h] of the race's cars, its vehicle at +30h.
    {carRva,{0x8b,0x46,0x28,0x8b,0x4b,0x08,0x50,0xe8,0x14,0xb5,0xca,0xff,0x8b,0x78,0x30},15},
    // The head camera's car, the same entry: [[camera+108h]+0ch].
    {cameraCarRva,{0x8b,0x8f,0x08,0x01,0x00,0x00,0x85,0xc9,0x0f,0x84,0xff,0x12,0x00,0x00,0x8b,0x51,0x0c},17}};
inline bool SitesMatch(const uint8_t* image) noexcept {
    if(!image) return false;
    for(const auto& site:sites) if(std::memcmp(image+site.rva,site.bytes,site.size)) return false;
    return true;
}

struct Options { int degrees{}; bool follow{}; };
inline constexpr int minimumDegrees=10,maximumDegrees=2520;
inline bool Parse(std::wstring_view text,Options& out) noexcept {
    Options value{}; size_t at{};
    for(;at<text.size() && text[at]>=L'0' && text[at]<=L'9';++at) if((value.degrees=value.degrees*10+(text[at]-L'0'))>maximumDegrees) return false;
    const auto mode=text.substr(at);
    if(!at || value.degrees<minimumDegrees || (mode!=L" full" && mode!=L" follow")) return false;
    value.follow=mode==L" follow"; out=value; return true;
}

// Matrices are a node's local ones: four rows of four floats, row vectors (v * M), the rows its axes.
inline constexpr float pi=3.14159265f;
inline constexpr size_t centreSample=8,sampleCount=2*centreSample+1; // Steering -1 to 1 in eighths.
inline constexpr float SamplePoint(size_t i) noexcept { return (float(i)-float(centreSample))/float(centreSample); }
struct Clip {
    float centre[9]{}; // The wheel's rotation at straight ahead.
    float axis[3]{};   // In the wheel's own space, so that a positive steering turns by a positive angle.
    float fullLock{},otherLock{}; // Radians at x = 1 and -1.
    float angles[sampleCount]{};  // Radians at each SamplePoint: DiRT 3's clips don't turn evenly.
    float bend{};      // The most those stray from straight lines to both locks.
};
namespace detail {
// The turn from the centre pose to m: m * centre^T.
inline void Turn(const float centre[9],const float* m,float out[9]) noexcept {
    for(int r=0;r<3;++r) for(int c=0;c<3;++c) out[r*3+c]=m[r*4]*centre[c*3]+m[r*4+1]*centre[c*3+1]+m[r*4+2]*centre[c*3+2];
}
inline void Skew(const float turn[9],float out[3]) noexcept { // 2 sin(angle) * axis
    out[0]=turn[5]-turn[7]; out[1]=turn[6]-turn[2]; out[2]=turn[1]-turn[3];
}
inline float Angle(const float axis[3],const float turn[9]) noexcept {
    float v[3]; Skew(turn,v);
    return std::atan2(.5f*(v[0]*axis[0]+v[1]*axis[1]+v[2]*axis[2]),.5f*(turn[0]+turn[4]+turn[8]-1.f));
}
inline float Near(float angle,float expected) noexcept { return angle+2*pi*std::round((expected-angle)/(2*pi)); }
}
// Writes the wheel's pose turned by angle; its place (the fourth row) and the fourth column stay.
inline void Turned(const Clip& clip,float angle,float* m) noexcept {
    const float c=std::cos(angle),s=std::sin(angle),t=1.f-c,x=clip.axis[0],y=clip.axis[1],z=clip.axis[2];
    const float turn[9]{t*x*x+c,t*x*y+s*z,t*x*z-s*y, t*x*y-s*z,t*y*y+c,t*y*z+s*x, t*x*z+s*y,t*y*z-s*x,t*z*z+c};
    for(int r=0;r<3;++r) for(int k=0;k<3;++k) m[r*4+k]=turn[r*3]*clip.centre[k]+turn[r*3+1]*clip.centre[3+k]+turn[r*3+2]*clip.centre[6+k];
}
inline float Difference(const float* a,const float* b) noexcept {
    float worst{}; for(int r=0;r<3;++r) for(int k=0;k<3;++k) worst=std::fmax(worst,std::fabs(a[r*4+k]-b[r*4+k])); return worst;
}
inline constexpr float poseTolerance=.02f;
// The clip's angle at steering x, between the sampled ones.
inline float ClipAngle(const float (&angles)[sampleCount],float x) noexcept {
    const float at=(std::clamp(x,-1.f,1.f)+1.f)*float(centreSample);
    const size_t i=std::min(size_t(at),sampleCount-2);
    return angles[i]+(angles[i+1]-angles[i])*(at-float(i));
}
// The angle a pose of the clip near steering x is at.
inline float PoseAngle(const Clip& clip,float x,const float* pose) noexcept {
    float turn[9]; detail::Turn(clip.centre,pose,turn);
    return detail::Near(detail::Angle(clip.axis,turn),ClipAngle(clip.angles,x));
}
// The clip from the wheel's matrices at each SamplePoint. False unless every one is a turn about one fixed axis.
inline bool Learn(const float (&poses)[sampleCount][16],Clip& out) noexcept {
    Clip clip;
    for(const auto& pose:poses) for(const float value:pose) if(!std::isfinite(value)) return false;
    for(int r=0;r<3;++r) for(int k=0;k<3;++k) clip.centre[r*3+k]=poses[centreSample][r*4+k];
    // The axis is clearest a quarter turn from the centre: the first poses up to there.
    float turn[9],length{};
    for(size_t i=centreSample+1;i<sampleCount;++i) {
        float v[3]; detail::Turn(clip.centre,poses[i],turn); detail::Skew(turn,v);
        const float now=std::sqrt(v[0]*v[0]+v[1]*v[1]+v[2]*v[2]);
        if(now>length) { length=now; for(int k=0;k<3;++k) clip.axis[k]=v[k]/now; }
        else if(length>=.3f) break;
    }
    if(length<.3f) return false;
    // Step by step from the centre, so a clip of more than half a turn is followed past it.
    auto& angles=clip.angles;
    for(const int side:{1,-1}) for(size_t step=1;step<=centreSample;++step) {
        const auto at=[&](size_t n) -> float& { return angles[side>0 ? centreSample+n : centreSample-n]; };
        detail::Turn(clip.centre,poses[side>0 ? centreSample+step : centreSample-step],turn);
        at(step)=detail::Near(detail::Angle(clip.axis,turn),step==1 ? 0.f : 2*at(step-1)-at(step-2));
    }
    if(angles[sampleCount-1]<0) { for(auto& value:clip.axis) value=-value; for(auto& angle:angles) angle=-angle; }
    clip.fullLock=angles[sampleCount-1]; clip.otherLock=angles[0];
    // Turning the other way must take it about as far to the other side.
    if(!(clip.fullLock>.2f && clip.fullLock<4*pi) || std::fabs(clip.otherLock+clip.fullLock)>.5f*clip.fullLock) return false;
    for(size_t i=0;i<sampleCount;++i) {
        float rebuilt[16]{}; Turned(clip,angles[i],rebuilt);
        if(Difference(rebuilt,poses[i])>poseTolerance) return false;
        const float x=SamplePoint(i);
        clip.bend=std::fmax(clip.bend,std::fabs(angles[i]-(x>=0 ? clip.fullLock*x : -clip.otherLock*x)));
    }
    out=clip; return true;
}
// Whether the game's own pose at steering x is this clip's: another car's clip can take its place in memory.
inline bool Matches(const Clip& clip,float x,const float* pose) noexcept {
    if(!(clip.fullLock>0)) return false;
    float rebuilt[16]{}; const float angle=PoseAngle(clip,x,pose);
    Turned(clip,angle,rebuilt);
    return Difference(rebuilt,pose)<=poseTolerance && std::fabs(angle-ClipAngle(clip.angles,x))<=clip.bend+.1f;
}
// The real wheel's angle (radians) for the game's steering input.
inline float WheelAngle(float input,int degrees) noexcept { return std::clamp(input,-1.f,1.f)*float(degrees)*pi/360.f; }
// The steering that sets the clip to that angle, held at the clip's own locks.
inline float ClipSteering(float input,int degrees,const float (&angles)[sampleCount]) noexcept {
    const float angle=WheelAngle(input,degrees);
    if(angle>=angles[sampleCount-1]) return 1;
    if(angle<=angles[0]) return -1;
    bool rising=true; for(size_t i=1;i<sampleCount;++i) rising=rising && angles[i]>angles[i-1];
    // A clip that turns back on its way has no one steering for an angle: straight lines to the locks then.
    if(!rising) return angle>=0 ? angle/angles[sampleCount-1] : -angle/angles[0];
    size_t i=1; while(angles[i]<angle) ++i;
    return SamplePoint(i-1)+(angle-angles[i-1])/(angles[i]-angles[i-1])/float(centreSample);
}

// The launcher's request (DIRT3VR_COCKPIT_WHEEL); false without a valid one.
bool Requested(Options& options);
// Caller must first verify the supported executable profile, as for the other native features.
bool Install(const Options& options,void (*log)(const char*,...));
}
