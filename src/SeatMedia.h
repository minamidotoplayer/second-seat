#pragma once
#include <algorithm>
#include <atomic>
#include <climits>
#include <cstdint>
#include <cstring>
#include <mutex>
#include <vector>

namespace SeatMedia {
struct Area { unsigned x = 0, y = 0, w = 0, h = 0; };

// Desktop Duplication can report a cursor partially outside the output.
// Widen before adding so a negative position never wraps to a GPU coordinate.
inline Area clip(int x, int y, int w, int h, unsigned width, unsigned height) {
    auto left = (unsigned)std::max(0, x), top = (unsigned)std::max(0, y);
    auto right = std::min<int64_t>(width, int64_t(x) + w);
    auto bottom = std::min<int64_t>(height, int64_t(y) + h);
    if (right <= left || bottom <= top) return {};
    return {left, top, unsigned(right - left), unsigned(bottom - top)};
}

struct Plan { bool replace; Area restore, save; };
inline Plan plan(bool desktop, Area previous, Area next) {
    return {desktop, desktop ? Area{} : previous, next};
}

// WASAPI events wake the capture thread as soon as samples arrive.
// A timeout still sends the end-of-sound marker and rechecks the endpoint.
constexpr uint64_t Quiet = 40;
inline unsigned captureWait(bool sounding, uint64_t last, uint64_t checked, uint64_t now) {
    auto due = checked + 1000;
    if (sounding) due = std::min(due, last + Quiet + 1);
    return now >= due ? 0u : unsigned(due - now);
}

constexpr int Rate = 48000, Ways = 2, Ms = Rate / 1000;

// Keep the byte-stream format (one 32-bit count, followed by float samples)
// but write both parts together. The first slot is only accessed as bytes.
class AudioPacket {
    std::vector<float> wire;
public:
    static_assert(sizeof(float) == sizeof(uint32_t));
    void set(uint32_t frames, const float* samples) {
        const auto count = size_t(frames) * Ways;
        wire.resize(1 + count);
        std::memcpy(wire.data(), &frames, sizeof(frames));
        if (samples) std::copy_n(samples, count, wire.data() + 1);
        else std::fill_n(wire.data() + 1, count, 0.0f);
    }
    void scale(float gain) {
        if (gain != 1.0f)
            for (size_t i = 1; i < wire.size(); ++i) wire[i] *= gain;
    }
    const void* data() const { return wire.data(); }
    uint32_t bytes() const { return uint32_t(wire.size() * sizeof(float)); }
};

// Keep the playback reserve and drift correction independent of the storage.
// Data stays contiguous. Compact only when the tail reaches the end. A failed
// endpoint cannot accumulate an unlimited backlog while the listener runs.
class Queue {
    std::mutex door;
    float sound[Rate * Ways];
    int head = 0, count = 0;
    bool playing = false, starved = false;
    int spare = 12 * Ms, lowest = INT_MAX, beats = 0, step = 0;
    static constexpr int Most = 40 * Ms;
    void drop(int frames) { head += frames; count -= frames; }

public:
    std::atomic<int> gaps{0}, jumps{0}, trims{0};

    void put(const float* s, int frames) {
        if (frames <= 0 || frames > Rate) return;
        std::lock_guard<std::mutex> in(door);
        if (starved && !playing) { spare = std::min(Most, spare + 3 * Ms); gaps++; }
        starved = false;
        if (count + frames > Rate) drop(count + frames - Rate);
        if (head + count + frames > Rate) {
            if (count) std::memmove(sound, sound + head * Ways, size_t(count) * Ways * sizeof(float));
            head = 0;
        }
        std::copy_n(s, frames * Ways, sound + (head + count) * Ways);
        count += frames;
    }

    void rest() { std::lock_guard<std::mutex> in(door); starved = false; }
    int cushion() { std::lock_guard<std::mutex> in(door); return spare / Ms; }

    void take(float* out, int need) {
        std::lock_guard<std::mutex> in(door);
        int got = 0;
        if (!playing && count >= need + spare) {
            playing = true; lowest = INT_MAX; beats = step = 0;
            drop(count - need - spare);
        }
        if (playing) {
            if (count - need > spare + 60 * Ms) { drop(count - need - spare); jumps++; }
            const float* src = sound + head * Ways;
            if (count <= need) {
                got = count;
                std::copy_n(src, got * Ways, out);
                head = count = 0; playing = false; starved = true;
                for (int i = 0, fade = std::min(got, Ms); i < fade; i++)
                    for (int w = 0; w < Ways; w++)
                        out[(got - 1 - i) * Ways + w] *= (float)i / fade;
            } else {
                got = need;
                if (!step) std::copy_n(src, need * Ways, out);
                else {
                    for (int i = 0; i < need; i++) {
                        const float part = (float)(i + 1) / need;
                        for (int w = 0; w < Ways; w++) {
                            float a = src[i * Ways + w], b = src[std::max(0, i + step) * Ways + w];
                            out[i * Ways + w] = a + (b - a) * part;
                        }
                    }
                    trims++;
                }
                drop(need + step);
                lowest = std::min(lowest, count);
                if (++beats == 100) {
                    step = lowest > spare + 2 * Ms ? 1 : lowest < spare / 2 ? -1 : 0;
                    beats = 0; lowest = INT_MAX;
                }
            }
        }
        std::fill(out + got * Ways, out + need * Ways, 0.0f);
    }
};
}
