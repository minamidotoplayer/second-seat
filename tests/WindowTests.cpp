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
    if (!failures) puts("Window placement tests passed.");
    return failures;
}
