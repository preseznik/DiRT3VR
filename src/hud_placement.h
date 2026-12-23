#pragma once
#include <algorithm>
#include <charconv>
#include <cmath>
#include <string_view>
#include <system_error>

namespace dirt3vr {
// The VR HUD panel's placement the launcher passes (#3652b9aa), as in DiRT2VR: DIRT3VR_HUD_DISTANCE
// in metres ("2.5", invariant format) and DIRT3VR_HUD_FOLLOW "1" (the panel follows the view) or
// "0" (fixed where the player recentered). The panel keeps its angular size at any distance, so the
// distance changes only how deep it sits in the scene. GRID Autosport VR's size and offsets (#c22fe735):
// DIRT3VR_HUD_SIZE percent, DIRT3VR_HUD_RIGHT and DIRT3VR_HUD_UP whole centimetres from straight ahead.
// The seat menu's HUD page (seat_menu.h) moves it live.
struct HudPlacement {
    static constexpr float DefaultDistance=2.f,MinDistance=1.f,MaxDistance=5.f;
    static constexpr int MinSize=50,MaxSize=200,MaxRight=100,MinUp=-100,MaxUp=60;
    static constexpr int SizeStep=5; // Percent a press; distance moves 10 cm and the offsets 1 cm.
    float distance=DefaultDistance;
    bool follow{};
    int size=100,right{},up{};
    bool operator==(const HudPlacement&) const=default;
    // Anything but a plain number within 1–5 m keeps the default. from_chars ignores the game's locale.
    static float ParseDistance(std::string_view text) {
        float value{};
        const auto result=std::from_chars(text.data(),text.data()+text.size(),value,std::chars_format::fixed);
        return !text.empty() && result.ec==std::errc{} && result.ptr==text.data()+text.size() && std::isfinite(value) &&
               value>=MinDistance && value<=MaxDistance ? value : DefaultDistance;
    }
    static bool ParseFollow(std::string_view text) { return text=="1"; }
    // A whole number within low–high, else the default.
    static int ParseWhole(std::string_view text,int low,int high,int normal) {
        int value{};
        const auto result=std::from_chars(text.data(),text.data()+text.size(),value);
        return !text.empty() && result.ec==std::errc{} && result.ptr==text.data()+text.size() && value>=low && value<=high ? value : normal;
    }
    // A panel width chosen for the default distance, at this distance.
    float Width(float widthAtDefault) const { return widthAtDefault*distance/DefaultDistance; }
    int Centimetres() const { return int(std::lround(distance*100)); }
    // One press each way (−1, 0 or 1), kept within the limits.
    void Step(int further,int larger,int rightward,int upward) {
        if(further) distance=std::clamp(std::round(distance*10+float(further))/10,MinDistance,MaxDistance);
        size=std::clamp(size+larger*SizeStep,MinSize,MaxSize);
        right=std::clamp(right+rightward,-MaxRight,MaxRight);
        up=std::clamp(up+upward,MinUp,MaxUp);
    }
    // Back to the defaults; whether it follows the view stays the launcher's choice.
    void Reset() { const bool follows=follow; *this={}; follow=follows; }
};
}
