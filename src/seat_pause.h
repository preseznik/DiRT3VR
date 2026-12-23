#pragma once
#include <functional>

namespace dirt3vr::seatpause {
// The open seat menu pauses a single-player race without DiRT 3's pause menu (#df7d3fcd,
// docs/research/seat-pause.md), as DiRT2VR does (src/game_pause.cpp).
//
// DiRT 3's own pause sends BroadcastMessage_Pause (state 1; 2 resumes) to its "game broadcaster",
// except in an online race, and the race stops and starts on it. The pause menu itself (StatePause)
// is a separate step that also replaces the cockpit with its own scene, so it's never entered here.
// The message goes out from StatePauseMonitor's own update, the game's thread for it, which runs only
// during a race. If DiRT 3 pauses by itself meanwhile (its pause button, focus loss), the pause is
// its own from then on: Continue resumes the race, not the seat menu.

// menuOpen is asked on the game's update thread and must be thread safe. False leaves DiRT 3 as it
// is (another executable, a failed hook, or DIRT3VR_SEAT_PAUSE=0): the race runs on under the menu.
// monitor: the seat moves DiRT 3's own head camera there, which stands still with the race, so the
// paused view is updated for each seat change. In VR the renderer places the eyes itself.
bool Install(std::function<bool()> menuOpen,bool monitor,void (*log)(const char*,...));
// Whether the seat menu holds the race paused now (the panel says so). Any thread.
bool Active() noexcept;
}
