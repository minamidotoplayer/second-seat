#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <winpr/stream.h>
#include <cstdio>
#include <algorithm>
#include <vector>
#include <cstdlib>
#include <cstring>

static void check(bool valid) {
    if (!valid) { puts("Invalid stream or reassembled message"); exit(2); }
}

// Supply the same 1,600-byte DVC packets to both configurations. Observe the
// actual capacity of live WinPR streams rather than inferring it from RSS.
static size_t run(bool separate, int depth) {
    auto pool = StreamPool_New(TRUE, 10);
    auto messages = separate ? StreamPool_New(TRUE, 1600) : pool;
    check(pool && messages);
    std::vector<wStream*> queue(depth);
    const int part = 1596, pieces = 725;
    std::vector<BYTE> ref(part * pieces);
    for (size_t n = 0; n < ref.size(); n++) ref[n] = BYTE(n % 251);
    size_t maxBytes = 0;
    for (int repeat = 0; repeat < depth + 12; repeat++) {
        // An incoming message is still being assembled when the next burst
        // arrives. Free fragments are recycled before the assembly buffer.
        auto message = StreamPool_Take(messages, 1600);
        check(message);
        for (auto& packet : queue) {
            packet = StreamPool_Take(pool, 1600);
            check(packet && Stream_Capacity(packet) >= 1600);
        }
        for (int p = 0; p < pieces; p++) {
            auto data = Stream_Buffer(queue[p % depth]) + 4;
            memcpy(data, ref.data() + p * part, part);
            check(Stream_EnsureRemainingCapacity(message, part));
            Stream_Write(message, data, part);
        }
        check(Stream_GetPosition(message) == ref.size());
        check(memcmp(Stream_Buffer(message), ref.data(), ref.size()) == 0);
        size_t retained = Stream_Capacity(message);
        for (auto packet : queue) {
            retained += Stream_Capacity(packet);
            Stream_Release(packet);
        }
        maxBytes = (std::max)(maxBytes, retained);
        Stream_Release(message);
    }
    printf("%s queue=%d payload=%zu KiB total stream capacity=%.2f MiB\n",
           separate ? "separate" : "shared", depth, ref.size() / 1024, maxBytes / 1048576.);
    if (separate) StreamPool_Free(messages);
    StreamPool_Free(pool);
    return maxBytes;
}

int main() {
    SetPriorityClass(GetCurrentProcess(), BELOW_NORMAL_PRIORITY_CLASS);
    for (int d : {4, 24, 64}) {
        auto shared = run(false, d), separate = run(true, d);
        // If a future WinPR release also fixes the shared case, equality is fine.
        if (separate > 3 * 1024 * 1024 || separate > shared) return 1;
    }
    return 0;
}
