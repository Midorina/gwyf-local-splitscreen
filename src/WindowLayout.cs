using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GwyfSplitScreen
{
    /// <summary>Makes this window borderless and moves it into its tile of the screen.</summary>
    internal class WindowLayout : MonoBehaviour
    {
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr hWnd, System.Text.StringBuilder name, int max);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int idx, IntPtr value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int idx);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowTextW(IntPtr hWnd, string text);

        // The launcher's KWin script places windows by this tag (KWin otherwise keeps
        // X11 windows out of panel areas, which breaks the tiling).
        public static string TitleTag => $"[GWYF P{CoopConfig.Slot + 1}/{CoopConfig.Players} {CoopConfig.Layout}]";

        const int GWL_STYLE = -16;
        const long WS_POPUP = 0x80000000L, WS_VISIBLE = 0x10000000L, WS_CLIPSIBLINGS = 0x04000000L, WS_CLIPCHILDREN = 0x02000000L;
        const uint SWP_FRAMECHANGED = 0x0020, SWP_SHOWWINDOW = 0x0040, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

        IntPtr _hwnd;
        RectInt _target;

        IEnumerator Start()
        {
            if (CoopConfig.Layout == "none" || CoopConfig.Players <= 1) yield break;
            _target = ComputeTile();
            Plugin.Log.LogInfo($"Window tile: {_target}");

            // Let the game finish its own startup display handling first.
            yield return new WaitForSecondsRealtime(1f);
            Screen.SetResolution(_target.width, _target.height, FullScreenMode.Windowed);
            for (int i = 0; i < 100 && _hwnd == IntPtr.Zero; i++)
            {
                _hwnd = FindOwnWindow();
                if (_hwnd == IntPtr.Zero) yield return new WaitForSecondsRealtime(0.1f);
            }
            if (_hwnd == IntPtr.Zero) { Plugin.Log.LogWarning("Could not find own window; layout skipped."); yield break; }

            SetWindowTextW(_hwnd, "Gamble With Your Friends " + TitleTag);

            // Keep re-applying: the game or the window manager may move/resize us after scene changes.
            while (true)
            {
                Enforce();
                yield return new WaitForSecondsRealtime(2f);
            }
        }

        void Enforce()
        {
            if (Screen.fullScreenMode != FullScreenMode.Windowed || Screen.width != _target.width || Screen.height != _target.height)
                Screen.SetResolution(_target.width, _target.height, FullScreenMode.Windowed);

            long style = GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64();
            long wanted = WS_POPUP | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN;
            bool styleOk = (style & 0x00C00000L) == 0 && (style & 0x00040000L) == 0; // no WS_CAPTION / WS_THICKFRAME
            GetWindowRect(_hwnd, out RECT r);
            bool posOk = r.Left == _target.x && r.Top == _target.y && r.Right - r.Left == _target.width && r.Bottom - r.Top == _target.height;
            if (styleOk && posOk) return;
            if (!styleOk) SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(wanted));
            SetWindowPos(_hwnd, IntPtr.Zero, _target.x, _target.y, _target.width, _target.height,
                SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        static RectInt ComputeTile()
        {
            RectInt area = CoopConfig.Screen ?? new RectInt(0, 0,
                GetSystemMetrics(0) > 0 ? GetSystemMetrics(0) : Display.main.systemWidth,
                GetSystemMetrics(1) > 0 ? GetSystemMetrics(1) : Display.main.systemHeight);
            int n = CoopConfig.Players, i = Mathf.Clamp(CoopConfig.Slot, 0, n - 1);
            string layout = CoopConfig.Layout;
            if (layout == "auto") layout = n == 2 ? "rows" : "grid";

            if (layout == "rows")    // stacked top to bottom
            {
                int h = area.height / n;
                return new RectInt(area.x, area.y + i * h, area.width, h);
            }
            if (layout == "columns") // side by side
            {
                int w = area.width / n;
                return new RectInt(area.x + i * w, area.y, w, area.height);
            }
            // grid: 2x2 quadrants (player 3 bottom-left, player 4 bottom-right)
            int hw = area.width / 2, hh = area.height / 2;
            return new RectInt(area.x + (i % 2) * hw, area.y + (i / 2) * hh, hw, hh);
        }

        // Only looks at windows owned by this (main) thread and reads the class name, which
        // sends no window messages. Asking other threads' windows for their title can deadlock.
        static IntPtr FindOwnWindow()
        {
            uint me = (uint)Process.GetCurrentProcess().Id;
            uint myThread = GetCurrentThreadId();
            IntPtr found = IntPtr.Zero;
            var cls = new System.Text.StringBuilder(64);
            EnumWindows((h, l) =>
            {
                uint tid = GetWindowThreadProcessId(h, out uint pid);
                if (pid != me || tid != myThread || !IsWindowVisible(h)) return true;
                cls.Length = 0;
                GetClassNameW(h, cls, cls.Capacity);
                if (cls.ToString() != "UnityWndClass") return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }
    }
}
