#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <dwmapi.h>
#include <algorithm>
#include <cwchar>

// Run only on the owner's desktop. A monitor can change its handle and origin
// when Windows gives the seat its own corner, so resolve both ends on each pass.
namespace SeatWindows {
// Out-of-context events arrive on the viewer's message-pump thread. During
// a browser launch many callbacks can describe the same change in z-order.
class WindowEvents {
    bool cover = false;
    ULONGLONG pending = 0, sweep = 0;
public:
    void record(DWORD event, bool window, ULONGLONG now) {
        if (event != EVENT_SYSTEM_MINIMIZEEND && event != EVENT_SYSTEM_MOVESIZEEND) cover = true;
        if (event != EVENT_OBJECT_REORDER && window && !pending) pending = now + 180;
    }

    bool takeCover() {
        bool due = cover;
        cover = false;
        return due;
    }

    bool takeSweep(ULONGLONG now) {
        if ((!pending || now < pending) && now < sweep) return false;
        pending = 0;
        sweep = now + 15000;
        return true;
    }
};

inline RECT fit(RECT r, RECT from, RECT to) {
    LONG width = std::min(r.right - r.left, to.right - to.left);
    LONG height = std::min(r.bottom - r.top, to.bottom - to.top);
    LONG x = std::clamp(to.left + r.left - from.left, to.left, to.right - width);
    LONG y = std::clamp(to.top + r.top - from.top, to.top, to.bottom - height);
    return {x, y, x + width, y + height};
}

inline bool application(HWND w) {
    if (!IsWindowVisible(w) || w == GetShellWindow() || w == GetDesktopWindow()) return false;
    auto ex = GetWindowLongPtrW(w, GWL_EXSTYLE);
    if (ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) return false;
    auto style = GetWindowLongPtrW(w, GWL_STYLE);
    if (style & WS_CHILD) return false;
    // Ignore transient popups such as menus and volume overlays. Borderless
    // applications without an owner (including games) are still eligible.
    if (!(ex & WS_EX_APPWINDOW) && !(style & WS_CAPTION) && GetWindow(w, GW_OWNER)) return false;
    wchar_t kind[80]{};
    if (!GetClassNameW(w, kind, 80)) return false;
    for (auto shell : {L"Progman", L"WorkerW", L"Shell_TrayWnd", L"Shell_SecondaryTrayWnd",
                       L"Windows.UI.Core.CoreWindow", L"XamlExplorerHostIslandWindow", L"#32768", L"SeatView", L"SeatLabView"})
        if (!wcscmp(kind, shell)) return false;
    DWORD cloaked = 0;
    DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, sizeof(cloaked));
    return !cloaked;
}

struct Transfer {
    HMONITOR source, target;
    MONITORINFO from{sizeof(MONITORINFO)}, to{sizeof(MONITORINFO)};
    int moved = 0;

    bool move(HWND w) const {
        if (!IsWindowVisible(w) || MonitorFromWindow(w, MONITOR_DEFAULTTONULL) != source || !application(w)) return false;
        WINDOWPLACEMENT pos{sizeof(pos)};
        if (!GetWindowPlacement(w, &pos) || IsRectEmpty(&pos.rcNormalPosition)) return false;
        // WINDOWPLACEMENT uses workspace coordinates, unlike SetWindowPos.
        // Leave minimized windows minimized and keep their restore-to-max flag.
        if (IsIconic(w) || IsZoomed(w)) {
            RECT r = pos.rcNormalPosition;
            OffsetRect(&r, from.rcWork.left - from.rcMonitor.left, from.rcWork.top - from.rcMonitor.top);
            r = fit(r, from.rcWork, to.rcWork);
            OffsetRect(&r, to.rcMonitor.left - to.rcWork.left, to.rcMonitor.top - to.rcWork.top);
            pos.rcNormalPosition = r;
            pos.ptMaxPosition = {-1, -1};
            pos.flags |= WPF_ASYNCWINDOWPLACEMENT;
            bool maximized = IsZoomed(w) != FALSE;
            RECT frame{};
            if (maximized && !GetWindowRect(w, &frame)) return false;
            if (!SetWindowPlacement(w, &pos)) return false;
            if (!maximized) return true;
            // The restore rectangle has moved but Windows can leave the actual
            // maximized frame behind. Retain its invisible resize borders.
            const auto& a = from.rcWork;
            const auto& b = to.rcWork;
            LONG x = b.left + frame.left - a.left, y = b.top + frame.top - a.top;
            return SetWindowPos(w, nullptr, x, y, b.right + frame.right - a.right - x,
                b.bottom + frame.bottom - a.bottom - y,
                SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS) != FALSE;
        }
        RECT r{};
        if (!GetWindowRect(w, &r) || IsRectEmpty(&r)) return false;
        r = fit(r, from.rcWork, to.rcWork);
        return SetWindowPos(w, nullptr, r.left, r.top, r.right - r.left, r.bottom - r.top,
            SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS) != FALSE;
    }
};

inline int moveFrom(RECT seat, RECT home) {
    if (IsRectEmpty(&seat) || IsRectEmpty(&home)) return 0;
    Transfer transfer{MonitorFromRect(&seat, MONITOR_DEFAULTTONULL), MonitorFromRect(&home, MONITOR_DEFAULTTONULL)};
    if (!transfer.source || !transfer.target || transfer.source == transfer.target ||
        !GetMonitorInfoW(transfer.source, &transfer.from) || !GetMonitorInfoW(transfer.target, &transfer.to)) return 0;
    EnumWindows([](HWND w, LPARAM data) -> BOOL {
        auto& t = *reinterpret_cast<Transfer*>(data);
        if (t.move(w)) ++t.moved;
        return TRUE;
    }, reinterpret_cast<LPARAM>(&transfer));
    return transfer.moved;
}
}
