#include "../src/SeatMedia.h"
#include <algorithm>
#include <array>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <deque>
#include <memory>
#include <vector>

using namespace SeatMedia;
static void check(bool valid, const char* message) {
    if (!valid) { std::fprintf(stderr, "FAIL %s\n", message); std::exit(1); }
}

static void cursorTest() {
    // Replay new desktop frames, cursor moves, shape changes and hide/show.
    // The full redraw is the reference for every individual output pixel.
    constexpr int width = 64, height = 32;
    using Screen = std::array<int, width * height>;
    Screen frame{}, display{}, saved{};
    Area previous{};
    for (int i = 0; i < 1500; ++i) {
        const int x = i * 7 % 87 - 15, y = i * 13 % 47 - 8;
        const int w = 3 + i % 11, h = 2 + i % 7;
        const bool visible = i % 8 != 0, fresh = i % 5 == 0;
        if (fresh) frame.fill(i + 1);
        auto now = visible ? clip(x, y, w, h, width, height) : Area{};
        auto p = plan(fresh, previous, now);
        Screen expected = frame;
        auto copy = [&](Screen& dst, const Screen& src, Area patch) {
            check(patch.x + patch.w <= unsigned(width) && patch.y + patch.h <= unsigned(height), "copy clipped");
            for (unsigned j = patch.y; j < patch.y + patch.h; ++j)
                std::copy_n(&src[j * width + patch.x], patch.w, &dst[j * width + patch.x]);
        };
        if (p.replace) display = frame;
        if (p.restore.w) copy(display, saved, p.restore);
        if (p.save.w) copy(saved, display, p.save);
        for (int row = 0; row < height; ++row) for (int col = 0; col < width; ++col)
            if (visible && col >= x && row >= y && col < x + w && row < y + h) {
                int at = row * width + col;
                expected[at] = -expected[at];
                if (p.save.w) display[at] = -display[at];
            }
        previous = p.save;
        check(expected == display, "same pixels after cursor update");
    }
    check(clip(-2147483647, -2147483647, 25, 30, 1920, 1080).w == 0, "extreme negative position");
    check(clip(2147483647, 0, 400, 7, 1920, 1080).w == 0, "extreme positive position");
    constexpr unsigned full = 1920 * 1080 * 4;
    Area a = clip(50, 80, 41, 39, 1920, 1080), b = clip(55, 87, 41, 39, 1920, 1080);
    auto bytes = [=](Plan p) { return (p.replace ? full : 0u) +
        4 * (p.restore.w * p.restore.h + p.save.w * p.save.h); };
    check(bytes(plan(true, a, {})) == full, "direct hidden-cursor copy");
    check(bytes(plan(true, a, b)) < 2 * full, "no second full-frame copy");
    check(bytes(plan(false, a, b)) < full / 100, "cursor-only region copies");
    check(bytes(plan(false, {}, {})) == 0, "hidden cursor idle");
    std::printf("1080p sender copy bytes, old -> lab. Hidden %u -> %u, cursor-only %u -> %u\n",
        2 * full, bytes(plan(true, {}, {})), full, bytes(plan(false, a, b)));
}

static void soundTest() {
    AudioPacket packet;
    for (uint32_t frames : {480u, 21u, 0u, 1u, 960u, 48000u}) {
        std::vector<float> samples(size_t(frames) * Ways);
        for (size_t i = 0; i < samples.size(); ++i) samples[i] = float(i) - 0.75f;
        packet.set(frames, samples.data());
        packet.scale(0.5f);
        for (auto& v : samples) v *= 0.5f;
        auto data = static_cast<const unsigned char*>(packet.data());
        check(packet.bytes() == 4 + samples.size() * 4, "packet size");
        check(std::memcmp(data, &frames, 4) == 0, "packet header");
        check(!frames || std::memcmp(data + 4, samples.data(), samples.size() * 4) == 0, "PCM and stereo order");
        packet.set(frames, nullptr);
        data = static_cast<const unsigned char*>(packet.data());
        check(std::all_of(data + 4, data + packet.bytes(), [](unsigned char b) {return b == 0;}), "silent packet");
    }
    check(captureWait(false, 0, 100, 100) == 1000, "idle wait until endpoint check");
    check(captureWait(true, 100, 100, 100) == 41, "quiet transition deadline");
    check(captureWait(true, 100, 0, 140) == 1, "late capture");
    check(captureWait(false, 100, 100, 1111) == 0, "overdue endpoint check");
    auto q = std::make_unique<Queue>();
    std::vector<float> input(Rate * Ways, 1.0f), output(3000 * Ways);
    const int beat = 480;
    q->put(input.data(), beat);
    q->take(output.data(), beat);
    check(std::all_of(output.begin(), output.begin() + beat * Ways, [](float f) {return f == 0;}), "startup silence");
    q->put(input.data(), 2 * beat);
    q->take(output.data(), beat);
    check(output[0] == 1 && output[959] == 1, "startup playback");
    q->take(output.data(), beat * 2);
    check(output[0] == 1 && output[575 * Ways] == 0 && output[959 * Ways] == 0, "gap fade and silence");
    q->put(input.data(), beat * 5);
    check(q->cushion() == 15 && q->gaps == 1, "adaptive reserve");
    q->take(output.data(), beat);
    q->take(output.data(), 1800);
    q->rest();
    q->put(input.data(), beat);
    check(q->cushion() == 15, "intentional silence");
    for (int j = 0; j < 20; ++j) {
        std::fill(input.begin(), input.end(), float(j));
        q->put(input.data(), Rate);
    }
    q->take(output.data(), beat);
    check(output[0] == 19 && output[959] == 19, "latest packet after long playback stall");
    // Stable stream with a slow consumer. A burst pushes excess audio out,
    // then the one-frame resampler takes over as the clocks drift.
    q->put(input.data(), 8000);
    q->take(output.data(), beat);
    check(q->jumps > 0, "latency bound");
    q->put(input.data(), beat);
    for (int n = 0; n < 201; ++n) {
        q->put(input.data(), beat);
        q->take(output.data(), beat);
        check(output[0] == 19 && output[959] == 19, "interpolation continuity");
    }
    check(q->trims > 0, "drift correction");
}

// Reproduce the original MSVC deque path on the same steady 10 ms packets.
// These timings measure the queue only. They are not an end-to-end CPU test.
static void queueBenchmark() {
    constexpr int packets = 2000, beat = 480, count = beat * Ways;
    using Packet = std::array<float, count>;
    std::vector<Packet> oldOutput(packets), labOutput(packets);
    Packet input{};
    auto begin = std::chrono::steady_clock::now();
    std::deque<float> old(12 * Ms * Ways, 0);
    for (int n = 0; n < packets; ++n) {
        input.fill(float(n + 1));
        old.insert(old.end(), input.begin(), input.end());
        for (int i = 0; i < count; ++i) oldOutput[n][i] = old[i];
        old.erase(old.begin(), old.begin() + count);
    }
    auto middle = std::chrono::steady_clock::now();
    auto q = std::make_unique<Queue>();
    std::array<float, 12 * Ms * Ways> silence{};
    q->put(silence.data(), 12 * Ms);
    for (int n = 0; n < packets; ++n) {
        input.fill(float(n + 1));
        q->put(input.data(), beat);
        q->take(labOutput[n].data(), beat);
    }
    auto end = std::chrono::steady_clock::now();
    check(oldOutput == labOutput, "steady stereo stream matches baseline");
    std::printf("%d stereo packets. Deque %.2f ms, lab queue %.2f ms\n", packets,
        std::chrono::duration<double, std::milli>(middle - begin).count(),
        std::chrono::duration<double, std::milli>(end - middle).count());
}

int main() {
    cursorTest();
    soundTest();
    queueBenchmark();
    std::puts("Media tests passed.");
}
