using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenGuard
{
    static class Program
    {
        private const string MutexName = "Local\\ScreenGuard_DisplayOnly_Mutex_v1";
        private const string OffNowEventName = "Local\\ScreenGuard_OffNow_Event_v1";
        private const string OnNowEventName = "Local\\ScreenGuard_OnNow_Event_v1";
        private const string RestoreBrightEventName = "Local\\ScreenGuard_RestoreBright_Event_v1";

        [STAThread]
        static void Main(string[] args)
        {
            Native.EnablePerMonitorDpiAwareness();

            bool diag = false;
            bool offNow = false;
            bool onNow = false;
            bool restoreBright = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].Trim().ToLowerInvariant();
                if (a == "--diag") diag = true;
                if (a == "--off-now") offNow = true;
                if (a == "--on-now") onNow = true;
                if (a == "--restore-brightness") restoreBright = true;
            }

            if (diag)
            {
                RunDiagnostics();
                return;
            }

            if (restoreBright)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(RestoreBrightEventName))
                    {
                        ev.Set();
                        return;
                    }
                }
                catch
                {
                    GuardConfig cfg = GuardConfig.Load(Path.Combine(GuardForm.GetAppDir(), "config.ini"));
                    MonitorController.ForceRestoreAllBrightnessSync(cfg.UsbHubMonitorMatch);
                    return;
                }
            }

            if (onNow)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(OnNowEventName))
                    {
                        ev.Set();
                        return;
                    }
                }
                catch
                {
                    GuardConfig cfg = GuardConfig.Load(Path.Combine(GuardForm.GetAppDir(), "config.ini"));
                    MonitorController.WakeDpmsFallback();
                    MonitorController.RecoverSavedBrightnessIfAny(cfg.UsbHubMonitorMatch);
                    return;
                }
            }

            if (offNow)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(OffNowEventName))
                    {
                        ev.Set();
                        return;
                    }
                }
                catch
                {
                    // Not running yet; fall through and launch with immediate off
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (GuardForm form = new GuardForm(OffNowEventName, OnNowEventName, RestoreBrightEventName, offNow))
                {
                    Application.Run(form);
                }
            }
        }

        private static void RunDiagnostics()
        {
            GuardConfig cfg = GuardConfig.Load(Path.Combine(GuardForm.GetAppDir(), "config.ini"));
            int state;
            int hr = Native.SHQueryUserNotificationState(out state);
            string fsApp = WindowWatcher.FindFullscreenApp();
            string keepApp = WindowWatcher.FindKeepAwakeApp(cfg.KeepAwakeProcesses);
            string mons = MonitorController.ProbeMonitorsSummary(cfg.UsbHubMonitorMatch);
            string msg = string.Format(
                "ScreenGuard diag OK | QUNS={0} (hr=0x{1:X}) | Fullscreen={2} | KeepAwakeApp={3} | StartupLnk={4}{5}{6}",
                state,
                hr,
                string.IsNullOrEmpty(fsApp) ? "False" : fsApp,
                string.IsNullOrEmpty(keepApp) ? "None" : keepApp,
                File.Exists(GuardForm.GetStartupShortcutPath()),
                Environment.NewLine,
                mons
            );
            string diagPath = Path.Combine(GuardForm.GetAppDir(), "diag.txt");
            Directory.CreateDirectory(GuardForm.GetAppDir());
            File.WriteAllText(diagPath, msg + Environment.NewLine, Encoding.UTF8);
        }
    }

    static class Native
    {
        public const int WM_INPUT = 0x00FF;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int WM_POWERBROADCAST = 0x0218;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_MOUSEACTIVATE = 0x0021;

        public const int MA_NOACTIVATE = 3;
        public const int SC_MONITORPOWER = 0xF170;
        public const int PBT_POWERSETTINGCHANGE = 0x8013;

        public const uint RIDEV_INPUTSINK = 0x00000100;
        public const uint RID_INPUT = 0x10000003;
        public const uint RIM_TYPEMOUSE = 0;
        public const uint RIM_TYPEKEYBOARD = 1;
        public const uint RIM_TYPEHID = 2;

        public const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;

        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;
        public const uint ES_CONTINUOUS = 0x80000000;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint VK_PAUSE = 0x13;

        public const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;

        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_CLOAKED = 14;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        public const uint MOUSEEVENTF_MOVE = 0x0001;

        public const byte VCP_BRIGHTNESS = 0x10;
        public const byte VCP_POWER_MODE = 0xD6;

        // GUID_CONSOLE_DISPLAY_STATE: 6FE69556-704A-47A0-8F24-C28D936FDA47
        public static Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct RAWMOUSE
        {
            [FieldOffset(0)] public ushort usFlags;
            [FieldOffset(4)] public ushort usButtonFlags;
            [FieldOffset(6)] public ushort usButtonData;
            [FieldOffset(8)] public uint ulRawButtons;
            [FieldOffset(12)] public int lLastX;
            [FieldOffset(16)] public int lLastY;
            [FieldOffset(20)] public uint ulExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POWERBROADCAST_SETTING
        {
            public Guid PowerSetting;
            public uint DataLength;
            public byte Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] RAWINPUTDEVICE[] pRawInputDevices,
            uint uiNumDevices,
            uint cbSize
        );

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputData(
            IntPtr hRawInput,
            uint uiCommand,
            IntPtr pData,
            ref uint pcbSize,
            uint cbSizeHeader
        );

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, uint Flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint dwAffinity);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMin, out uint pdwCur, out uint pdwMax);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        public static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (HANDLE)-4
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }
    }

    static class WindowWatcher
    {
        private static readonly int SelfPid = Process.GetCurrentProcess().Id;

        private static bool IsCloaked(IntPtr hWnd)
        {
            int cloaked = 0;
            if (Native.DwmGetWindowAttribute(hWnd, Native.DWMWA_CLOAKED, out cloaked, 4) == 0)
            {
                return cloaked != 0;
            }
            return false;
        }

        private static string SafeProcessName(uint pid)
        {
            if (pid == 0 || (int)pid == SelfPid) return "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string GetEffectiveProcessName(IntPtr hWnd)
        {
            uint pid = 0;
            Native.GetWindowThreadProcessId(hWnd, out pid);
            string pname = SafeProcessName(pid);

            // UWP / MSIX windows hosted inside ApplicationFrameHost own a child CoreWindow with the real app PID
            if (pname.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                string childName = null;
                Native.EnumChildWindows(hWnd, delegate(IntPtr child, IntPtr l)
                {
                    uint cpid = 0;
                    Native.GetWindowThreadProcessId(child, out cpid);
                    if (cpid != 0 && cpid != pid)
                    {
                        string cn = SafeProcessName(cpid);
                        if (!string.IsNullOrEmpty(cn) && !cn.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                        {
                            childName = cn;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
                if (!string.IsNullOrEmpty(childName)) return childName;
            }
            return pname;
        }

        private static bool IsSystemShellWindow(IntPtr hWnd, string cls, string pname)
        {
            if (hWnd == Native.GetShellWindow() || hWnd == Native.GetDesktopWindow()) return true;
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd"
                || cls == "Windows.UI.Core.CoreWindow" || cls == "ApplicationManager_ImmersiveShellWindow"
                || cls == "ForegroundStaging" || cls == "EdgeUiInputTopWndClass")
            {
                return true;
            }
            if (pname.Equals("explorer", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("SearchHost", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("LockApp", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("NVIDIA Overlay", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("NVIDIA Share", StringComparison.OrdinalIgnoreCase)
                || pname.Equals("GameBar", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        public static string FindKeepAwakeApp(string csvList)
        {
            if (string.IsNullOrWhiteSpace(csvList)) return null;
            string[] raw = csvList.Split(',');
            List<string> tokens = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string t = raw[i].Trim();
                if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - 4);
                }
                if (t.Length > 0) tokens.Add(t);
            }
            if (tokens.Count == 0) return null;

            string matched = null;
            Native.EnumWindows(delegate(IntPtr hWnd, IntPtr l)
            {
                if (!Native.IsWindowVisible(hWnd) || Native.IsIconic(hWnd) || IsCloaked(hWnd))
                {
                    return true;
                }

                Native.RECT r;
                if (!Native.GetWindowRect(hWnd, out r)) return true;
                if ((r.Right - r.Left) < 80 || (r.Bottom - r.Top) < 80) return true;

                string pname = GetEffectiveProcessName(hWnd);
                if (string.IsNullOrEmpty(pname)) return true;

                for (int i = 0; i < tokens.Count; i++)
                {
                    if (pname.Equals(tokens[i], StringComparison.OrdinalIgnoreCase))
                    {
                        matched = pname;
                        return false;
                    }
                }

                // Fallback: match window title for UWP / packaged apps (e.g. "Elgato Studio")
                StringBuilder titleSb = new StringBuilder(160);
                if (Native.GetWindowText(hWnd, titleSb, titleSb.Capacity) > 0)
                {
                    string title = titleSb.ToString();
                    for (int i = 0; i < tokens.Count; i++)
                    {
                        string spaced = tokens[i].Replace('.', ' ');
                        if (title.IndexOf(spaced, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = spaced;
                            return false;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);

            return matched;
        }

        public static string FindFullscreenApp()
        {
            // Never trust QUNS_BUSY (2): Windows 11 Do-Not-Disturb / Focus Assist sets QUNS_BUSY!
            int state;
            if (Native.SHQueryUserNotificationState(out state) == 0 && state == Native.QUNS_RUNNING_D3D_FULL_SCREEN)
            {
                return "D3D-Fullscreen";
            }

            string found = null;
            Native.EnumWindows(delegate(IntPtr hWnd, IntPtr l)
            {
                if (!Native.IsWindowVisible(hWnd) || Native.IsIconic(hWnd) || IsCloaked(hWnd))
                {
                    return true;
                }

                uint pid = 0;
                Native.GetWindowThreadProcessId(hWnd, out pid);
                if ((int)pid == SelfPid) return true;

                // Ignore click-through / tool / non-activatable overlays (NVIDIA Overlay, GameBar, etc.)
                int exStyle = Native.GetWindowLong(hWnd, Native.GWL_EXSTYLE);
                if ((exStyle & (Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0)
                {
                    return true;
                }

                Native.RECT wr;
                if (!Native.GetWindowRect(hWnd, out wr)) return true;

                IntPtr hMon = Native.MonitorFromWindow(hWnd, Native.MONITOR_DEFAULTTONEAREST);
                if (hMon == IntPtr.Zero) return true;
                Native.MONITORINFO mi = new Native.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
                if (!Native.GetMonitorInfo(hMon, ref mi)) return true;

                bool coversMonitor = wr.Left <= mi.rcMonitor.Left + 2
                    && wr.Top <= mi.rcMonitor.Top + 2
                    && wr.Right >= mi.rcMonitor.Right - 2
                    && wr.Bottom >= mi.rcMonitor.Bottom - 2;
                if (!coversMonitor) return true;

                StringBuilder clsSb = new StringBuilder(64);
                Native.GetClassName(hWnd, clsSb, clsSb.Capacity);
                string cls = clsSb.ToString();
                string pname = GetEffectiveProcessName(hWnd);
                if (IsSystemShellWindow(hWnd, cls, pname)) return true;

                int style = Native.GetWindowLong(hWnd, Native.GWL_STYLE);
                bool hasCaption = (style & Native.WS_CAPTION) == Native.WS_CAPTION;
                bool isZoomed = Native.IsZoomed(hWnd);

                // Normal maximized desktop windows (Chrome/IDE/etc.) have IsZoomed=true and WS_CAPTION.
                // True fullscreen video/games either remove WS_CAPTION or are not WS_MAXIMIZE while covering rcMonitor.
                if (isZoomed && hasCaption) return true;

                bool monitorHasTaskbar = mi.rcWork.Left != mi.rcMonitor.Left
                    || mi.rcWork.Top != mi.rcMonitor.Top
                    || mi.rcWork.Right != mi.rcMonitor.Right
                    || mi.rcWork.Bottom != mi.rcMonitor.Bottom;

                if (monitorHasTaskbar)
                {
                    found = string.IsNullOrEmpty(pname) ? "Fullscreen" : pname;
                    return false;
                }
                else if (!hasCaption && !isZoomed)
                {
                    found = string.IsNullOrEmpty(pname) ? "Fullscreen" : pname;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }
    }

    sealed class BlackoutCurtain : Form
    {
        public BlackoutCurtain(Rectangle bounds)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            TopMost = true;
            Enabled = false;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOPMOST
                    | Native.WS_EX_TRANSPARENT
                    | Native.WS_EX_TOOLWINDOW
                    | Native.WS_EX_NOACTIVATE
                    | Native.WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Exclude from screen captures (BitBlt / DXGI / Playwright / Unity / OBS)
            Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)Native.MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        public void EnsureTopmostNoActivate()
        {
            if (IsHandleCreated)
            {
                Native.SetWindowPos(
                    Handle,
                    Native.HWND_TOPMOST,
                    0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW
                );
            }
        }
    }

    static class MonitorController
    {
        private static readonly object _ddcLock = new object();
        // Keyed by stable hardware DeviceID (never volatile EnumDisplayMonitors index!)
        private static readonly Dictionary<string, uint> _savedBrightness = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, uint> _normalBrightness = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        private static int _ddcGen = 0;

        private static string SavedBrightnessPath()
        {
            return Path.Combine(GuardForm.GetAppDir(), "saved_brightness.ini");
        }

        private static string NormalBrightnessPath()
        {
            return Path.Combine(GuardForm.GetAppDir(), "normal_brightness.ini");
        }

        private static string GetMonitorStableId(IntPtr hMon, string desc, int fallbackIdx)
        {
            try
            {
                Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
                if (Native.GetMonitorInfo(hMon, ref mi) && !string.IsNullOrEmpty(mi.szDevice))
                {
                    Native.DISPLAY_DEVICE dd = new Native.DISPLAY_DEVICE();
                    dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                    if (Native.EnumDisplayDevices(mi.szDevice, 0, ref dd, Native.EDD_GET_DEVICE_INTERFACE_NAME)
                        && !string.IsNullOrEmpty(dd.DeviceID))
                    {
                        return dd.DeviceID.Trim();
                    }
                    return mi.szDevice.Trim();
                }
            }
            catch { }
            return (desc ?? "Mon") + "#" + fallbackIdx;
        }

        public static string ProbeMonitorsSummary(string usbHubMatch)
        {
            StringBuilder sb = new StringBuilder();
            int idx = 0;
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data)
            {
                idx++;
                uint count = 0;
                if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return true;
                Native.PHYSICAL_MONITOR[] arr = new Native.PHYSICAL_MONITOR[count];
                if (Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                {
                    for (int i = 0; i < count; i++)
                    {
                        uint mn, cur, mx;
                        bool okB = Native.GetMonitorBrightness(arr[i].hPhysicalMonitor, out mn, out cur, out mx);
                        bool keepHubAwake = IsUsbHubHostMonitor(arr[i].szPhysicalMonitorDescription, usbHubMatch);
                        string id = GetMonitorStableId(hMon, arr[i].szPhysicalMonitorDescription, idx);
                        sb.AppendFormat(
                            "Mon#{0}: '{1}' Bright={2}({3}) KeepHubAwake={4} ID={5}{6}",
                            idx, arr[i].szPhysicalMonitorDescription, okB, cur, keepHubAwake, id, Environment.NewLine
                        );
                    }
                    Native.DestroyPhysicalMonitors(count, arr);
                }
                return true;
            }, IntPtr.Zero);
            return sb.ToString().TrimEnd();
        }

        private static bool IsUsbHubHostMonitor(string desc, string usbHubMatch)
        {
            if (string.IsNullOrEmpty(usbHubMatch) || usbHubMatch.Trim() == "*")
            {
                return true;
            }
            if (string.IsNullOrEmpty(desc)) return false;
            string u = desc.ToUpperInvariant();
            string[] tokens = usbHubMatch.Split(',');
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i].Trim().ToUpperInvariant();
                if (tok.Length > 0 && u.Contains(tok))
                {
                    return true;
                }
            }
            return false;
        }

        private static void LoadDictFromFile(string path, Dictionary<string, uint> target)
        {
            if (!File.Exists(path)) return;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    int eq = line.LastIndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string vStr = line.Substring(eq + 1).Trim();
                    uint v;
                    if (k.Length > 0 && uint.TryParse(vStr, out v))
                    {
                        target[k] = v;
                    }
                }
            }
            catch { }
        }

        private static void SaveDictToFile(string path, Dictionary<string, uint> dict)
        {
            try
            {
                if (dict.Count == 0)
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, uint> kv in dict)
                {
                    sb.AppendLine(kv.Key + "=" + kv.Value);
                }
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static void SnapshotNormalBrightnessAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_ddcLock)
                {
                    LoadDictFromFile(NormalBrightnessPath(), _normalBrightness);
                    bool changed = false;
                    int idx = 0;
                    Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data)
                    {
                        idx++;
                        uint count = 0;
                        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return true;
                        Native.PHYSICAL_MONITOR[] arr = new Native.PHYSICAL_MONITOR[count];
                        if (Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                        {
                            for (int i = 0; i < count; i++)
                            {
                                uint mn, cur, mx;
                                if (Native.GetMonitorBrightness(arr[i].hPhysicalMonitor, out mn, out cur, out mx) && cur >= 20)
                                {
                                    string id = GetMonitorStableId(hMon, arr[i].szPhysicalMonitorDescription, idx);
                                    uint prev;
                                    if (!_normalBrightness.TryGetValue(id, out prev) || prev != cur)
                                    {
                                        _normalBrightness[id] = cur;
                                        changed = true;
                                    }
                                }
                            }
                            Native.DestroyPhysicalMonitors(count, arr);
                        }
                        return true;
                    }, IntPtr.Zero);
                    if (changed)
                    {
                        SaveDictToFile(NormalBrightnessPath(), _normalBrightness);
                    }
                }
            });
        }

        public static void RecoverSavedBrightnessIfAny(string usbHubMatch)
        {
            lock (_ddcLock)
            {
                LoadDictFromFile(NormalBrightnessPath(), _normalBrightness);
                if (!File.Exists(SavedBrightnessPath())) return;
                _savedBrightness.Clear();
                LoadDictFromFile(SavedBrightnessPath(), _savedBrightness);
            }
            if (_savedBrightness.Count > 0)
            {
                RestoreSafeBlackoutSync(usbHubMatch);
            }
        }

        private static bool SetBrightnessVerified(IntPtr pm, uint target, int maxRetries)
        {
            int[] delays = new int[] { 80, 250, 500, 900, 1400 };
            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                bool ok = Native.SetMonitorBrightness(pm, target);
                int waitMs = attempt < delays.Length ? delays[attempt] : 1000;
                Thread.Sleep(waitMs);
                uint mn, cur, mx;
                if (ok && Native.GetMonitorBrightness(pm, out mn, out cur, out mx))
                {
                    if (Math.Abs((int)cur - (int)target) <= 2)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static void ApplySafeBlackoutAsync(string usbHubMatch)
        {
            int myGen = Interlocked.Increment(ref _ddcGen);
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_ddcLock)
                {
                    if (Volatile.Read(ref _ddcGen) != myGen) return;
                    int idx = 0;
                    Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data)
                    {
                        if (Volatile.Read(ref _ddcGen) != myGen) return false;
                        idx++;
                        uint count = 0;
                        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return true;
                        Native.PHYSICAL_MONITOR[] arr = new Native.PHYSICAL_MONITOR[count];
                        if (Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                        {
                            for (int i = 0; i < count; i++)
                            {
                                if (Volatile.Read(ref _ddcGen) != myGen) break;
                                IntPtr pm = arr[i].hPhysicalMonitor;
                                string desc = arr[i].szPhysicalMonitorDescription;
                                bool keepHub = IsUsbHubHostMonitor(desc, usbHubMatch);
                                string id = GetMonitorStableId(hMon, desc, idx);

                                if (keepHub)
                                {
                                    // Keep monitor USB/KVM hub powered: dim backlight to 0 via DDC/CI + blackout curtain
                                    uint mn, cur, mx;
                                    if (Native.GetMonitorBrightness(pm, out mn, out cur, out mx))
                                    {
                                        if (!_savedBrightness.ContainsKey(id) && cur > 5)
                                        {
                                            _savedBrightness[id] = cur;
                                            _normalBrightness[id] = cur;
                                            // Persist BEFORE changing brightness so a crash/wake never loses original brightness
                                            SaveDictToFile(SavedBrightnessPath(), _savedBrightness);
                                            SaveDictToFile(NormalBrightnessPath(), _normalBrightness);
                                        }
                                        Native.SetMonitorBrightness(pm, mn);
                                    }
                                }
                                else
                                {
                                    // Non-hub monitors: put directly into hardware standby (0xD6=4) WITHOUT altering their brightness register!
                                    // That way their backlight turns completely off, and when they wake (0xD6=1) they immediately return at native brightness.
                                    Native.SetVCPFeature(pm, Native.VCP_POWER_MODE, 4);
                                }
                            }
                            Native.DestroyPhysicalMonitors(count, arr);
                        }
                        return true;
                    }, IntPtr.Zero);
                }
            });
        }

        public static void RestoreSafeBlackoutAsync(string usbHubMatch)
        {
            int myGen = Interlocked.Increment(ref _ddcGen);
            ThreadPool.QueueUserWorkItem(delegate
            {
                RestoreSafeBlackoutCore(myGen, usbHubMatch);
            });
        }

        public static void RestoreSafeBlackoutSync(string usbHubMatch)
        {
            int myGen = Interlocked.Increment(ref _ddcGen);
            RestoreSafeBlackoutCore(myGen, usbHubMatch);
        }

        private static void RestoreSafeBlackoutCore(int myGen, string usbHubMatch)
        {
            lock (_ddcLock)
            {
                int idx = 0;
                List<string> restoredIds = new List<string>();
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data)
                {
                    if (Volatile.Read(ref _ddcGen) != myGen) return false;
                    idx++;
                    uint count = 0;
                    if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return true;
                    Native.PHYSICAL_MONITOR[] arr = new Native.PHYSICAL_MONITOR[count];
                    if (Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                    {
                        for (int i = 0; i < count; i++)
                        {
                            IntPtr pm = arr[i].hPhysicalMonitor;
                            string desc = arr[i].szPhysicalMonitorDescription;
                            bool keepHub = IsUsbHubHostMonitor(desc, usbHubMatch);
                            string id = GetMonitorStableId(hMon, desc, idx);

                            if (!keepHub)
                            {
                                Native.SetVCPFeature(pm, Native.VCP_POWER_MODE, 1);
                            }

                            uint saved;
                            if (_savedBrightness.TryGetValue(id, out saved))
                            {
                                if (!keepHub)
                                {
                                    // Give waking standby monitor time before sending DDC brightness
                                    Thread.Sleep(400);
                                }
                                if (SetBrightnessVerified(pm, saved, 5))
                                {
                                    restoredIds.Add(id);
                                }
                            }
                        }
                        Native.DestroyPhysicalMonitors(count, arr);
                    }
                    return true;
                }, IntPtr.Zero);

                for (int i = 0; i < restoredIds.Count; i++)
                {
                    _savedBrightness.Remove(restoredIds[i]);
                }
                SaveDictToFile(SavedBrightnessPath(), _savedBrightness);
            }
        }

        public static void ForceRestoreAllBrightnessAsync(string usbHubMatch)
        {
            int myGen = Interlocked.Increment(ref _ddcGen);
            ThreadPool.QueueUserWorkItem(delegate
            {
                ForceRestoreAllBrightnessCore(myGen, usbHubMatch);
            });
        }

        public static void ForceRestoreAllBrightnessSync(string usbHubMatch)
        {
            int myGen = Interlocked.Increment(ref _ddcGen);
            ForceRestoreAllBrightnessCore(myGen, usbHubMatch);
        }

        private static void ForceRestoreAllBrightnessCore(int myGen, string usbHubMatch)
        {
            WakeDpmsFallback();
            lock (_ddcLock)
            {
                LoadDictFromFile(NormalBrightnessPath(), _normalBrightness);
                LoadDictFromFile(SavedBrightnessPath(), _savedBrightness);

                int idx = 0;
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data)
                {
                    if (Volatile.Read(ref _ddcGen) != myGen) return false;
                    idx++;
                    uint count = 0;
                    if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return true;
                    Native.PHYSICAL_MONITOR[] arr = new Native.PHYSICAL_MONITOR[count];
                    if (Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                    {
                        for (int i = 0; i < count; i++)
                        {
                            IntPtr pm = arr[i].hPhysicalMonitor;
                            string desc = arr[i].szPhysicalMonitorDescription;
                            string id = GetMonitorStableId(hMon, desc, idx);

                            Native.SetVCPFeature(pm, Native.VCP_POWER_MODE, 1);
                            Thread.Sleep(200);

                            uint target = 0;
                            uint saved;
                            if (_savedBrightness.TryGetValue(id, out saved) && saved >= 20)
                            {
                                target = saved;
                            }
                            else if (_normalBrightness.TryGetValue(id, out saved) && saved >= 20)
                            {
                                target = saved;
                            }
                            else
                            {
                                uint mn, cur, mx;
                                if (Native.GetMonitorBrightness(pm, out mn, out cur, out mx) && cur < 20)
                                {
                                    target = 80;
                                }
                            }

                            if (target > 0 && SetBrightnessVerified(pm, target, 5))
                            {
                                _savedBrightness.Remove(id);
                            }
                        }
                        Native.DestroyPhysicalMonitors(count, arr);
                    }
                    return true;
                }, IntPtr.Zero);

                SaveDictToFile(SavedBrightnessPath(), _savedBrightness);
            }
        }

        public static void WakeDpmsFallback()
        {
            Native.SetThreadExecutionState(Native.ES_DISPLAY_REQUIRED);
            Native.PostMessage((IntPtr)0xFFFF, Native.WM_SYSCOMMAND, (IntPtr)Native.SC_MONITORPOWER, (IntPtr)(-1));
            Native.mouse_event(Native.MOUSEEVENTF_MOVE, 1, 0, 0, UIntPtr.Zero);
            Thread.Sleep(40);
            Native.mouse_event(Native.MOUSEEVENTF_MOVE, -1, 0, 0, UIntPtr.Zero);
        }
    }

    sealed class GuardConfig
    {
        public int TimeoutMinutes = 5;
        public bool IgnoreFullscreen = true;
        public bool IgnoreKeepAwakeApps = true;
        public string KeepAwakeProcesses = "Elgato.Studio,4KCaptureUtility,obs64";
        public bool AutoReOffWhenAgentsWake = true;
        public bool KeepSystemAwake = true;
        public bool Paused = false;
        public bool SafeUsbHubMode = true;
        public string UsbHubMonitorMatch = "*";

        public static GuardConfig Load(string path)
        {
            GuardConfig cfg = new GuardConfig();
            if (!File.Exists(path)) return cfg;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    int iv;
                    if (key == "TimeoutMinutes" && int.TryParse(val, out iv) && iv >= 1 && iv <= 240)
                        cfg.TimeoutMinutes = iv;
                    else if (key == "IgnoreFullscreen")
                        cfg.IgnoreFullscreen = IsTrue(val);
                    else if (key == "IgnoreKeepAwakeApps")
                        cfg.IgnoreKeepAwakeApps = IsTrue(val);
                    else if (key == "KeepAwakeProcesses")
                        cfg.KeepAwakeProcesses = val;
                    else if (key == "AutoReOffWhenAgentsWake")
                        cfg.AutoReOffWhenAgentsWake = IsTrue(val);
                    else if (key == "KeepSystemAwake")
                        cfg.KeepSystemAwake = IsTrue(val);
                    else if (key == "Paused")
                        cfg.Paused = IsTrue(val);
                    else if (key == "SafeUsbHubMode")
                        cfg.SafeUsbHubMode = IsTrue(val);
                    else if (key == "UsbHubMonitorMatch")
                        cfg.UsbHubMonitorMatch = val;
                }
            }
            catch { }
            return cfg;
        }

        private static bool IsTrue(string val)
        {
            return val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void Save(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("TimeoutMinutes=" + TimeoutMinutes);
                sb.AppendLine("SafeUsbHubMode=" + (SafeUsbHubMode ? "1" : "0"));
                sb.AppendLine("UsbHubMonitorMatch=" + UsbHubMonitorMatch);
                sb.AppendLine("IgnoreFullscreen=" + (IgnoreFullscreen ? "1" : "0"));
                sb.AppendLine("IgnoreKeepAwakeApps=" + (IgnoreKeepAwakeApps ? "1" : "0"));
                sb.AppendLine("KeepAwakeProcesses=" + KeepAwakeProcesses);
                sb.AppendLine("AutoReOffWhenAgentsWake=" + (AutoReOffWhenAgentsWake ? "1" : "0"));
                sb.AppendLine("KeepSystemAwake=" + (KeepSystemAwake ? "1" : "0"));
                sb.AppendLine("Paused=" + (Paused ? "1" : "0"));
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    sealed class GuardForm : Form
    {
        private const int HotkeyIdOffNow = 1001;
        private static readonly int[] TimeoutChoices = new int[] { 1, 2, 3, 5, 10, 15, 30 };

        private readonly GuardConfig _cfg;
        private readonly string _cfgPath;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miStatus;
        private readonly ToolStripMenuItem _miOffNow;
        private readonly ToolStripMenuItem _miRestoreBright;
        private readonly ToolStripMenuItem _miModeSafe;
        private readonly ToolStripMenuItem _miModeDpms;
        private readonly ToolStripMenuItem _miPause;
        private readonly ToolStripMenuItem _miIgnoreFs;
        private readonly ToolStripMenuItem _miIgnoreApps;
        private readonly ToolStripMenuItem _miAutoReOff;
        private readonly ToolStripMenuItem _miKeepAwake;
        private readonly ToolStripMenuItem _miAutostart;
        private readonly List<ToolStripMenuItem> _timeoutItems = new List<ToolStripMenuItem>();

        private readonly Icon _iconActive;
        private readonly Icon _iconPaused;
        private readonly Icon _iconOff;

        private readonly List<BlackoutCurtain> _curtains = new List<BlackoutCurtain>();

        private readonly System.Windows.Forms.Timer _tickTimer;
        private readonly EventWaitHandle _offNowEvent;
        private readonly EventWaitHandle _onNowEvent;
        private readonly EventWaitHandle _restoreBrightEvent;
        private readonly Thread _eventThread;
        private volatile bool _shuttingDown;

        private IntPtr _powerNotifyHandle = IntPtr.Zero;
        private bool _hotkeyRegistered;

        private long _lastHumanInputMs;
        private long _lastOffCommandMs;
        private long _manualGraceUntilMs;
        private long _pendingManualOffAtMs;
        private long _lastKeepAwakeRefreshMs;
        private long _lastInhibitCheckMs;

        private long _mouseJitterWindowStartMs;
        private int _mouseJitterAccum;

        private int _displayState = 1;
        private bool _awayTurnedOffByUs;
        private bool _awayUsedSafeMode;
        private int _consecutiveOffAttempts;
        private string _activeInhibitor = null;

        private IntPtr _rawBuf = IntPtr.Zero;
        private uint _rawBufSize = 0;

        public GuardForm(string offNowEventName, string onNowEventName, string restoreBrightEventName, bool startOffNow)
        {
            _cfgPath = Path.Combine(GetAppDir(), "config.ini");
            _cfg = GuardConfig.Load(_cfgPath);
            _cfg.Save(_cfgPath);

            MonitorController.RecoverSavedBrightnessIfAny(_cfg.UsbHubMonitorMatch);
            MonitorController.SnapshotNormalBrightnessAsync();

            long now = NowMs();
            _lastHumanInputMs = now;
            _lastOffCommandMs = 0;
            _manualGraceUntilMs = 0;
            _pendingManualOffAtMs = 0;
            _lastKeepAwakeRefreshMs = 0;
            _lastInhibitCheckMs = 0;

            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            Opacity = 0;
            Size = new Size(1, 1);

            _iconActive = CreateMonitorIcon(Color.FromArgb(46, 204, 113), false);
            _iconPaused = CreateMonitorIcon(Color.FromArgb(241, 196, 15), false);
            _iconOff = CreateMonitorIcon(Color.FromArgb(142, 124, 240), true);

            _menu = new ContextMenuStrip();
            _menu.Opening += delegate { RefreshMenuState(); };

            _miStatus = new ToolStripMenuItem("Статус...");
            _miStatus.Enabled = false;
            _menu.Items.Add(_miStatus);

            _miOffNow = new ToolStripMenuItem("Погасить экраны сейчас (Ctrl+Alt+Pause)");
            _miOffNow.Click += delegate { ScheduleManualOff(); };
            _menu.Items.Add(_miOffNow);

            _miRestoreBright = new ToolStripMenuItem("Восстановить яркость всех мониторов");
            _miRestoreBright.Click += delegate
            {
                WakeFromAway("manual restore brightness");
                MonitorController.ForceRestoreAllBrightnessAsync(_cfg.UsbHubMonitorMatch);
            };
            _menu.Items.Add(_miRestoreBright);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miModeRoot = new ToolStripMenuItem("Режим гашения");
            _miModeSafe = new ToolStripMenuItem("Безопасный (USB-хаб монитора не отваливается)");
            _miModeSafe.Click += delegate
            {
                _cfg.SafeUsbHubMode = true;
                _cfg.Save(_cfgPath);
                RefreshMenuState();
            };
            _miModeDpms = new ToolStripMenuItem("Полный DPMS (выкл. питание всех мониторов)");
            _miModeDpms.Click += delegate
            {
                _cfg.SafeUsbHubMode = false;
                _cfg.Save(_cfgPath);
                RefreshMenuState();
            };
            miModeRoot.DropDownItems.Add(_miModeSafe);
            miModeRoot.DropDownItems.Add(_miModeDpms);
            _menu.Items.Add(miModeRoot);

            ToolStripMenuItem miTimeoutRoot = new ToolStripMenuItem("Таймаут отключения");
            for (int i = 0; i < TimeoutChoices.Length; i++)
            {
                int mins = TimeoutChoices[i];
                ToolStripMenuItem item = new ToolStripMenuItem(mins + " мин");
                item.Tag = mins;
                item.Click += delegate
                {
                    _cfg.TimeoutMinutes = mins;
                    _cfg.Save(_cfgPath);
                    RefreshMenuState();
                    UpdateTrayVisuals();
                };
                _timeoutItems.Add(item);
                miTimeoutRoot.DropDownItems.Add(item);
            }
            _menu.Items.Add(miTimeoutRoot);

            _miIgnoreApps = new ToolStripMenuItem("Не гасить при открытом Elgato Studio / OBS");
            _miIgnoreApps.CheckOnClick = true;
            _miIgnoreApps.Checked = _cfg.IgnoreKeepAwakeApps;
            _miIgnoreApps.Click += delegate
            {
                _cfg.IgnoreKeepAwakeApps = _miIgnoreApps.Checked;
                _cfg.Save(_cfgPath);
                UpdateInhibitor(true);
                UpdateTrayVisuals();
            };
            _menu.Items.Add(_miIgnoreApps);

            _miIgnoreFs = new ToolStripMenuItem("Не гасить в полноэкранных видео/играх");
            _miIgnoreFs.CheckOnClick = true;
            _miIgnoreFs.Checked = _cfg.IgnoreFullscreen;
            _miIgnoreFs.Click += delegate
            {
                _cfg.IgnoreFullscreen = _miIgnoreFs.Checked;
                _cfg.Save(_cfgPath);
                UpdateInhibitor(true);
                UpdateTrayVisuals();
            };
            _menu.Items.Add(_miIgnoreFs);

            _miAutoReOff = new ToolStripMenuItem("Повторно гасить, если агент разбудил экран");
            _miAutoReOff.CheckOnClick = true;
            _miAutoReOff.Checked = _cfg.AutoReOffWhenAgentsWake;
            _miAutoReOff.Click += delegate
            {
                _cfg.AutoReOffWhenAgentsWake = _miAutoReOff.Checked;
                _cfg.Save(_cfgPath);
            };
            _menu.Items.Add(_miAutoReOff);

            _miKeepAwake = new ToolStripMenuItem("Держать ПК включённым (не давать уснуть)");
            _miKeepAwake.CheckOnClick = true;
            _miKeepAwake.Checked = _cfg.KeepSystemAwake;
            _miKeepAwake.Click += delegate
            {
                _cfg.KeepSystemAwake = _miKeepAwake.Checked;
                _cfg.Save(_cfgPath);
                ApplySystemKeepAwake(true);
            };
            _menu.Items.Add(_miKeepAwake);

            _miAutostart = new ToolStripMenuItem("Автозапуск с Windows");
            _miAutostart.CheckOnClick = true;
            _miAutostart.Checked = File.Exists(GetStartupShortcutPath());
            _miAutostart.Click += delegate
            {
                SetAutostart(_miAutostart.Checked);
                _miAutostart.Checked = File.Exists(GetStartupShortcutPath());
            };
            _menu.Items.Add(_miAutostart);

            ToolStripMenuItem miOpenCfg = new ToolStripMenuItem("Открыть config.ini (исключения и настройки)");
            miOpenCfg.Click += delegate
            {
                try { Process.Start("notepad.exe", _cfgPath); } catch { }
            };
            _menu.Items.Add(miOpenCfg);

            _menu.Items.Add(new ToolStripSeparator());

            _miPause = new ToolStripMenuItem("Пауза (не гасить экраны)");
            _miPause.CheckOnClick = true;
            _miPause.Checked = _cfg.Paused;
            _miPause.Click += delegate
            {
                _cfg.Paused = _miPause.Checked;
                if (_cfg.Paused)
                {
                    WakeFromAway("paused");
                    _pendingManualOffAtMs = 0;
                }
                else
                {
                    _lastHumanInputMs = NowMs();
                }
                _cfg.Save(_cfgPath);
                UpdateTrayVisuals();
            };
            _menu.Items.Add(_miPause);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miExit = new ToolStripMenuItem("Выход");
            miExit.Click += delegate { ExitApp(); };
            _menu.Items.Add(miExit);

            _tray = new NotifyIcon();
            _tray.Icon = _iconActive;
            _tray.ContextMenuStrip = _menu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ScheduleManualOff(); };

            if (!IsHandleCreated) CreateHandle();

            RegisterRawInput();
            RegisterPowerNotifications();
            RegisterGlobalHotkey();
            ApplySystemKeepAwake(true);

            SystemEvents.SessionEnding += OnSessionEnding;

            _offNowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, offNowEventName);
            _onNowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, onNowEventName);
            _restoreBrightEvent = new EventWaitHandle(false, EventResetMode.AutoReset, restoreBrightEventName);
            _eventThread = new Thread(WaitEventsLoop);
            _eventThread.IsBackground = true;
            _eventThread.Start();

            _tickTimer = new System.Windows.Forms.Timer();
            _tickTimer.Interval = 1000;
            _tickTimer.Tick += OnTick;
            _tickTimer.Start();

            UpdateInhibitor(true);
            UpdateTrayVisuals();
            Log("Started. Timeout=" + _cfg.TimeoutMinutes + "m SafeUsbHub=" + _cfg.SafeUsbHubMode
                + " HubMatch=" + _cfg.UsbHubMonitorMatch + " IgnoreFS=" + _cfg.IgnoreFullscreen
                + " IgnoreApps=" + _cfg.IgnoreKeepAwakeApps + " KeepAwake=" + _cfg.KeepSystemAwake);

            if (startOffNow)
            {
                ScheduleManualOff();
            }
        }

        public static long NowMs()
        {
            return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        }

        public static string GetAppDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ScreenGuard"
            );
        }

        public static string GetStartupShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                "ScreenGuard.lnk"
            );
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            HideCurtains();
            MonitorController.RestoreSafeBlackoutSync(_cfg.UsbHubMonitorMatch);
        }

        private void WaitEventsLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _offNowEvent, _onNowEvent, _restoreBrightEvent };
            while (!_shuttingDown)
            {
                try
                {
                    int idx = WaitHandle.WaitAny(handles, 500);
                    if (_shuttingDown) break;
                    if (idx == 0)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { ScheduleManualOff(); }); } catch { }
                    }
                    else if (idx == 1)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { WakeFromAway("cli --on-now"); }); } catch { }
                    }
                    else if (idx == 2)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                WakeFromAway("cli --restore-brightness");
                                MonitorController.ForceRestoreAllBrightnessAsync(_cfg.UsbHubMonitorMatch);
                            });
                        }
                        catch { }
                    }
                }
                catch
                {
                    break;
                }
            }
        }

        private void RegisterRawInput()
        {
            Native.RAWINPUTDEVICE[] core = new Native.RAWINPUTDEVICE[2];
            core[0].usUsagePage = 0x01;
            core[0].usUsage = 0x02; // Mouse
            core[0].dwFlags = Native.RIDEV_INPUTSINK;
            core[0].hwndTarget = Handle;

            core[1].usUsagePage = 0x01;
            core[1].usUsage = 0x06; // Keyboard
            core[1].dwFlags = Native.RIDEV_INPUTSINK;
            core[1].hwndTarget = Handle;

            bool ok = Native.RegisterRawInputDevices(core, (uint)core.Length, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
            if (!ok)
            {
                Log("WARN: RegisterRawInputDevices(core) failed: " + Marshal.GetLastWin32Error());
            }

            try
            {
                Native.RAWINPUTDEVICE[] pads = new Native.RAWINPUTDEVICE[2];
                pads[0].usUsagePage = 0x01;
                pads[0].usUsage = 0x05; // Gamepad
                pads[0].dwFlags = Native.RIDEV_INPUTSINK;
                pads[0].hwndTarget = Handle;

                pads[1].usUsagePage = 0x01;
                pads[1].usUsage = 0x04; // Joystick
                pads[1].dwFlags = Native.RIDEV_INPUTSINK;
                pads[1].hwndTarget = Handle;

                Native.RegisterRawInputDevices(pads, (uint)pads.Length, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
            }
            catch { }
        }

        private void RegisterPowerNotifications()
        {
            Guid g = Native.GUID_CONSOLE_DISPLAY_STATE;
            _powerNotifyHandle = Native.RegisterPowerSettingNotification(Handle, ref g, Native.DEVICE_NOTIFY_WINDOW_HANDLE);
            if (_powerNotifyHandle == IntPtr.Zero)
            {
                Log("WARN: RegisterPowerSettingNotification failed: " + Marshal.GetLastWin32Error());
            }
        }

        private void RegisterGlobalHotkey()
        {
            _hotkeyRegistered = Native.RegisterHotKey(
                Handle,
                HotkeyIdOffNow,
                Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT,
                Native.VK_PAUSE
            );
            if (!_hotkeyRegistered)
            {
                Log("INFO: Hotkey Ctrl+Alt+Pause unavailable (err " + Marshal.GetLastWin32Error() + ")");
            }
        }

        private void ApplySystemKeepAwake(bool force)
        {
            long now = NowMs();
            if (!force && (now - _lastKeepAwakeRefreshMs) < 30000) return;
            _lastKeepAwakeRefreshMs = now;

            if (_cfg.KeepSystemAwake)
            {
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);
            }
            else
            {
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            }
        }

        private string UpdateInhibitor(bool force)
        {
            long now = NowMs();
            if (!force && (now - _lastInhibitCheckMs) < 3000)
            {
                return _activeInhibitor;
            }
            _lastInhibitCheckMs = now;

            string prev = _activeInhibitor;
            string cur = null;

            if (_cfg.IgnoreKeepAwakeApps)
            {
                cur = WindowWatcher.FindKeepAwakeApp(_cfg.KeepAwakeProcesses);
            }
            if (cur == null && _cfg.IgnoreFullscreen)
            {
                cur = WindowWatcher.FindFullscreenApp();
            }

            _activeInhibitor = cur;
            if (prev != cur)
            {
                Log("Inhibitor changed: " + (prev ?? "none") + " -> " + (cur ?? "none"));
            }
            return _activeInhibitor;
        }

        private void ShowCurtains()
        {
            HideCurtains();
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                BlackoutCurtain c = new BlackoutCurtain(screens[i].Bounds);
                c.Show();
                c.EnsureTopmostNoActivate();
                _curtains.Add(c);
            }
        }

        private void HideCurtains()
        {
            for (int i = 0; i < _curtains.Count; i++)
            {
                try
                {
                    _curtains[i].Hide();
                    _curtains[i].Dispose();
                }
                catch { }
            }
            _curtains.Clear();
        }

        private void ScheduleManualOff()
        {
            long now = NowMs();
            if (_cfg.Paused)
            {
                _cfg.Paused = false;
                _miPause.Checked = false;
                _cfg.Save(_cfgPath);
            }
            _pendingManualOffAtMs = now + 1400;
            _manualGraceUntilMs = now + 2600;
            _consecutiveOffAttempts = 0;
            UpdateTrayVisuals();
        }

        private void TurnOffMonitors(string reason)
        {
            long now = NowMs();
            _lastOffCommandMs = now;
            _awayTurnedOffByUs = true;

            if (_cfg.SafeUsbHubMode)
            {
                _awayUsedSafeMode = true;
                Log("Turning OFF monitors [SafeUsbHub: Blackout + DDC/CI] (" + reason + ")");
                ShowCurtains();
                MonitorController.ApplySafeBlackoutAsync(_cfg.UsbHubMonitorMatch);
            }
            else
            {
                _awayUsedSafeMode = false;
                _consecutiveOffAttempts++;
                IntPtr target = (_consecutiveOffAttempts % 2 == 1) ? Handle : (IntPtr)0xFFFF;
                Log("Turning OFF monitors [FullDPMS] (" + reason + ", target=" + (target == Handle ? "self" : "broadcast") + ")");
                Native.PostMessage(target, Native.WM_SYSCOMMAND, (IntPtr)Native.SC_MONITORPOWER, (IntPtr)2);
            }
            UpdateTrayVisuals();
        }

        private void WakeFromAway(string reason)
        {
            _lastHumanInputMs = NowMs();
            _pendingManualOffAtMs = 0;
            bool wasAway = _awayTurnedOffByUs || _curtains.Count > 0 || _displayState == 0;
            _awayTurnedOffByUs = false;
            _consecutiveOffAttempts = 0;

            HideCurtains();
            if (_awayUsedSafeMode)
            {
                _awayUsedSafeMode = false;
                MonitorController.RestoreSafeBlackoutAsync(_cfg.UsbHubMonitorMatch);
            }
            if (_displayState == 0 || reason == "cli --on-now")
            {
                MonitorController.WakeDpmsFallback();
            }
            if (wasAway)
            {
                Log("Waking monitors (" + reason + ")");
            }
            UpdateTrayVisuals();
        }

        private void OnHumanPhysicalInput()
        {
            long now = NowMs();
            if (now < _manualGraceUntilMs)
            {
                return;
            }
            _lastHumanInputMs = now;
            _pendingManualOffAtMs = 0;
            if (_awayTurnedOffByUs || _curtains.Count > 0)
            {
                WakeFromAway("real physical input");
            }
        }

        private void ProcessRawInput(IntPtr lParam)
        {
            uint headerSize = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTHEADER));
            uint size = 0;
            if (Native.GetRawInputData(lParam, Native.RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0 || size < headerSize)
            {
                return;
            }

            if (size > _rawBufSize)
            {
                if (_rawBuf != IntPtr.Zero) Marshal.FreeHGlobal(_rawBuf);
                _rawBuf = Marshal.AllocHGlobal((int)size);
                _rawBufSize = size;
            }

            if (Native.GetRawInputData(lParam, Native.RID_INPUT, _rawBuf, ref size, headerSize) != size)
            {
                return;
            }

            Native.RAWINPUTHEADER header = (Native.RAWINPUTHEADER)Marshal.PtrToStructure(_rawBuf, typeof(Native.RAWINPUTHEADER));
            if (header.hDevice == IntPtr.Zero)
            {
                return;
            }

            if (header.dwType == Native.RIM_TYPEKEYBOARD)
            {
                OnHumanPhysicalInput();
            }
            else if (header.dwType == Native.RIM_TYPEMOUSE)
            {
                if (size >= headerSize + (uint)Marshal.SizeOf(typeof(Native.RAWMOUSE)))
                {
                    IntPtr mousePtr = new IntPtr(_rawBuf.ToInt64() + headerSize);
                    Native.RAWMOUSE mouse = (Native.RAWMOUSE)Marshal.PtrToStructure(mousePtr, typeof(Native.RAWMOUSE));

                    if (mouse.usButtonFlags != 0 || mouse.usButtonData != 0)
                    {
                        OnHumanPhysicalInput();
                    }
                    else
                    {
                        int dist = Math.Abs(mouse.lLastX) + Math.Abs(mouse.lLastY);
                        if (dist > 0)
                        {
                            long now = NowMs();
                            if ((now - _mouseJitterWindowStartMs) > 1500)
                            {
                                _mouseJitterWindowStartMs = now;
                                _mouseJitterAccum = 0;
                            }
                            _mouseJitterAccum += dist;
                            if (_mouseJitterAccum >= 8)
                            {
                                _mouseJitterAccum = 0;
                                _mouseJitterWindowStartMs = now;
                                OnHumanPhysicalInput();
                            }
                        }
                    }
                }
            }
            else if (header.dwType == Native.RIM_TYPEHID)
            {
                OnHumanPhysicalInput();
            }
        }

        private void ProcessPowerBroadcast(IntPtr wParam, IntPtr lParam)
        {
            if (wParam.ToInt32() != Native.PBT_POWERSETTINGCHANGE || lParam == IntPtr.Zero)
            {
                return;
            }
            try
            {
                Native.POWERBROADCAST_SETTING pbs = (Native.POWERBROADCAST_SETTING)Marshal.PtrToStructure(lParam, typeof(Native.POWERBROADCAST_SETTING));
                if (pbs.PowerSetting == Native.GUID_CONSOLE_DISPLAY_STATE)
                {
                    int prev = _displayState;
                    _displayState = pbs.Data;
                    if (prev != _displayState)
                    {
                        Log("Display state changed: " + prev + " -> " + _displayState);
                        if (_displayState == 0)
                        {
                            _consecutiveOffAttempts = 0;
                        }
                        UpdateTrayVisuals();
                    }
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT)
            {
                ProcessRawInput(m.LParam);
            }
            else if (m.Msg == Native.WM_POWERBROADCAST)
            {
                ProcessPowerBroadcast(m.WParam, m.LParam);
            }
            else if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyIdOffNow)
            {
                ScheduleManualOff();
            }
            base.WndProc(ref m);
        }

        private void OnTick(object sender, EventArgs e)
        {
            long now = NowMs();
            ApplySystemKeepAwake(false);

            if (_pendingManualOffAtMs > 0 && now >= _pendingManualOffAtMs)
            {
                _pendingManualOffAtMs = 0;
                TurnOffMonitors("manual");
                return;
            }

            if (_awayTurnedOffByUs && _awayUsedSafeMode)
            {
                for (int i = 0; i < _curtains.Count; i++)
                {
                    _curtains[i].EnsureTopmostNoActivate();
                }
            }

            if (!_cfg.Paused)
            {
                string inhibitor = !_awayTurnedOffByUs ? UpdateInhibitor(false) : null;
                long idleMs = now - _lastHumanInputMs;
                long timeoutMs = (long)_cfg.TimeoutMinutes * 60L * 1000L;

                if (!_awayTurnedOffByUs && inhibitor != null)
                {
                    // Keep idle timer fresh while user is watching fullscreen video or playing via Elgato Studio
                    _lastHumanInputMs = now;
                }
                else if (!_awayTurnedOffByUs && idleMs >= timeoutMs && _displayState != 0)
                {
                    if ((now - _lastOffCommandMs) >= 10000)
                    {
                        // Re-check immediately before blanking to avoid any race
                        if (UpdateInhibitor(true) == null)
                        {
                            TurnOffMonitors("idle " + (idleMs / 1000) + "s");
                        }
                    }
                }
                else if (_awayTurnedOffByUs && !_awayUsedSafeMode && _cfg.AutoReOffWhenAgentsWake && _displayState != 0 && now >= _manualGraceUntilMs)
                {
                    if ((now - _lastOffCommandMs) >= 10000)
                    {
                        TurnOffMonitors("re-off after non-human wake");
                    }
                }
            }

            UpdateTrayVisuals();
        }

        private void RefreshMenuState()
        {
            UpdateInhibitor(true);
            long idleSec = Math.Max(0, (NowMs() - _lastHumanInputMs) / 1000);
            int totalSec = _cfg.TimeoutMinutes * 60;
            string modeTag = _cfg.SafeUsbHubMode ? "USB-Safe" : "DPMS";
            string stateStr;
            if (_cfg.Paused) stateStr = "ПАУЗА";
            else if (_awayTurnedOffByUs) stateStr = "Экраны погашены";
            else if (_activeInhibitor != null) stateStr = "Не гасит (" + _activeInhibitor + ")";
            else stateStr = "Активен";

            _miStatus.Text = string.Format(
                "{0} ({1}) · бездействие {2} / {3}",
                stateStr,
                modeTag,
                FormatDuration(idleSec),
                FormatDuration(totalSec)
            );

            _miModeSafe.Checked = _cfg.SafeUsbHubMode;
            _miModeDpms.Checked = !_cfg.SafeUsbHubMode;

            for (int i = 0; i < _timeoutItems.Count; i++)
            {
                int mins = (int)_timeoutItems[i].Tag;
                _timeoutItems[i].Checked = (mins == _cfg.TimeoutMinutes);
            }

            _miIgnoreApps.Checked = _cfg.IgnoreKeepAwakeApps;
            _miIgnoreFs.Checked = _cfg.IgnoreFullscreen;
            _miAutoReOff.Checked = _cfg.AutoReOffWhenAgentsWake;
            _miKeepAwake.Checked = _cfg.KeepSystemAwake;
            _miPause.Checked = _cfg.Paused;
            _miAutostart.Checked = File.Exists(GetStartupShortcutPath());
        }

        private void UpdateTrayVisuals()
        {
            if (_tray == null) return;
            if (_cfg.Paused)
            {
                _tray.Icon = _iconPaused;
                SetTrayText("ScreenGuard: ПАУЗА (экраны не гасятся)");
                return;
            }

            if (_pendingManualOffAtMs > 0)
            {
                _tray.Icon = _iconOff;
                SetTrayText("ScreenGuard: гашу экраны...");
                return;
            }

            if (_awayTurnedOffByUs || _displayState == 0)
            {
                _tray.Icon = _iconOff;
                SetTrayText("ScreenGuard: экраны ВЫКЛ (ПК работает)");
                return;
            }

            if (_activeInhibitor != null)
            {
                _tray.Icon = _iconPaused;
                SetTrayText("ScreenGuard: активно " + _activeInhibitor + " (не гашу)");
                return;
            }

            long idleSec = Math.Max(0, (NowMs() - _lastHumanInputMs) / 1000);
            _tray.Icon = _iconActive;
            SetTrayText(string.Format(
                "ScreenGuard: {0} мин | бездействие {1}",
                _cfg.TimeoutMinutes,
                FormatDuration(idleSec)
            ));
        }

        private void SetTrayText(string text)
        {
            if (text.Length >= 64) text = text.Substring(0, 63);
            if (_tray.Text != text) _tray.Text = text;
        }

        private static string FormatDuration(long sec)
        {
            long m = sec / 60;
            long s = sec % 60;
            return string.Format("{0:00}:{1:00}", m, s);
        }

        private static Icon CreateMonitorIcon(Color accent, bool moon)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(24, 28, 36)))
                using (Pen border = new Pen(accent, 2.5f))
                {
                    g.FillRectangle(bg, 3, 4, 26, 18);
                    g.DrawRectangle(border, 3, 4, 26, 18);
                }

                using (SolidBrush stand = new SolidBrush(accent))
                {
                    g.FillRectangle(stand, 13, 23, 6, 3);
                    g.FillRectangle(stand, 9, 26, 14, 2);
                }

                if (moon)
                {
                    using (SolidBrush b = new SolidBrush(accent))
                    using (SolidBrush cut = new SolidBrush(Color.FromArgb(24, 28, 36)))
                    {
                        g.FillEllipse(b, 11, 8, 10, 10);
                        g.FillEllipse(cut, 14, 7, 9, 9);
                    }
                }
                else
                {
                    using (SolidBrush dot = new SolidBrush(accent))
                    {
                        g.FillEllipse(dot, 13, 10, 6, 6);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    Native.DestroyIcon(hIcon);
                }
            }
        }

        private static void SetAutostart(bool enable)
        {
            string lnk = GetStartupShortcutPath();
            try
            {
                if (!enable)
                {
                    if (File.Exists(lnk)) File.Delete(lnk);
                    return;
                }
                string exe = Application.ExecutablePath;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { lnk }
                );
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { exe });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(exe) });
                scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { "ScreenGuard - отключение только экранов при отсутствии пользователя" });
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { }
        }

        private static void Log(string msg)
        {
            try
            {
                string path = Path.Combine(GetAppDir(), "screenguard.log");
                if (File.Exists(path) && new FileInfo(path).Length > 64 * 1024)
                {
                    File.WriteAllText(path, "", Encoding.UTF8);
                }
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, msg, Environment.NewLine);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CleanupResources();
            base.OnFormClosing(e);
        }

        private void CleanupResources()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            SystemEvents.SessionEnding -= OnSessionEnding;
            if (_tickTimer != null) _tickTimer.Stop();
            HideCurtains();
            if (_awayUsedSafeMode)
            {
                MonitorController.RestoreSafeBlackoutSync(_cfg.UsbHubMonitorMatch);
            }
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            if (_hotkeyRegistered && IsHandleCreated)
            {
                Native.UnregisterHotKey(Handle, HotkeyIdOffNow);
                _hotkeyRegistered = false;
            }
            if (_powerNotifyHandle != IntPtr.Zero)
            {
                Native.UnregisterPowerSettingNotification(_powerNotifyHandle);
                _powerNotifyHandle = IntPtr.Zero;
            }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            if (_rawBuf != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_rawBuf);
                _rawBuf = IntPtr.Zero;
            }
            try { if (_offNowEvent != null) _offNowEvent.Set(); } catch { }
            try { if (_onNowEvent != null) _onNowEvent.Set(); } catch { }
            try { if (_restoreBrightEvent != null) _restoreBrightEvent.Set(); } catch { }
        }

        private void ExitApp()
        {
            CleanupResources();
            Close();
            Application.Exit();
        }
    }
}
