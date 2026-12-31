using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeskTodo
{
    public sealed class DesktopHost : IDisposable
    {
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int GWLP_HWNDPARENT = -8;

        private const uint WS_MINIMIZEBOX = 0x00020000;
        private const uint WS_MAXIMIZEBOX = 0x00010000;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_APPWINDOW = 0x00040000;
        private const uint WS_EX_TOPMOST = 0x00000008;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;

        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_MAXIMIZE = 0xF030;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_ACTIVATE = 0x0006;
        private const int WM_DISPLAYCHANGE = 0x007E;

        private const uint GW_HWNDNEXT = 2;
        private const uint GW_HWNDPREV = 3;
        private const uint GA_ROOT = 2;

        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_SYSTEM_CAPTUREEND = 0x0009;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const int DWMWA_CLOAKED = 14;

        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void WinEventDelegate(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);
        }

        private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            return IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, dwNewLong);
        }

        private readonly Window _window;
        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private IntPtr _desktopHost;
        private IntPtr _winEventHook;
        private IntPtr _captureEndHook;
        private WinEventDelegate _winEventCallback;
        private uint _taskbarCreatedMsg;
        private DispatcherTimer _settleTimer;

        private bool _isInternalZOrder;

        public bool DesktopOwnerAttached { get; private set; }

        public DesktopHost(Window window)
        {
            _window = window;
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
            _settleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _settleTimer.Tick += delegate
            {
                _settleTimer.Stop();
                SendToDesktopLayer();
            };
        }

        public void Attach()
        {
            _hwnd = new WindowInteropHelper(_window).Handle;
            if (_hwnd == IntPtr.Zero) return;

            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }

            ConfigureWindowStyles();
            AttachDesktopOwner();
            InstallForegroundHook();
            SendToDesktopLayer();
        }

        private void ConfigureWindowStyles()
        {
            long style = GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64();
            style &= ~((long)WS_MINIMIZEBOX | (long)WS_MAXIMIZEBOX);
            SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(style));

            long exStyle = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
            exStyle |= (long)WS_EX_TOOLWINDOW;
            exStyle &= ~(long)WS_EX_APPWINDOW;
            SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

            SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        public static IntPtr FindDesktopHost()
        {
            // Win11 24H2/25H2 keeps SHELLDLL_DefView directly under Progman.
            IntPtr progman = FindWindow("Progman", "Program Manager");
            if (progman == IntPtr.Zero) progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) return progman;
            }

            // Win10 / Win11 23H2 or slideshow wallpaper may host SHELLDLL_DefView under WorkerW.
            IntPtr workerHost = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                IntPtr defView = FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero)
                {
                    workerHost = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            if (workerHost != IntPtr.Zero) return workerHost;
            IntPtr shell = GetShellWindow();
            return shell != IntPtr.Zero ? shell : progman;
        }

        private void AttachDesktopOwner()
        {
            _desktopHost = FindDesktopHost();
            if (_desktopHost != IntPtr.Zero)
            {
                // Setting desktop host as OWNER (not SetParent child) keeps per-pixel transparency,
                // DPI, and mouse/keyboard input intact while surviving Win+D Show Desktop natively.
                SetWindowLongPtr(_hwnd, GWLP_HWNDPARENT, _desktopHost);
                DesktopOwnerAttached = true;
            }
            else
            {
                DesktopOwnerAttached = false;
            }
        }

        private void InstallForegroundHook()
        {
            if (_winEventHook != IntPtr.Zero) return;
            _winEventCallback = new WinEventDelegate(OnShellWinEvent);
            _winEventHook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _winEventCallback, 0, 0, WINEVENT_OUTOFCONTEXT);
            _captureEndHook = SetWinEventHook(
                EVENT_SYSTEM_CAPTUREEND, EVENT_SYSTEM_CAPTUREEND,
                IntPtr.Zero, _winEventCallback, 0, 0, WINEVENT_OUTOFCONTEXT);
        }

        private void OnShellWinEvent(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_hwnd == IntPtr.Zero || !IsWindow(_hwnd)) return;

            if (eventType == EVENT_SYSTEM_CAPTUREEND)
            {
                // Screenshot tools (Win+Shift+S, Snipping Tool, WeChat, Snipaste) often tear down
                // their topmost overlay slightly after mouse capture ends.
                ScheduleDeferredSettle();
                return;
            }

            if (hwnd == _hwnd)
            {
                SendToDesktopLayer();
                return;
            }

            if (IsDesktopWindow(hwnd))
            {
                EnsureAboveDesktopHost();
            }
            else
            {
                SendToDesktopLayer();
                ScheduleDeferredSettle();
            }
        }

        private void ScheduleDeferredSettle()
        {
            if (_settleTimer == null) return;
            _settleTimer.Stop();
            _settleTimer.Start();
        }

        private bool IsDesktopWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr root = GetAncestor(hwnd, GA_ROOT);
            if (root == IntPtr.Zero) root = hwnd;
            if (_desktopHost != IntPtr.Zero && root == _desktopHost) return true;

            string cls = GetWindowClass(root);
            if (cls == "Progman") return true;
            if (cls == "WorkerW")
            {
                if (FindWindowEx(root, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return true;
            }
            return false;
        }

        private static string GetWindowClass(IntPtr hwnd)
        {
            var sb = new StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private bool IsRealVisibleAppWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || h == _hwnd || h == _desktopHost) return false;
            if (!IsWindowVisible(h) || IsIconic(h)) return false;

            long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            if ((ex & (long)WS_EX_TOPMOST) != 0) return false;

            int cloaked;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return false;
            }

            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            int w = r.Right - r.Left;
            int hgt = r.Bottom - r.Top;
            if (w <= 20 || hgt <= 20) return false;

            // Ignore small tool/tooltip helpers, but still detect full-size custom launchers (e.g. WeGame/CEF).
            if ((ex & (long)WS_EX_TOOLWINDOW) != 0 && (w <= 200 || hgt <= 200)) return false;

            string cls = GetWindowClass(h);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
            {
                return false;
            }
            return true;
        }

        private void EnsureDesktopHostFresh()
        {
            if (_desktopHost != IntPtr.Zero && IsWindow(_desktopHost))
            {
                if (FindWindowEx(_desktopHost, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    return;
                }
            }
            AttachDesktopOwner();
        }

        // Walks directly DOWN from _hwnd toward _desktopHost.
        // If any real visible app sits between _hwnd and _desktopHost, DeskTodo is provably floating over an app.
        // During Win+D, _desktopHost is immediately below _hwnd so this returns false without disturbing Win+D.
        private bool HasRealAppBetweenSelfAndDesktop(out IntPtr lowestAppBetween)
        {
            lowestAppBetween = IntPtr.Zero;
            IntPtr cur = GetWindow(_hwnd, GW_HWNDNEXT);
            int guard = 0;
            while (cur != IntPtr.Zero && cur != _desktopHost && guard < 4096)
            {
                guard++;
                if (IsRealVisibleAppWindow(cur))
                {
                    lowestAppBetween = cur;
                }
                cur = GetWindow(cur, GW_HWNDNEXT);
            }
            return lowestAppBetween != IntPtr.Zero;
        }

        // Walks UP from _desktopHost to see if any real visible app exists above the desktop (i.e. NOT Win+D).
        private bool HasAnyRealAppAboveDesktop()
        {
            if (_desktopHost == IntPtr.Zero) return false;
            IntPtr cur = GetWindow(_desktopHost, GW_HWNDPREV);
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 4096)
            {
                guard++;
                if (IsRealVisibleAppWindow(cur)) return true;
                cur = GetWindow(cur, GW_HWNDPREV);
            }
            return false;
        }

        private void EnsureAboveDesktopHost()
        {
            if (_hwnd == IntPtr.Zero) return;
            EnsureDesktopHostFresh();
            if (_desktopHost == IntPtr.Zero) return;

            IntPtr appBetween;
            if (HasRealAppBetweenSelfAndDesktop(out appBetween))
            {
                SinkBelowApps(appBetween);
                return;
            }

            if (HasAnyRealAppAboveDesktop()) return;

            // Truly no normal app above desktop (Win+D raised desktop): ensure visible right above desktop host.
            IntPtr prev = GetWindow(_desktopHost, GW_HWNDPREV);
            if (prev == _hwnd) return;

            _isInternalZOrder = true;
            try
            {
                SetWindowPos(_hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            finally
            {
                _isInternalZOrder = false;
            }
        }

        private void SinkBelowApps(IntPtr fallbackTargetApp)
        {
            // HWND_BOTTOM is a Win32 sentinel (not a cross-process HWND), so it ALWAYS succeeds even when
            // the app beneath DeskTodo is elevated / anti-cheat protected (e.g. WeGame, LoL, Task Manager).
            // Because _hwnd is owned by _desktopHost, Win32 clamps it strictly above desktop icons.
            IntPtr insertAfter = DesktopOwnerAttached ? HWND_BOTTOM : (fallbackTargetApp != IntPtr.Zero ? fallbackTargetApp : HWND_BOTTOM);

            _isInternalZOrder = true;
            try
            {
                SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

                // If Win11 owner-group Z-order still kept _hwnd above an app, briefly unown -> HWND_BOTTOM -> re-own.
                IntPtr stillBelow;
                if (DesktopOwnerAttached && _desktopHost != IntPtr.Zero && HasRealAppBetweenSelfAndDesktop(out stillBelow))
                {
                    SetWindowLongPtr(_hwnd, GWLP_HWNDPARENT, IntPtr.Zero);
                    SetWindowPos(_hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    SetWindowLongPtr(_hwnd, GWLP_HWNDPARENT, _desktopHost);
                }
            }
            finally
            {
                _isInternalZOrder = false;
            }
        }

        public void SendToDesktopLayer()
        {
            if (_hwnd == IntPtr.Zero) return;
            EnsureDesktopHostFresh();

            IntPtr appBetween;
            if (HasRealAppBetweenSelfAndDesktop(out appBetween))
            {
                SinkBelowApps(appBetween);
            }
            else if (_desktopHost == IntPtr.Zero)
            {
                SinkBelowApps(IntPtr.Zero);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if ((_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg) || msg == WM_DISPLAYCHANGE)
            {
                AttachDesktopOwner();
                SendToDesktopLayer();
                ScheduleDeferredSettle();
                return IntPtr.Zero;
            }

            if (msg == WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == SC_MINIMIZE || cmd == SC_MAXIMIZE)
                {
                    handled = true;
                    return IntPtr.Zero;
                }
            }
            else if (msg == WM_WINDOWPOSCHANGING && !_isInternalZOrder)
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                if ((wp.flags & SWP_NOZORDER) == 0)
                {
                    IntPtr appBetween;
                    if (HasRealAppBetweenSelfAndDesktop(out appBetween))
                    {
                        wp.hwndInsertAfter = DesktopOwnerAttached ? HWND_BOTTOM : appBetween;
                        Marshal.StructureToPtr(wp, lParam, true);
                    }
                    else if (HasAnyRealAppAboveDesktop())
                    {
                        // Already strictly below all visible apps -> block any click-activation Z-order lift.
                        wp.flags |= SWP_NOZORDER;
                        Marshal.StructureToPtr(wp, lParam, true);
                    }
                    else if (_desktopHost == IntPtr.Zero)
                    {
                        wp.hwndInsertAfter = HWND_BOTTOM;
                        Marshal.StructureToPtr(wp, lParam, true);
                    }
                }
            }
            else if (msg == WM_ACTIVATE && (wParam.ToInt32() & 0xFFFF) != 0)
            {
                _window.Dispatcher.BeginInvoke(new Action(SendToDesktopLayer));
            }

            return IntPtr.Zero;
        }

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRunValueName = "DeskTodo";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string val = key.GetValue(AppRunValueName) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        key.SetValue(AppRunValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(AppRunValueName) != null)
                        {
                            key.DeleteValue(AppRunValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_settleTimer != null)
            {
                _settleTimer.Stop();
            }
            if (_captureEndHook != IntPtr.Zero)
            {
                UnhookWinEvent(_captureEndHook);
                _captureEndHook = IntPtr.Zero;
            }
            if (_winEventHook != IntPtr.Zero)
            {
                UnhookWinEvent(_winEventHook);
                _winEventHook = IntPtr.Zero;
            }
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }
    }
}
