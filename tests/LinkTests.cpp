// No network, Windows sign-in, input injection or display changes. Exercise the
// real link callbacks on a local FreeRDP context before any connection attempt.
#include <freerdp/freerdp.h>
#include <freerdp/gdi/gdi.h>
#include <freerdp/gdi/bitmap.h>
#include <freerdp/gdi/dc.h>
#include <cstdio>
#include <cstdlib>

static void check(bool valid, const char* message) {
    if (!valid) { fprintf(stderr, "%s\n", message); exit(2); }
}

// gdi_init needs the cache created during RDP negotiation. Intercept just
// that call and measure the same FreeRDP bitmap allocation in isolation.
static size_t bitmapBytes;
static BOOL testGdiInit(freerdp* instance, UINT32 format) {
    auto settings = instance->context->settings;
    auto dc = gdi_GetDC();
    check(dc != nullptr, "No GDI device context");
    dc->format = format;
    auto bm = gdi_CreateCompatibleBitmap(dc,
        freerdp_settings_get_uint32(settings, FreeRDP_DesktopWidth),
        freerdp_settings_get_uint32(settings, FreeRDP_DesktopHeight));
    check(bm && bm->data, "No primary bitmap");
    bitmapBytes = size_t(bm->scanline) * bm->height;
    gdi_DeleteObject(reinterpret_cast<HGDIOBJECT>(bm));
    gdi_DeleteDC(dc);
    return TRUE;
}

static int samples;
static BOOL countSample(LARGE_INTEGER* value) {
    value->QuadPart = ++samples;
    return TRUE;
}
#define QueryPerformanceCounter countSample
#define gdi_init testGdiInit
#include "../src/seatlink.cpp"
#undef gdi_init
#undef QueryPerformanceCounter

static void framebuffers(UINT32 width, UINT32 height) {
    auto s = link->settings;
    check(freerdp_settings_set_uint32(s, FreeRDP_DesktopWidth, width) &&
          freerdp_settings_set_uint32(s, FreeRDP_DesktopHeight, height), "Set mode");
    auto connect = [&](const char* options, BOOL gfx, BOOL disableDecoding) {
        tune = options;
        bitmapBytes = 0;
        check(freerdp_settings_set_bool(s, FreeRDP_SupportGraphicsPipeline, gfx) &&
              freerdp_settings_set_bool(s, FreeRDP_DeactivateClientDecoding, disableDecoding),
              "Set mode flags");
        check(ready(link->instance), "Post-connect callback");
        return bitmapBytes;
    };
    const size_t bytes = size_t(width) * height * 4;
    check(connect("see=1", TRUE, FALSE) == bytes, "Diagnostic mode needs GDI");
    check(connect("see=1", TRUE, TRUE) == bytes, "Diagnostic override needs GDI");
    check(connect("", FALSE, TRUE) == bytes, "Legacy mode needs GDI");
    check(connect("", TRUE, FALSE) == bytes, "Decoder needs GDI");
    check(connect("gdi=1", TRUE, TRUE) == bytes, "GDI fallback");
    check(connect("", TRUE, TRUE) == 0, "Headless link allocated a primary bitmap");
    check(!link->gdi && link->update->DesktopResize(link), "Resize without a GDI framebuffer");
    BITMAP_UPDATE bitmap{};
    PALETTE_UPDATE palette{};
    check(link->update->BitmapUpdate && link->update->BitmapUpdate(link, &bitmap), "Slow-path bitmap");
    check(link->update->Palette && link->update->Palette(link, &palette), "Slow-path palette");
    check(link->update->SetKeyboardIndicators(link, 2) && lit == 2, "Keyboard indicators");
    printf("%ux%u GDI bitmap %zu bytes, headless %zu bytes\n", width, height, bytes, bitmapBytes);
}

int main() {
    SetPriorityClass(GetCurrentProcess(), BELOW_NORMAL_PRIORITY_CLASS);
    journal = fopen("NUL", "w");
    RDP_CLIENT_ENTRY_POINTS e{};
    e.Version = RDP_CLIENT_INTERFACE_VERSION;
    e.Size = sizeof(RDP_CLIENT_ENTRY_POINTS_V1);
    e.ContextSize = sizeof(rdpClientContext);
    link = freerdp_client_context_new(&e);
    check(journal && link && link->update, "Offline context");
    framebuffers(1920, 1080);
    framebuffers(3840, 2160);

    check(freerdp_settings_set_bool(link->settings, FreeRDP_SynchronousDynamicChannels, FALSE), "Async DVC");
    RdpgfxClientContext gfx{};
    ChannelConnectedEventArgs channel{};
    channel.name = RDPGFX_DVC_CHANNEL_NAME;
    channel.pInterface = &gfx;
    opened(nullptr, &channel);
    BOOL advertise = TRUE, ack = FALSE;
    check(gfx.OnOpen && gfx.OnOpen(&gfx, &advertise, &ack) == CHANNEL_RC_OK && ack, "Frame acknowledgements");
    check(gfx.EndFrame && gfx.EndFrame(&gfx, nullptr) == CHANNEL_RC_OK, "Frame pacing callback");
    check(freerdp_settings_set_bool(link->settings, FreeRDP_SynchronousDynamicChannels, TRUE), "Sync DVC");
    gfx = {};
    opened(nullptr, &channel);
    check(!gfx.EndFrame, "Pacing must not block synchronous input");
    gdi_free(link->instance);
    freerdp_client_context_free(link);
    fclose(journal);
    samples = 0;
    for (int i = 0; i < 10000; ++i) { Timed t; }
    check(samples == 0, "Disabled diagnostics sampled performance counters");
    printf("10000 timing scopes with diagnostics off: %d clock samples\n", samples);
    traceSends = true;
    for (int i = 0; i < 10000; ++i) { Timed t; }
    check(samples == 20000 && slowestTicks.load() == 1, "Enabled diagnostics skipped samples");
    printf("10000 timing scopes with diagnostics on: %d clock samples\n", samples);
    return 0;
}
