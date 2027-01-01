#include "seat.h"
#include "SeatMedia.h"
#include <initguid.h>
#include <audioclient.h>
#include <avrt.h>
#include <endpointvolume.h>
#include <mmdeviceapi.h>
#include <functiondiscoverykeys_devpkey.h>
#include <sddl.h>
#include <cmath>
#include <thread>

constexpr auto Pipe = L"\\\\.\\pipe\\SeatLabSound";
using SeatMedia::Queue;
constexpr DWORD Rate = SeatMedia::Rate, Ways = SeatMedia::Ways, Block = Ways * sizeof(float), Ms = SeatMedia::Ms,
    Convert = AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
static WAVEFORMATEX shape{WAVE_FORMAT_IEEE_FLOAT, Ways, Rate, Rate * Block, Block, 32, 0};

struct Urgent {
    HANDLE task; Urgent() { winrt::init_apartment(); DWORD n = 0; task = AvSetMmThreadCharacteristicsW(L"Pro Audio", &n); }
    ~Urgent() { if (task) AvRevertMmThreadCharacteristics(task); }
};

struct Line { com_ptr<IMMDevice> device; com_ptr<IAudioClient> client; winrt::handle beat{CreateEventW(nullptr, FALSE, FALSE, nullptr)}; std::wstring id; UINT32 size = 0; };

static std::wstring idOf(IMMDevice* d) { LPWSTR s; winrt::check_hresult(d->GetId(&s)); std::wstring id = s; CoTaskMemFree(s); return id; }

static com_ptr<IMMDevice> output(const std::wstring& wanted) {
    auto all = winrt::create_instance<IMMDeviceEnumerator>(__uuidof(MMDeviceEnumerator)); com_ptr<IMMDevice> found;
    if (wanted.empty()) { all->GetDefaultAudioEndpoint(eRender, eConsole, found.put()); return found; }
    com_ptr<IMMDeviceCollection> some; UINT n = 0; winrt::check_hresult(all->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, some.put())); some->GetCount(&n);
    for (UINT i = 0; i < n && !found; i++) {
        com_ptr<IMMDevice> d; com_ptr<IPropertyStore> about; PROPVARIANT name; PropVariantInit(&name); some->Item(i, d.put());
        if (SUCCEEDED(d->OpenPropertyStore(STGM_READ, about.put())) && SUCCEEDED(about->GetValue(PKEY_Device_FriendlyName, &name)) && name.vt == VT_LPWSTR && StrStrIW(name.pwszVal, wanted.c_str())) found = d;
        PropVariantClear(&name);
    }
    return found;
}

static bool tune(Line& l, const std::wstring& wanted, DWORD flags, REFERENCE_TIME length) {
    l.device = output(wanted); if (!l.device) return false;
    l.id = idOf(l.device.get()); winrt::check_hresult(l.device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, l.client.put_void()));
    winrt::check_hresult(l.client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags | Convert | AUDCLNT_STREAMFLAGS_EVENTCALLBACK, length, 0, &shape, nullptr));
    winrt::check_hresult(l.client->SetEventHandle(l.beat.get())); winrt::check_hresult(l.client->GetBufferSize(&l.size)); return true;
}

// The remote session's volume slider acts after the capture point, so it has to be repeated here.
struct Knob {
    com_ptr<IAudioEndpointVolume> volume; bool outside = false; float now = 1;
    explicit Knob(IMMDevice* d) {
        DWORD can = 0; if (FAILED(d->Activate(__uuidof(IAudioEndpointVolume), CLSCTX_ALL, nullptr, volume.put_void()))) return;
        volume->QueryHardwareSupport(&can); outside = can & ENDPOINT_HARDWARE_SUPPORT_VOLUME; note("volume %s", outside ? "applied here" : "already in the sound");
    }
    float turn() { if (!outside) return 1; BOOL mute = FALSE; float db = 0; volume->GetMute(&mute); volume->GetMasterVolumeLevel(&db); return now = mute ? 0 : std::pow(10.0f, db / 20); }
};

static bool tell(HANDLE pipe, const SeatMedia::AudioPacket& packet) {
    DWORD done;
    return WriteFile(pipe, packet.data(), packet.bytes(), &done, nullptr) && done == packet.bytes();
}

void hear(ULONGLONG end, const wchar_t* from) {
    Urgent urgent;
    while (GetTickCount64() < end) try {
        winrt::file_handle pipe{CreateFileW(Pipe, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, SECURITY_SQOS_PRESENT | SECURITY_ANONYMOUS, nullptr)};
        Line line; if (!pipe || !tune(line, from, AUDCLNT_STREAMFLAGS_LOOPBACK, 0)) { Sleep(200); continue; }
        auto ear = winrt::capture<IAudioCaptureClient>(line.client, &IAudioClient::GetService); Knob knob(line.device.get()); winrt::check_hresult(line.client->Start()); note("hearing %ls", line.id.c_str());

        SeatMedia::AudioPacket packet; bool sounding = false; ULONGLONG last = 0, looked = GetTickCount64(); float gain = knob.turn(); UINT32 packets = 0, longest = 0, frames = 0;
        for (bool heard = true; heard && GetTickCount64() < end;) {
            const auto now = GetTickCount64();
            const auto due = SeatMedia::captureWait(sounding, last, looked, now);
            const auto timeout = now >= end ? 0u : (DWORD)std::min<ULONGLONG>(due, end - now);
            if (WaitForSingleObject(line.beat.get(), timeout) == WAIT_FAILED) winrt::throw_last_error();
            UINT32 n; BYTE* data; DWORD flags;
            while (winrt::check_hresult(ear->GetNextPacketSize(&n)), n) {
                winrt::check_hresult(ear->GetBuffer(&data, &n, &flags, nullptr, nullptr)); ULONGLONG t = GetTickCount64(); if (sounding) longest = std::max(longest, (UINT32)(t - last)); last = t;
                packet.set(n, flags & AUDCLNT_BUFFERFLAGS_SILENT ? nullptr : (const float*)data);
                winrt::check_hresult(ear->ReleaseBuffer(n));
                packet.scale(gain);
                if (!(heard = tell(pipe.get(), packet))) break;
                sounding = true; packets++; frames += n;
            }
            if (!heard) break;
            ULONGLONG t = GetTickCount64();
            if (sounding && t - last > SeatMedia::Quiet) {
                packet.set(0, nullptr);
                sounding = false; heard = tell(pipe.get(), packet);
            }
            if (t - looked < 1000) continue;
            gain = knob.turn(); static int turn; if (++turn % 10 == 0 && packets) { note("heard %u ms in %u pieces, longest wait %u ms, volume %.2f", frames / Ms, packets, longest, gain); packets = longest = frames = 0; }
            looked = t; auto usual = output(from); if (usual && idOf(usual.get()) != line.id) break;
        }
        note("stopped hearing");
    } catch (winrt::hresult_error const& e) { note("ear lost %08lx, starting over", (long)e.code()); Sleep(200); }
}

static void listen(Queue& queue, ULONGLONG end) {
    Urgent urgent; SECURITY_ATTRIBUTES sa{sizeof(sa)}; winrt::check_bool(ConvertStringSecurityDescriptorToSecurityDescriptorW(L"D:(D;;GA;;;NU)(A;;GA;;;SY)(A;;GA;;;OW)(A;;GRGW;;;IU)", SDDL_REVISION_1, &sa.lpSecurityDescriptor, nullptr));
    winrt::file_handle pipe{CreateNamedPipeW(Pipe, PIPE_ACCESS_INBOUND | FILE_FLAG_FIRST_PIPE_INSTANCE, PIPE_TYPE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS, 1, 0, 1 << 16, 0, &sa)}; DWORD error = pipe ? ERROR_SUCCESS : GetLastError();
    LocalFree(sa.lpSecurityDescriptor);
    if (!pipe) winrt::throw_hresult(HRESULT_FROM_WIN32(error));
    std::vector<float> piece; auto read = [&](void* to, DWORD size) { for (DWORD n; size; size -= n, to = (BYTE*)to + n) if (!ReadFile(pipe.get(), to, size, &n, nullptr) || !n) return false; return true; };
    while (GetTickCount64() < end) {
        if (!ConnectNamedPipe(pipe.get(), nullptr) && GetLastError() != ERROR_PIPE_CONNECTED) { Sleep(100); continue; }
        note("connected"); UINT32 frames;
        while (read(&frames, sizeof frames) && frames <= Rate) { if (!frames) { queue.rest(); continue; } piece.resize((size_t)frames * Ways); if (!read(piece.data(), frames * Block)) break; queue.put(piece.data(), (int)frames); }
        queue.rest(); DisconnectNamedPipe(pipe.get()); note("disconnected");
    }
}

void speak(ULONGLONG end, const wchar_t* to) {
    Urgent urgent; static Queue queue;
    std::thread([end] {
        while (GetTickCount64() < end) try { listen(queue, end); }
        catch (winrt::hresult_error const& e) { note("audio pipe unavailable %08lx", (long)e.code()); Sleep(2000); }
    }).detach();
    bool complained = false;
    while (GetTickCount64() < end) try {
        Line line; if (!tune(line, to, 0, 0)) { if (!complained) note("no output like %ls", to); complained = true; Sleep(500); continue; }
        complained = false; auto voice = winrt::capture<IAudioRenderClient>(line.client, &IAudioClient::GetService); REFERENCE_TIME period = 0, delay = 0; line.client->GetDevicePeriod(&period, nullptr); line.client->GetStreamLatency(&delay);
        const UINT32 beat = (UINT32)(period * Rate / 10000000), keep = std::min(line.size, beat * 2); BYTE* data; ULONGLONG told = GetTickCount64();
        winrt::check_hresult(voice->GetBuffer(keep, &data)); winrt::check_hresult(voice->ReleaseBuffer(keep, AUDCLNT_BUFFERFLAGS_SILENT)); winrt::check_hresult(line.client->Start()); note("speaking to %ls, beat %u, buffer %u, stream delay %lld us", line.id.c_str(), beat, line.size, delay / 10);
        while (GetTickCount64() < end) {
            if (WaitForSingleObject(line.beat.get(), 1000) == WAIT_TIMEOUT) winrt::throw_hresult(AUDCLNT_E_DEVICE_INVALIDATED);
            UINT32 waiting; winrt::check_hresult(line.client->GetCurrentPadding(&waiting));
            if (waiting < keep) { UINT32 n = keep - waiting; winrt::check_hresult(voice->GetBuffer(n, &data)); queue.take((float*)data, (int)n); winrt::check_hresult(voice->ReleaseBuffer(n, 0)); }
            if (GetTickCount64() - told < 10000) continue;
            told = GetTickCount64(); int gaps = queue.gaps.exchange(0), jumps = queue.jumps.exchange(0), trims = queue.trims.exchange(0); if (gaps || jumps || trims) note("gaps %d, jumps %d, trims %d, spare %d ms", gaps, jumps, trims, queue.cushion());
        }
    } catch (winrt::hresult_error const& e) { note("voice lost %08lx, starting over", (long)e.code()); Sleep(300); }
}
