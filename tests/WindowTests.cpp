#include "../src/SeatWindows.h"
#include <cstdio>

int main() {
    int failures = 0;
    auto expect = [&](RECT at, RECT want) {
        if (!EqualRect(&at, &want)) {
            printf("FAIL: got %ld %ld %ld %ld\n", at.left, at.top, at.right, at.bottom);
            ++failures;
        }
    };
    using SeatWindows::fit;
    const RECT left{-1920, 100, 0, 1180}, main{0, 40, 1600, 900};
    expect(fit({-1900, 180, -1000, 680}, left, main), {20, 120, 920, 620});
    expect(fit({-500, 700, 0, 1180}, left, main), {1100, 420, 1600, 900});
    expect(fit({-1928, 92, 8, 1188}, left, main), main);
    expect(fit({5, 65, 405, 665}, main, left), {-1915, 125, -1515, 725});
    SeatWindows::WindowEvents events;
    for (int i = 0; i < 1000; i++) events.record(EVENT_OBJECT_REORDER, false, 100);
    if (!events.takeCover() || events.takeCover()) ++failures;
    if (!events.takeSweep(100) || events.takeSweep(200)) ++failures;
    events.record(EVENT_OBJECT_SHOW, true, 250);
    events.record(EVENT_SYSTEM_FOREGROUND, true, 400);
    if (!events.takeCover() || events.takeCover()) ++failures;
    if (events.takeSweep(429) || !events.takeSweep(430) || events.takeSweep(431)) ++failures;
    events.record(EVENT_SYSTEM_MOVESIZEEND, true, 500);
    if (events.takeCover() || !events.takeSweep(680) || !events.takeSweep(15680)) ++failures;
    if (!failures) puts("Window placement tests passed.");
    return failures;
}
