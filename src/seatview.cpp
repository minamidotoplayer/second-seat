#include "seat.h"
#include "SeatWindows.h"
#include "SeatMedia.h"
#include <sddl.h>
#include <d3dcompiler.h>
#include <dwmapi.h>
#include <thread>

constexpr auto Frame = L"Global\\SeatLabViewFrame", Ready = L"Global\\SeatLabViewReady", Renewed = L"Global\\SeatLabViewRenewed";
constexpr DWORD Access = DXGI_SHARED_RESOURCE_READ | DXGI_SHARED_RESOURCE_WRITE;

struct AnySeat {
    SECURITY_ATTRIBUTES sa{sizeof(sa)};
    AnySeat() { winrt::check_bool(ConvertStringSecurityDescriptorToSecurityDescriptorW(L"D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;OW)(A;;GA;;;IU)", SDDL_REVISION_1, &sa.lpSecurityDescriptor, nullptr)); }
    ~AnySeat() { LocalFree(sa.lpSecurityDescriptor); }
};

struct Meter {
    const char* name; ULONGLONG due = GetTickCount64() + 1000; int moved = 0, skipped = 0;
    void tick() { if (GetTickCount64() >= due) { note("%s %d skipped %d", name, moved, skipped); moved = skipped = 0; due = GetTickCount64() + 1000; } }
};

template <class F> bool eachAdapter(F&& use) {
    com_ptr<IDXGIFactory1> f; winrt::check_hresult(CreateDXGIFactory1(IID_PPV_ARGS(f.put()))); com_ptr<IDXGIAdapter1> a;
    for (UINT i = 0; f->EnumAdapters1(i, a.put()) == S_OK; i++, a = nullptr) if (use(a)) return true;
    return false;
}

com_ptr<ID3D11Device> deviceOn(com_ptr<IDXGIAdapter1> const& a) {
    com_ptr<ID3D11Device> dev;
    winrt::check_hresult(D3D11CreateDevice(a.get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, dev.put(), nullptr, nullptr));
    return dev;
}

void describe(const char* what, com_ptr<IDXGIAdapter1> const& a) { DXGI_ADAPTER_DESC1 d{}; a->GetDesc1(&d); note("%s on %ls luid %lx", what, d.Description, d.AdapterLuid.LowPart); }

struct Desktop {
    com_ptr<ID3D11Device> dev;
    com_ptr<IDXGIOutputDuplication> dup;
    LUID adapter{};
};

HRESULT duplicate(Desktop& d) {
    HRESULT last = DXGI_ERROR_NOT_FOUND;
    d.dup = nullptr;
    eachAdapter([&](com_ptr<IDXGIAdapter1> const& a) {
        com_ptr<IDXGIOutput> o; if (a->EnumOutputs(0, o.put()) != S_OK) return false;
        // The RDP desktop can still be initializing. Keep its D3D device
        // across retries while the same adapter is healthy.
        DXGI_ADAPTER_DESC1 desc{}; winrt::check_hresult(a->GetDesc1(&desc));
        if (!d.dev || memcmp(&d.adapter, &desc.AdapterLuid, sizeof(LUID)) || FAILED(d.dev->GetDeviceRemovedReason())) {
            d.dev = deviceOn(a);
            d.adapter = desc.AdapterLuid;
        }
        last = o.as<IDXGIOutput1>()->DuplicateOutput(d.dev.get(), d.dup.put());
        if (FAILED(last)) {
            d.dup = nullptr;
            if (last == E_INVALIDARG || last == DXGI_ERROR_INVALID_CALL) d.dev = nullptr;
            return false;
        }
        describe("desktop", a); return true;
    });
    return d.dup ? S_OK : last;
}

class Pointer {
    com_ptr<ID3D11Device> dev; com_ptr<ID3D11DeviceContext> ctx; com_ptr<ID3D11VertexShader> vs; com_ptr<ID3D11PixelShader> ps; com_ptr<ID3D11Buffer> box; com_ptr<ID3D11BlendState> blend;
    com_ptr<ID3D11ShaderResourceView> shape; int w = 0, h = 0; POINT at{}; bool visible = false;

    static com_ptr<ID3DBlob> compile(const char* entry, const char* target) {
        static const char code[] = "float4 box:register(b0);Texture2D t:register(t0);struct V{float4 p:SV_Position;float2 u:T;};"
            "V vs(uint i:SV_VertexID){V v;v.u=float2(i&1,i>>1);v.p=float4(box.xy+v.u*box.zw,0,1);return v;}"
            "float4 ps(V v):SV_Target{uint w,h;t.GetDimensions(w,h);return t.Load(int3(v.u*float2(w,h),0));}";
        com_ptr<ID3DBlob> b; winrt::check_hresult(D3DCompile(code, sizeof code - 1, nullptr, nullptr, nullptr, entry, target, 0, 0, b.put(), nullptr)); return b;
    }

    void reshape(std::vector<BYTE> const& raw, DXGI_OUTDUPL_POINTER_SHAPE_INFO const& i) {
        bool mono = i.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MONOCHROME, masked = i.Type == DXGI_OUTDUPL_POINTER_SHAPE_TYPE_MASKED_COLOR;
        w = i.Width; h = mono ? i.Height / 2 : i.Height; std::vector<UINT32> px(w * h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            UINT32& out = px[y * w + x];
            if (mono) {
                auto bit = [&](int row) { return raw[row * i.Pitch + x / 8] >> (7 - x % 8) & 1; };
                bool keep = bit(y), flip = bit(y + h); out = keep ? flip ? 0xff000000 : 0 : flip ? 0xffffffff : 0xff000000;
            } else {
                memcpy(&out, &raw[y * i.Pitch + x * 4], 4);
                if (masked) out = out >> 24 ? out & 0xffffff ? 0xff000000 : 0 : out | 0xff000000;
            }
        }
        D3D11_TEXTURE2D_DESC td{}; td.Width = w; td.Height = h; td.MipLevels = td.ArraySize = td.SampleDesc.Count = 1; td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        D3D11_SUBRESOURCE_DATA data{px.data(), (UINT)w * 4, 0}; com_ptr<ID3D11Texture2D> t; winrt::check_hresult(dev->CreateTexture2D(&td, &data, t.put()));
        shape = nullptr; winrt::check_hresult(dev->CreateShaderResourceView(t.get(), nullptr, shape.put()));
    }

public:
    Pointer(com_ptr<ID3D11Device> const& d, com_ptr<ID3D11DeviceContext> const& c) : dev(d), ctx(c) {
        static const auto v = compile("vs", "vs_4_0"), p = compile("ps", "ps_4_0");
        winrt::check_hresult(dev->CreateVertexShader(v->GetBufferPointer(), v->GetBufferSize(), nullptr, vs.put())); winrt::check_hresult(dev->CreatePixelShader(p->GetBufferPointer(), p->GetBufferSize(), nullptr, ps.put()));
        D3D11_BUFFER_DESC bd{16, D3D11_USAGE_DEFAULT, D3D11_BIND_CONSTANT_BUFFER}; winrt::check_hresult(dev->CreateBuffer(&bd, nullptr, box.put()));
        D3D11_BLEND_DESC b{}; b.RenderTarget[0] = {TRUE, D3D11_BLEND_SRC_ALPHA, D3D11_BLEND_INV_SRC_ALPHA, D3D11_BLEND_OP_ADD, D3D11_BLEND_ONE, D3D11_BLEND_ZERO, D3D11_BLEND_OP_ADD, D3D11_COLOR_WRITE_ENABLE_ALL};
        winrt::check_hresult(dev->CreateBlendState(&b, blend.put()));
    }

    void follow(IDXGIOutputDuplication* dup, DXGI_OUTDUPL_FRAME_INFO const& info) {
        if (info.LastMouseUpdateTime.QuadPart) { visible = info.PointerPosition.Visible; if (visible) at = info.PointerPosition.Position; }
        if (!info.PointerShapeBufferSize) return;
        std::vector<BYTE> raw(info.PointerShapeBufferSize); UINT need; DXGI_OUTDUPL_POINTER_SHAPE_INFO i{};
        winrt::check_hresult(dup->GetFramePointerShape((UINT)raw.size(), raw.data(), &need, &i)); reshape(raw, i); note("pointer %dx%d type %u", w, h, i.Type);
    }

    SeatMedia::Area bounds(unsigned width, unsigned height) const {
        return visible && shape ? SeatMedia::clip(at.x, at.y, w, h, width, height) : SeatMedia::Area{};
    }

    void draw(ID3D11RenderTargetView* to, float width, float height) {
        if (!visible || !shape) return;
        float b[] = {at.x / width * 2 - 1, 1 - at.y / height * 2, w / width * 2, -h / height * 2}; ctx->UpdateSubresource(box.get(), 0, nullptr, b, 0, 0);
        D3D11_VIEWPORT vp{0, 0, width, height, 0, 1}; auto cb = box.get(); auto tex = shape.get();
        ctx->RSSetViewports(1, &vp); ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP); ctx->VSSetShader(vs.get(), nullptr, 0); ctx->VSSetConstantBuffers(0, 1, &cb);
        ctx->PSSetShader(ps.get(), nullptr, 0); ctx->PSSetShaderResources(0, 1, &tex); ctx->OMSetBlendState(blend.get(), nullptr, ~0u); ctx->OMSetRenderTargets(1, &to, nullptr); ctx->Draw(4, 0);
        ID3D11RenderTargetView* none = nullptr; ctx->OMSetRenderTargets(1, &none, nullptr);
    }
};

winrt::handle signal(const wchar_t* name, AnySeat& owner) { winrt::handle h{CreateEventW(&owner.sa, FALSE, FALSE, name)}; winrt::check_bool((bool)h); return h; }

// ticks() has 0.1 ms resolution. Use the physical mode for pointer-only frames.
static UINT cursorWait(UINT32 elapsed, UINT32 interval) { return elapsed >= interval ? 0u : (interval - elapsed + 9) / 10; }

void send(ULONGLONG end, int hz) {
    const UINT32 interval = 10000u / (hz >= 24 && hz <= 1000 ? hz : 200);
    AnySeat owner; auto ready = signal(Ready, owner), renewed = signal(Renewed, owner); Meter meter{"sent"};
    while (GetTickCount64() < end) try {
        Desktop desk; HRESULT hr;
        while (FAILED(hr = duplicate(desk)) && GetTickCount64() < end) Sleep(100);
        winrt::check_hresult(hr);
        com_ptr<ID3D11DeviceContext> ctx; desk.dev->GetImmediateContext(ctx.put());
        DXGI_OUTDUPL_DESC od{}; desk.dup->GetDesc(&od);

        D3D11_TEXTURE2D_DESC td{}; td.Width = od.ModeDesc.Width; td.Height = od.ModeDesc.Height; td.MipLevels = td.ArraySize = td.SampleDesc.Count = 1; td.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        td.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE; td.MiscFlags = D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
        com_ptr<ID3D11Texture2D> shared; winrt::check_hresult(desk.dev->CreateTexture2D(&td, nullptr, shared.put())); auto key = shared.as<IDXGIKeyedMutex>();
        com_ptr<ID3D11RenderTargetView> target; winrt::check_hresult(desk.dev->CreateRenderTargetView(shared.get(), nullptr, target.put())); Pointer pointer(desk.dev, ctx);
        winrt::handle name; winrt::check_hresult(shared.as<IDXGIResource1>()->CreateSharedHandle(&owner.sa, Access, Frame, name.put()));
        SetEvent(renewed.get()); note("sharing %ux%u format %d", td.Width, td.Height, od.ModeDesc.Format);

        // Keep only the pixels covered by the hardware cursor. A new desktop
        // replaces the entire previous image, including the previous cursor.
        SeatMedia::Area previous{};
        com_ptr<ID3D11Texture2D> patch, pending;
        UINT patchWidth = 0, patchHeight = 0;
        auto texture = [&](UINT width, UINT height) {
            auto desc = td;
            desc.Width = width; desc.Height = height; desc.MiscFlags = 0; desc.BindFlags = 0;
            com_ptr<ID3D11Texture2D> result;
            winrt::check_hresult(desk.dev->CreateTexture2D(&desc, nullptr, result.put()));
            return result;
        };
        bool stale = false, initialized = false;
        UINT32 published = ticks() - interval;
        auto publish = [&](ID3D11Texture2D* fresh) {
            published = ticks(); stale = false;
            auto desktop = fresh ? fresh : pending.get();
            if (!desktop && !initialized) return;
            auto p = SeatMedia::plan(desktop != nullptr, previous, pointer.bounds(td.Width, td.Height));
            if (!p.replace && !p.restore.w && !p.save.w) return;

            // Allocate any larger patch outside the lock. The old one may
            // still be needed to restore pixels under the previous shape.
            com_ptr<ID3D11Texture2D> larger;
            if (p.save.w > patchWidth || p.save.h > patchHeight)
                larger = texture(std::max(64u, p.save.w), std::max(64u, p.save.h));

            const auto got = key->AcquireSync(0, 8);
            if (got == WAIT_TIMEOUT) {
                // A last desktop update must survive a busy viewer, even if
                // the desktop becomes idle before we can publish it.
                if (fresh) {
                    if (!pending) pending = texture(td.Width, td.Height);
                    ctx->CopyResource(pending.get(), fresh);
                }
                stale = true; meter.skipped++; return;
            }
            if (got != S_OK) winrt::throw_hresult(FAILED(got) ? got : DXGI_ERROR_ACCESS_LOST);
            if (p.replace) ctx->CopyResource(shared.get(), desktop);
            if (p.restore.w) {
                auto r = p.restore;
                D3D11_BOX src{0, 0, 0, r.w, r.h, 1};
                ctx->CopySubresourceRegion(shared.get(), 0, r.x, r.y, 0, patch.get(), 0, &src);
            }
            if (p.save.w) {
                auto r = p.save;
                if (larger) {
                    patch = std::move(larger);
                    patchWidth = std::max(64u, r.w); patchHeight = std::max(64u, r.h);
                }
                D3D11_BOX src{r.x, r.y, 0, r.x + r.w, r.y + r.h, 1};
                ctx->CopySubresourceRegion(patch.get(), 0, 0, 0, 0, shared.get(), 0, &src);
                pointer.draw(target.get(), (float)td.Width, (float)td.Height);
            }
            winrt::check_hresult(key->ReleaseSync(0));
            ctx->Flush(); SetEvent(ready.get()); meter.moved++;
            previous = p.save; initialized = true; pending = nullptr;
        };
        while (GetTickCount64() < end) {
            meter.tick(); DXGI_OUTDUPL_FRAME_INFO info{}; com_ptr<IDXGIResource> frame;
            hr = desk.dup->AcquireNextFrame(stale ? cursorWait(ticks() - published, interval) : 200, &info, frame.put());
            if (hr == DXGI_ERROR_WAIT_TIMEOUT) { if (stale) publish(nullptr); continue; }
            winrt::check_hresult(hr);
            pointer.follow(desk.dup.get(), info);
            stale |= info.LastMouseUpdateTime.QuadPart != 0 || info.PointerShapeBufferSize != 0;
            if (info.LastPresentTime.QuadPart || !initialized)
                publish(frame.as<ID3D11Texture2D>().get());
            else if (stale && ticks() - published >= interval) publish(nullptr);
            winrt::check_hresult(desk.dup->ReleaseFrame());
        }
    } catch (winrt::hresult_error const& e) { note("desktop lost %08lx, starting over", (long)e.code()); Sleep(200); }
}

struct Wanted { const wchar_t* name; RECT at{}; };

RECT monitor(const wchar_t* name) {
    Wanted wanted{name};
    EnumDisplayMonitors(nullptr, nullptr, [](HMONITOR m, HDC, LPRECT, LPARAM out) -> BOOL {
        MONITORINFOEXW i{}; i.cbSize = sizeof(i); GetMonitorInfoW(m, &i); auto w = (Wanted*)out;
        if (wcscmp(i.szDevice, w->name)) return TRUE;
        w->at = i.rcMonitor; return FALSE;
    }, (LPARAM)&wanted);
    return wanted.at;
}

struct Layout {
    std::vector<DISPLAYCONFIG_PATH_INFO> paths; std::vector<DISPLAYCONFIG_MODE_INFO> modes;
    explicit Layout(UINT32 which) {
        UINT32 p = 0, m = 0; LONG r;
        do { GetDisplayConfigBufferSizes(which, &p, &m); paths.resize(p); modes.resize(m); r = QueryDisplayConfig(which, &p, paths.data(), &m, modes.data(), nullptr); } while (r == ERROR_INSUFFICIENT_BUFFER);
        paths.resize(p); modes.resize(m);
    }
};

template <class T> T ask(DISPLAYCONFIG_DEVICE_INFO_TYPE type, LUID card, UINT32 id) { T t{}; t.header = {type, sizeof(T), card, id}; DisplayConfigGetDeviceInfo(&t.header); return t; }
bool same(const DISPLAYCONFIG_PATH_SOURCE_INFO& a, const DISPLAYCONFIG_PATH_SOURCE_INFO& b) { return a.id == b.id && !memcmp(&a.adapterId, &b.adapterId, sizeof(LUID)); }
std::wstring screenOf(const DISPLAYCONFIG_PATH_INFO& p) { return ask<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, p.sourceInfo.adapterId, p.sourceInfo.id).viewGdiDeviceName; }
bool shows(const DISPLAYCONFIG_PATH_INFO& p, const std::wstring& wanted) {
    std::wstring model = ask<DISPLAYCONFIG_TARGET_DEVICE_NAME>(DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME, p.targetInfo.adapterId, p.targetInfo.id).monitorDevicePath;
    return screenOf(p) == wanted || StrStrIW(model.c_str(), wanted.c_str());
}

enum { Apart = 0, NotFound = 3, Refused = 4, Unavailable = 5, RateBase = 65536 };

std::wstring screenFor(const std::wstring& wanted);

// Never persist a refresh change. The normal "back" path restores the saved Windows layout.
int displayRate(const std::wstring& wanted, int requested, bool testOnly) {
    auto screen = screenFor(wanted);
    if (screen.empty()) return NotFound;
    DEVMODEW current{}; current.dmSize = sizeof(current);
    if (!EnumDisplaySettingsW(screen.c_str(), ENUM_CURRENT_SETTINGS, &current)) return Refused;
    if (requested && requested != (int)current.dmDisplayFrequency) {
        DEVMODEW mode{}; mode.dmSize = sizeof(mode);
        bool found = false;
        for (DWORD i = 0; EnumDisplaySettingsW(screen.c_str(), i, &mode); ++i) {
            if (mode.dmPelsWidth != current.dmPelsWidth || mode.dmPelsHeight != current.dmPelsHeight ||
                mode.dmBitsPerPel != current.dmBitsPerPel || (mode.dmDisplayFlags & DM_INTERLACED) ||
                (int)mode.dmDisplayFrequency != requested) continue;
            found = true; break;
        }
        if (!found) return Unavailable;
        current.dmFields = DM_DISPLAYFREQUENCY;
        current.dmDisplayFrequency = requested;
        if (ChangeDisplaySettingsExW(screen.c_str(), &current, nullptr, CDS_TEST, nullptr) != DISP_CHANGE_SUCCESSFUL) return Unavailable;
        if (!testOnly) {
            if (ChangeDisplaySettingsExW(screen.c_str(), &current, nullptr, CDS_FULLSCREEN, nullptr) != DISP_CHANGE_SUCCESSFUL) return Unavailable;
            if (!EnumDisplaySettingsW(screen.c_str(), ENUM_CURRENT_SETTINGS, &current) || (int)current.dmDisplayFrequency != requested) return Unavailable;
        }
    }
    note("%ls %lux%lu %lu Hz", screen.c_str(), current.dmPelsWidth, current.dmPelsHeight, current.dmDisplayFrequency);
    return RateBase + (int)current.dmDisplayFrequency;
}

// Gives the monitor a screen of its own that the owner's mouse cannot reach, even if it was a duplicate or switched off. The layout is not saved: putBack or a reboot brings the old one back.
int setApart(const std::wstring& wanted) {
    Layout now(QDC_ONLY_ACTIVE_PATHS), all(QDC_ALL_PATHS); std::vector<DISPLAYCONFIG_PATH_INFO> others, own;
    for (auto& p : now.paths) (shows(p, wanted) ? own : others).push_back(p);
    if (own.size() > 1 || others.empty()) { note("%ls: %zu monitors, others: %zu", wanted.c_str(), own.size(), others.size()); return NotFound; }
    auto taken = [&](const DISPLAYCONFIG_PATH_SOURCE_INFO& s) { return std::any_of(others.begin(), others.end(), [&](auto& p) { return same(p.sourceInfo, s); }); };

    if (own.empty() || taken(own[0].sourceInfo)) {
        auto free = std::find_if(all.paths.begin(), all.paths.end(), [&](auto& p) { return p.targetInfo.targetAvailable && !taken(p.sourceInfo) && shows(p, wanted); });
        if (free == all.paths.end()) { note("%ls: no monitor or no free screen", wanted.c_str()); return NotFound; }
        auto best = ask<DISPLAYCONFIG_TARGET_PREFERRED_MODE>(DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_PREFERRED_MODE, free->targetInfo.adapterId, free->targetInfo.id);
        DISPLAYCONFIG_MODE_INFO mode{}; mode.infoType = DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE; mode.id = free->sourceInfo.id; mode.adapterId = free->sourceInfo.adapterId; mode.sourceMode = {best.width, best.height, DISPLAYCONFIG_PIXELFORMAT_32BPP, {}};
        own.assign(1, *free); own[0].flags = DISPLAYCONFIG_PATH_ACTIVE; own[0].sourceInfo.modeInfoIdx = (UINT32)now.modes.size(); own[0].targetInfo.modeInfoIdx = DISPLAYCONFIG_PATH_MODE_IDX_INVALID; now.modes.push_back(mode);
    }

    // When the seat takes the primary screen, Windows still needs a source at (0,0).
    auto atOrigin = [&](const auto& p) { auto pos = now.modes[p.sourceInfo.modeInfoIdx].sourceMode.position; return pos.x == 0 && pos.y == 0; };
    auto home = std::find_if(others.begin(), others.end(), atOrigin);
    if (home == others.end()) home = others.begin();
    // An inactive or cloned screen does not have any windows of its own.
    if (std::any_of(now.paths.begin(), now.paths.end(), [&](const auto& p) { return same(p.sourceInfo, own[0].sourceInfo); })) {
        auto count = SeatWindows::moveFrom(monitor(screenOf(own[0]).c_str()), monitor(screenOf(*home).c_str()));
        if (count) note("moved %d owner windows before layout change", count);
    }
    if (!atOrigin(*home)) {
        const auto origin = now.modes[others.front().sourceInfo.modeInfoIdx].sourceMode.position;
        for (auto& m : now.modes) if (m.infoType == DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE) {
            m.sourceMode.position.x -= origin.x; m.sourceMode.position.y -= origin.y;
        }
    }

    POINTL corner{LONG_MIN, 0};
    for (auto& p : others) {
        auto& s = now.modes[p.sourceInfo.modeInfoIdx].sourceMode; LONG right = s.position.x + (LONG)s.width, bottom = s.position.y + (LONG)s.height;
        if (right > corner.x || right == corner.x && bottom > corner.y) corner = {right, bottom};
    }
    now.modes[own[0].sourceInfo.modeInfoIdx].sourceMode.position = corner; others.push_back(own[0]);
    LONG r = SetDisplayConfig((UINT32)others.size(), others.data(), (UINT32)now.modes.size(), now.modes.data(), SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES);
    note("%ls apart at %ld,%ld as %ls: %ld", wanted.c_str(), corner.x, corner.y, screenOf(own[0]).c_str(), r); return r ? Refused : Apart;
}

std::wstring screenFor(const std::wstring& wanted) { for (auto& p : Layout(QDC_ONLY_ACTIVE_PATHS).paths) if (shows(p, wanted)) return screenOf(p); return L""; }

void putBack(const std::wstring& wanted) {
    LONG status = SetDisplayConfig(0, nullptr, 0, nullptr, SDC_APPLY | SDC_USE_DATABASE_CURRENT);
    note("layout back: %ld", status);
    if (status || wanted.empty()) return;
    // Windows may restore remembered window locations with the old topology.
    // Resolve the original physical monitors again, including a primary seat.
    Sleep(200);
    Layout restored(QDC_ONLY_ACTIVE_PATHS);
    RECT seat{}, home{};
    std::wstring original;
    for (auto& p : restored.paths) {
        if (!shows(p, wanted)) continue;
        if (!original.empty()) return;
        original = screenOf(p);
        seat = monitor(original.c_str());
    }
    if (IsRectEmpty(&seat)) return;
    for (auto& p : restored.paths) {
        if (shows(p, wanted)) continue;
        auto screen = screenOf(p);
        if (screen == original) return; // Windows restored a clone
        RECT area = monitor(screen.c_str());
        if (IsRectEmpty(&home) || PtInRect(&area, {})) home = area;
    }
    int moved = SeatWindows::moveFrom(seat, home);
    if (moved) note("moved %d owner windows after layout restore", moved);
}

// The mouse cannot leave the corner by itself, so a cursor thrown there by a program is returned to where it was.
struct Herd {
    POINT last{}; bool known = false;
    void operator()(const RECT& seat) {
        POINT now; if (!GetCursorPos(&now)) return;
        if (!PtInRect(&seat, now)) { last = now; known = true; return; }
        if (!known) { MONITORINFO main{sizeof(main)}; GetMonitorInfoW(MonitorFromPoint({}, MONITOR_DEFAULTTOPRIMARY), &main); last = {(main.rcMonitor.left + main.rcMonitor.right) / 2, (main.rcMonitor.top + main.rcMonitor.bottom) / 2}; }
        SetCursorPos(last.x, last.y); note("cursor back from %ld,%ld to %ld,%ld", now.x, now.y, last.x, last.y);
    }
};

// Topmost windows across the whole desktop (the Snipping Tool's dimming) must not cover the neighbour's game.
class Uncovered {
    static inline HWND seat;
    static inline SeatWindows::WindowEvents events;
    HWINEVENTHOOK shown = watch(EVENT_OBJECT_SHOW), front = watch(EVENT_SYSTEM_FOREGROUND), order = watch(EVENT_OBJECT_REORDER),
        restored = watch(EVENT_SYSTEM_MINIMIZEEND), moved = watch(EVENT_SYSTEM_MOVESIZEEND);
    static HWINEVENTHOOK watch(DWORD event) { return SetWinEventHook(event, event, nullptr, changed, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS); }
    static void CALLBACK changed(HWINEVENTHOOK, DWORD event, HWND w, LONG object, LONG, DWORD, DWORD) {
        events.record(event, w && object == OBJID_WINDOW, GetTickCount64());
    }
    static HWND cover() {
        RECT mine, theirs, both;
        if (!GetWindowRect(seat, &mine)) return nullptr;
        for (HWND w = GetWindow(seat, GW_HWNDPREV); w; w = GetWindow(w, GW_HWNDPREV)) {
            if (!IsWindowVisible(w) || !GetWindowRect(w, &theirs) || !IntersectRect(&both, &mine, &theirs)) continue;
            DWORD cloaked = 0; DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, sizeof cloaked);
            if (!cloaked) return w;
        }
        return nullptr;
    }
    static void raise() { SetWindowPos(seat, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); }
public:
    explicit Uncovered(HWND w) { seat = w; }
    ~Uncovered() { for (auto h : {shown, front, order, restored, moved}) UnhookWinEvent(h); }
    // WinEvent callbacks run on this message-pump thread. Coalesce bursts and
    // use a slow fallback for apps that reposition themselves without a focus event.
    void check(const RECT& screen, ULONGLONG now) {
        if (events.takeCover() && cover()) raise();
        if (!events.takeSweep(now)) return;
        MONITORINFO home{sizeof(home)};
        if (GetMonitorInfoW(MonitorFromPoint({}, MONITOR_DEFAULTTOPRIMARY), &home)) {
            int count = SeatWindows::moveFrom(screen, home.rcMonitor);
            if (count) note("moved %d owner windows", count);
        }
    }
};

void show(ULONGLONG end, const wchar_t* wanted) {
    auto screen = screenFor(wanted); auto name = screen.c_str();
    RECT r = monitor(name); ULONGLONG placed = 0; if (IsRectEmpty(&r)) { note("error: no monitor %ls", name); return; }
    WNDCLASSW wc{}; wc.lpfnWndProc = DefWindowProcW; wc.lpszClassName = L"SeatLabView"; RegisterClassW(&wc);
    HWND w = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE, L"SeatLabView", L"Second Seat view", WS_POPUP, r.left, r.top, r.right - r.left, r.bottom - r.top, nullptr, nullptr, nullptr, nullptr);
    BOOL stay = TRUE; DwmSetWindowAttribute(w, DWMWA_EXCLUDED_FROM_PEEK, &stay, sizeof stay);
    ShowWindow(w, SW_SHOWNOACTIVATE); Uncovered uncovered(w);
    AnySeat owner; auto ready = signal(Ready, owner), renewed = signal(Renewed, owner); HANDLE wait[] = {renewed.get(), ready.get()}; Meter meter{"shown"}; Herd herd;
    while (GetTickCount64() < end) try {
        com_ptr<ID3D11Device> dev; com_ptr<ID3D11Texture2D> shared;
        auto attach = [&](com_ptr<IDXGIAdapter1> const& a) {
            auto d = deviceOn(a); if (FAILED(d.as<ID3D11Device1>()->OpenSharedResourceByName(Frame, Access, IID_PPV_ARGS(shared.put())))) return false;
            dev = d; describe("view", a); return true;
        };
        // A sender signals Renewed immediately after naming its texture.
        // Consume an existing signal before opening it so the first frame
        // doesn't force a second swap chain. Retry on missing signals too.
        WaitForSingleObject(renewed.get(), 0);
        ULONGLONG nextAttempt = 0;
        while (GetTickCount64() < end) {
            if (GetTickCount64() >= nextAttempt) {
                if (eachAdapter(attach)) break;
                nextAttempt = GetTickCount64() + 1500;
            }
            if (MsgWaitForMultipleObjects(1, wait, FALSE, 50, QS_ALLINPUT) == WAIT_OBJECT_0) nextAttempt = 0;
            pump(); herd(r); uncovered.check(r, GetTickCount64());
        }
        if (!shared) return;
        auto key = shared.as<IDXGIKeyedMutex>(); com_ptr<ID3D11DeviceContext> ctx; dev->GetImmediateContext(ctx.put());
        D3D11_TEXTURE2D_DESC td{}; shared->GetDesc(&td); note("showing %ux%u at %ld,%ld", td.Width, td.Height, r.left, r.top);

        com_ptr<IDXGIAdapter> ad; dev.as<IDXGIDevice>()->GetAdapter(ad.put()); com_ptr<IDXGIFactory2> f; winrt::check_hresult(ad->GetParent(IID_PPV_ARGS(f.put())));
        DXGI_SWAP_CHAIN_DESC1 d{}; d.Width = td.Width; d.Height = td.Height; d.Format = td.Format; d.SampleDesc.Count = 1; d.BufferCount = 3; d.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; d.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
        com_ptr<IDXGISwapChain1> sc; winrt::check_hresult(f->CreateSwapChainForHwnd(dev.get(), w, &d, nullptr, nullptr, sc.put()));
        // D3D11 rotates the buffers behind the buffer-zero interface.
        com_ptr<ID3D11Texture2D> bb; winrt::check_hresult(sc->GetBuffer(0, IID_PPV_ARGS(bb.put())));
        dev.as<IDXGIDevice1>()->SetMaximumFrameLatency(1);
        SetEvent(ready.get());
        bool retry = false;
        while (GetTickCount64() < end) {
            DWORD what = MsgWaitForMultipleObjects(2, wait, FALSE, 50, QS_ALLINPUT); pump(); herd(r); meter.tick();
            auto tick = GetTickCount64();
            if (tick - placed > 1000) {
                placed = tick; RECT now = monitor(name);
                if (!IsRectEmpty(&now) && !EqualRect(&now, &r)) { r = now; SetWindowPos(w, HWND_TOPMOST, r.left, r.top, r.right - r.left, r.bottom - r.top, SWP_NOACTIVATE); note("monitor moved to %ld,%ld", r.left, r.top); }
            }
            uncovered.check(r, tick);
            if (what == WAIT_OBJECT_0) break;
            if (what != WAIT_OBJECT_0 + 1 && !(retry && what == WAIT_TIMEOUT)) continue;
            HRESULT got = key->AcquireSync(0, 8);
            if (got == WAIT_TIMEOUT) { retry = true; meter.skipped++; continue; }
            if (got != S_OK) break;
            retry = false;
            ctx->CopyResource(bb.get(), shared.get()); winrt::check_hresult(key->ReleaseSync(0));
            winrt::check_hresult(sc->Present(0, 0)); meter.moved++;
        }
        ctx->ClearState(); ctx->Flush();
    } catch (winrt::hresult_error const& e) { note("view lost %08lx, starting over", (long)e.code()); Sleep(200); }
}

int wmain(int argc, wchar_t** argv) {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); timeBeginPeriod(1); SetPriorityClass(GetCurrentProcess(), HIGH_PRIORITY_CLASS);
    if (argc < 4 || !(logfile = _wfsopen(argv[2], L"w", _SH_DENYWR))) return 2;
    ULONGLONG end = GetTickCount64() + _wtoi(argv[3]) * 1000ull;
    std::wstring what = argv[1]; auto where = argc > 4 ? argv[4] : L"";
    try {
        if (argc >= 6 && !wcscmp(argv[5], L"audio") && (what == L"send" || what == L"show")) {
            bool capture = what == L"send";
            std::wstring output = argc > 6 ? argv[6] : L"";
            std::thread([capture, end, output] {
                try { if (capture) hear(end, L""); else speak(end, output.c_str()); }
                catch (winrt::hresult_error const& e) { note("audio unavailable %08lx", (long)e.code()); }
            }).detach();
        }
        if (what == L"send") send(end, _wtoi(where)); else if (what == L"show") show(end, where); else if (what == L"hear") hear(end, where); else if (what == L"speak") speak(end, where);
        else if (what == L"apart") {
            int result = setApart(where);
            if (result != Apart || argc < 6) return result;
            return displayRate(where, _wtoi(argv[5]), false);
        } else if (what == L"back") putBack(where); else return 2;
    }
    catch (winrt::hresult_error const& e) { note("error %08lx %ls", (long)e.code(), e.message().c_str()); return 1; }
    note("finished"); return 0;
}
