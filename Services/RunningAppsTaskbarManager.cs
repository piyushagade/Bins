using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinBins.Interop;
using WinBins.Models;

namespace WinBins.Services
{
    public sealed class RunningWindowEntry
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; }
        public bool IsForeground { get; set; }
        public bool IsMinimized { get; set; }
    }

    public sealed class BinRunningAppSummary
    {
        public BinItem Item { get; set; }
        public List<RunningWindowEntry> Windows { get; set; }
        public bool IsForeground { get; set; }
    }

    public sealed class RunningAppsTaskbarManager : IDisposable
    {
        private sealed class ResolvedTargetExe
        {
            public string SourceKey;
            public string FullExePath;
            public string ExeFileName;
            public string PackagePrefix;
            public string FolderFullPath;
            public bool IsExplorerExe;
        }

        private static readonly HashSet<string> GenericHostExeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bins.exe",
            "cmd.exe",
            "powershell.exe",
            "pwsh.exe",
            "conhost.exe",
            "wt.exe",
            "rundll32.exe",
            "regsvr32.exe",
            "wscript.exe",
            "cscript.exe",
            "mshta.exe",
            "msiexec.exe",
            "javaw.exe",
            "java.exe",
            "python.exe",
            "pythonw.exe",
            "node.exe",
            "applicationframehost.exe",
            "update.exe"
        };

        private static readonly HashSet<string> ExcludedWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "Progman",
            "WorkerW",
            "TaskListThumbnailWnd",
            "XamlExplorerHostIslandWindow",
            "MultitaskingViewFrame",
            "MSTaskSwWClass",
            "Windows.UI.Core.CoreWindow"
        };

        private readonly ConfigService _configService;
        private readonly Dispatcher _dispatcher;
        private readonly uint _currentPid;

        private readonly Dictionary<string, ResolvedTargetExe> _resolvedItemCache =
            new Dictionary<string, ResolvedTargetExe>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<IntPtr> _hiddenHwnds = new HashSet<IntPtr>();
        private readonly Win32Interop.WinEventDelegate _winEventProc;
        private readonly Win32Interop.LowLevelKeyboardProc _keyboardProc;
        private readonly Microsoft.Win32.SessionSwitchEventHandler _sessionSwitchHandler;
        private readonly Microsoft.Win32.PowerModeChangedEventHandler _powerModeChangedHandler;

        private IntPtr _showHook = IntPtr.Zero;
        private IntPtr _foregroundHook = IntPtr.Zero;
        private IntPtr _minimizeEndHook = IntPtr.Zero;
        private IntPtr _switchHook = IntPtr.Zero;
        private IntPtr _keyboardHook = IntPtr.Zero;

        private Win32Interop.ITaskbarList _taskbarList;
        private IntPtr _lastShellTrayHwnd = IntPtr.Zero;

        private DispatcherTimer _debounceTimer;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _switcherEndTimer;
        private bool _switcherRestoreActive;
        private int _switcherLastActivityTick;
        private bool _lWinHeld;
        private bool _rWinHeld;
        private bool _altHeld;
        private IntPtr _lastNotifiedFgHwnd = IntPtr.Zero;
        private string _pendingBinFolderLaunchPath;
        private int _pendingBinFolderLaunchTick;
        private readonly object _explorerFoldersLock = new object();
        private Dictionary<IntPtr, string> _cachedExplorerFolders = new Dictionary<IntPtr, string>();
        private int _lastExplorerFoldersScanTick;
        private volatile bool _explorerFoldersRefreshInFlight;
        private bool _disposed;

        public event Action RunningStateChanged;

        private Dictionary<IntPtr, string> GetCachedExplorerFolderPathsByHwnd(bool forceRefresh = false)
        {
            Dictionary<IntPtr, string> snapshot;
            bool shouldRefresh;
            int now = Environment.TickCount;
            lock (_explorerFoldersLock)
            {
                snapshot = _cachedExplorerFolders;
                shouldRefresh = !_explorerFoldersRefreshInFlight &&
                                (forceRefresh ||
                                 _lastExplorerFoldersScanTick == 0 ||
                                 Math.Abs(now - _lastExplorerFoldersScanTick) >= 1200);
                if (shouldRefresh)
                {
                    _explorerFoldersRefreshInFlight = true;
                }
            }

            if (shouldRefresh && !_disposed)
            {
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        Dictionary<IntPtr, string> fresh = GetOpenExplorerFolderPathsByHwnd();
                        bool changed;
                        lock (_explorerFoldersLock)
                        {
                            changed = !AreExplorerFolderMapsEqual(_cachedExplorerFolders, fresh);
                            _cachedExplorerFolders = fresh;
                            _lastExplorerFoldersScanTick = Environment.TickCount;
                        }

                        if (changed && !_disposed)
                        {
                            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                            {
                                if (!_disposed)
                                    SyncRunningWindows();
                            }));
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        _explorerFoldersRefreshInFlight = false;
                    }
                });
            }

            return snapshot;
        }

        private static bool AreExplorerFolderMapsEqual(Dictionary<IntPtr, string> a, Dictionary<IntPtr, string> b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (a == null || b == null || a.Count != b.Count)
                return false;
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out string val) ||
                    !string.Equals(kv.Value, val, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        public void NotifyFolderLaunchedFromBin(BinGroup bin, BinItem item)
        {
            if (_disposed || bin == null || !bin.HideRunningAppsOnTaskbar || item == null)
                return;

            ResolvedTargetExe resolved = ResolveItemExecutableTarget(item);
            if (resolved == null || string.IsNullOrWhiteSpace(resolved.FolderFullPath))
                return;

            _pendingBinFolderLaunchPath = resolved.FolderFullPath;
            _pendingBinFolderLaunchTick = Environment.TickCount;

            // Follow up shortly after launch so Shell.Application.Windows() LocationURL is confirmed
            // asynchronously without waiting for the 3-second poll timer.
            ScheduleOneShotExplorerRefresh(220);
            ScheduleOneShotExplorerRefresh(520);
        }

        private void ScheduleOneShotExplorerRefresh(int delayMs)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(delayMs)
            };
            timer.Tick += (_, __) =>
            {
                timer.Stop();
                if (!_disposed)
                {
                    GetCachedExplorerFolderPathsByHwnd(forceRefresh: true);
                    SyncRunningWindows();
                }
            };
            timer.Start();
        }

        public RunningAppsTaskbarManager(ConfigService configService, Dispatcher dispatcher)
        {
            _configService = configService ?? throw new ArgumentNullException(nameof(configService));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _currentPid = (uint)Process.GetCurrentProcess().Id;

            _winEventProc = OnWinEvent;
            _keyboardProc = OnLowLevelKeyboard;

            _debounceTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(75)
            };
            _debounceTimer.Tick += (_, __) =>
            {
                _debounceTimer.Stop();
                SyncRunningWindows();
            };

            _switcherEndTimer = new DispatcherTimer(DispatcherPriority.Input, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(95)
            };
            _switcherEndTimer.Tick += OnSwitcherEndTimerTick;

            _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(3000)
            };
            // Periodically re-assert DeleteTab so apps that re-register taskbar buttons (e.g. Edge/Outlook
            // badge/flash updates, wake from sleep, lock/unlock, or display changes) stay tucked inside their Bin.
            _pollTimer.Tick += (_, __) => SyncRunningWindows(forceReassert: true);
            _pollTimer.Start();

            _sessionSwitchHandler = (_, args) =>
            {
                if (!_disposed && args.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => SyncRunningWindows(forceReassert: true)));
                }
            };
            _powerModeChangedHandler = (_, args) =>
            {
                if (!_disposed && args.Mode == Microsoft.Win32.PowerModes.Resume)
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => SyncRunningWindows(forceReassert: true)));
                }
            };
            try { Microsoft.Win32.SystemEvents.SessionSwitch += _sessionSwitchHandler; } catch { }
            try { Microsoft.Win32.SystemEvents.PowerModeChanged += _powerModeChangedHandler; } catch { }

            InstallWinEventHooks();
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => SyncRunningWindows()));
        }

        private void InstallWinEventHooks()
        {
            const uint flags = Win32Interop.WINEVENT_OUTOFCONTEXT | Win32Interop.WINEVENT_SKIPOWNPROCESS;
            try
            {
                _showHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_OBJECT_SHOW,
                    Win32Interop.EVENT_OBJECT_SHOW,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    flags);

                _foregroundHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_SYSTEM_FOREGROUND,
                    Win32Interop.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    flags);

                _minimizeEndHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_SYSTEM_MINIMIZEEND,
                    Win32Interop.EVENT_SYSTEM_MINIMIZEEND,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    flags);

                _switchHook = Win32Interop.SetWinEventHook(
                    Win32Interop.EVENT_SYSTEM_SWITCHSTART,
                    Win32Interop.EVENT_SYSTEM_SWITCHEND,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    flags);
            }
            catch
            {
            }
        }

        private void EnsureKeyboardHookState(bool shouldBeInstalled)
        {
            if (_disposed)
                return;

            if (shouldBeInstalled)
            {
                if (_keyboardHook != IntPtr.Zero)
                    return;

                try
                {
                    IntPtr hMod = IntPtr.Zero;
                    try { hMod = Process.GetCurrentProcess().MainModule?.BaseAddress ?? IntPtr.Zero; } catch { }
                    _keyboardHook = Win32Interop.SetWindowsHookExW(Win32Interop.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
                    if (_keyboardHook == IntPtr.Zero && hMod != IntPtr.Zero)
                    {
                        _keyboardHook = Win32Interop.SetWindowsHookExW(Win32Interop.WH_KEYBOARD_LL, _keyboardProc, IntPtr.Zero, 0);
                    }
                }
                catch
                {
                }
            }
            else if (_keyboardHook != IntPtr.Zero)
            {
                try { Win32Interop.UnhookWindowsHookEx(_keyboardHook); } catch { }
                _keyboardHook = IntPtr.Zero;
                _lWinHeld = false;
                _rWinHeld = false;
                _altHeld = false;
            }
        }

        private static bool IsKeyDown(int vk)
        {
            return (Win32Interop.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private bool IsAltOrWinKeyDown()
        {
            bool altNow = _altHeld && (IsKeyDown(Win32Interop.VK_MENU) || IsKeyDown(Win32Interop.VK_LMENU) || IsKeyDown(Win32Interop.VK_RMENU));
            bool winNow = (_lWinHeld && IsKeyDown(Win32Interop.VK_LWIN)) || (_rWinHeld && IsKeyDown(Win32Interop.VK_RWIN));
            return altNow || winNow;
        }

        private static bool IsTaskSwitcherWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Win32Interop.IsWindow(hwnd) || !Win32Interop.IsWindowVisible(hwnd))
                return false;

            string cls = Win32Interop.GetWindowClassNameSafe(hwnd);
            if (string.IsNullOrEmpty(cls))
                return false;

            if (string.Equals(cls, "MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cls, "MSTaskSwWClass", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Windows 11 XAML Alt+Tab ("Task Switching"), Win+Tab ("Task View"), and Snap Assist use
            // XamlExplorerHostIslandWindow, but Windows 11 ALSO reuses that same class for small
            // non-foreground taskbar hover thumbnails, tooltips, and flyouts. Require foreground +
            // switcher-sized bounds (or explicit switcher title) so hovering taskbar icons never triggers it.
            if (string.Equals(cls, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase))
            {
                if (Win32Interop.GetForegroundWindow() != hwnd)
                    return false;

                string title = Win32Interop.GetWindowTextSafe(hwnd);
                if (string.IsNullOrWhiteSpace(title))
                    return false;

                if (title.IndexOf("Task Switching", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("Task View", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("Snap", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                // Fallback for localized Windows titles: real switchers / Snap Assist cover a large
                // portion of the monitor, whereas taskbar hover previews and flyouts are small.
                if (Win32Interop.GetWindowRect(hwnd, out Win32Interop.RECT wr))
                {
                    int w = wr.Right - wr.Left;
                    int h = wr.Bottom - wr.Top;
                    IntPtr hMon = Win32Interop.MonitorFromWindow(hwnd, Win32Interop.MONITOR_DEFAULTTONEAREST);
                    var mi = new Win32Interop.MONITORINFO { cbSize = Marshal.SizeOf(typeof(Win32Interop.MONITORINFO)) };
                    if (hMon != IntPtr.Zero && Win32Interop.GetMonitorInfoW(hMon, ref mi))
                    {
                        int monW = Math.Max(1, mi.rcMonitor.Right - mi.rcMonitor.Left);
                        int monH = Math.Max(1, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
                        if (w >= monW * 0.35 && h >= monH * 0.25)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private IntPtr OnLowLevelKeyboard(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= Win32Interop.HC_ACTION && !_disposed && lParam != IntPtr.Zero)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    var kbd = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);
                    uint vk = kbd.vkCode;

                    if (msg == Win32Interop.WM_KEYDOWN || msg == Win32Interop.WM_SYSKEYDOWN)
                    {
                        if (vk == Win32Interop.VK_LWIN) _lWinHeld = true;
                        else if (vk == Win32Interop.VK_RWIN) _rWinHeld = true;
                        else if (vk == Win32Interop.VK_MENU || vk == Win32Interop.VK_LMENU || vk == Win32Interop.VK_RMENU) _altHeld = true;

                        if (vk == Win32Interop.VK_TAB && _hiddenHwnds.Count > 0)
                        {
                            // Kernel-stamped LLKHF_ALTDOWN on WM_SYSKEYDOWN is authoritative for real Alt+Tab;
                            // never fall back to GetAsyncKeyState alone, which can carry stale modifier bits on plain Tab.
                            bool ctrlDown = IsKeyDown(0x11 /* VK_CONTROL */);
                            bool isAltTab = msg == Win32Interop.WM_SYSKEYDOWN &&
                                            (kbd.flags & Win32Interop.LLKHF_ALTDOWN) != 0 &&
                                            !ctrlDown;
                            bool isWinTab = !ctrlDown &&
                                            ((_lWinHeld && IsKeyDown(Win32Interop.VK_LWIN)) ||
                                             (_rWinHeld && IsKeyDown(Win32Interop.VK_RWIN)));

                            if (isAltTab || isWinTab)
                            {
                                // Synchronously re-register hidden binned windows before Windows processes Tab
                                // so XAML Alt+Tab / Win+Tab includes all open binned apps in proper MRU order.
                                RestoreHiddenWindowsForSwitcher();
                            }
                        }
                    }
                    else if (msg == Win32Interop.WM_KEYUP || msg == Win32Interop.WM_SYSKEYUP)
                    {
                        if (vk == Win32Interop.VK_LWIN) _lWinHeld = false;
                        else if (vk == Win32Interop.VK_RWIN) _rWinHeld = false;
                        else if (vk == Win32Interop.VK_MENU || vk == Win32Interop.VK_LMENU || vk == Win32Interop.VK_RMENU) _altHeld = false;

                        if (_switcherRestoreActive &&
                            (vk == Win32Interop.VK_MENU ||
                             vk == Win32Interop.VK_LMENU ||
                             vk == Win32Interop.VK_RMENU ||
                             vk == Win32Interop.VK_LWIN ||
                             vk == Win32Interop.VK_RWIN ||
                             vk == Win32Interop.VK_ESCAPE ||
                             vk == Win32Interop.VK_RETURN))
                        {
                            ScheduleSwitcherEndCheck();
                        }
                    }
                }
                catch
                {
                }
            }

            return Win32Interop.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        private void RestoreHiddenWindowsForSwitcher()
        {
            _switcherEndTimer.Stop();
            _switcherLastActivityTick = Environment.TickCount;

            if (_switcherRestoreActive || _hiddenHwnds.Count == 0)
                return;

            if (_taskbarList == null && !EnsureTaskbarListReady(out _))
                return;

            _switcherRestoreActive = true;

            IntPtr fgBefore = Win32Interop.GetForegroundWindow();

            // Walk top-to-bottom Win32 Z-order so we can call AddTab from bottom-to-top (oldest to newest),
            // preserving natural MRU ordering inside Windows 11's XAML Alt+Tab switcher.
            var orderedHidden = new List<IntPtr>(_hiddenHwnds.Count);
            IntPtr cur = Win32Interop.GetTopWindow(IntPtr.Zero);
            int guard = 0;
            while (cur != IntPtr.Zero && guard++ < 16384)
            {
                if (_hiddenHwnds.Contains(cur))
                {
                    orderedHidden.Add(cur);
                    if (orderedHidden.Count == _hiddenHwnds.Count)
                        break;
                }
                cur = Win32Interop.GetWindow(cur, Win32Interop.GW_HWNDNEXT);
            }

            if (orderedHidden.Count < _hiddenHwnds.Count)
            {
                foreach (IntPtr remaining in _hiddenHwnds)
                {
                    if (!orderedHidden.Contains(remaining))
                    {
                        orderedHidden.Add(remaining);
                    }
                }
            }

            for (int i = orderedHidden.Count - 1; i >= 0; i--)
            {
                IntPtr h = orderedHidden[i];
                if (IsTaskbarEligibleAppWindow(h, _currentPid, out _, out _, excludePictureInPicture: true))
                {
                    try { _taskbarList.AddTab(h); } catch { }
                }
            }

            // Re-assert the current foreground window as active tab #0 so the first Alt+Tab press highlights #1.
            if (fgBefore != IntPtr.Zero &&
                Win32Interop.IsWindow(fgBefore) &&
                !IsTaskSwitcherWindow(fgBefore))
            {
                try { _taskbarList.ActivateTab(fgBefore); } catch { }
            }

            // Start end-watcher so even gesture-triggered switchers automatically re-hide when dismissed.
            _switcherEndTimer.Start();
        }

        private void ScheduleSwitcherEndCheck()
        {
            _switcherEndTimer.Stop();
            _switcherEndTimer.Start();
        }

        private void OnSwitcherEndTimerTick(object sender, EventArgs e)
        {
            _switcherEndTimer.Stop();
            if (_disposed || !_switcherRestoreActive)
                return;

            IntPtr fg = Win32Interop.GetForegroundWindow();
            if (IsAltOrWinKeyDown() || IsTaskSwitcherWindow(fg))
            {
                _switcherEndTimer.Start();
                return;
            }

            _switcherRestoreActive = false;
            SyncRunningWindows(forceReassert: true);
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed || hwnd == IntPtr.Zero)
                return;

            if (eventType == Win32Interop.EVENT_SYSTEM_SWITCHSTART)
            {
                if (_hiddenHwnds.Count > 0)
                {
                    RestoreHiddenWindowsForSwitcher();
                }
                return;
            }

            if (eventType == Win32Interop.EVENT_SYSTEM_SWITCHEND)
            {
                if (_switcherRestoreActive)
                {
                    ScheduleSwitcherEndCheck();
                }
                return;
            }

            if (eventType == Win32Interop.EVENT_OBJECT_SHOW && idObject != Win32Interop.OBJID_WINDOW)
                return;

            if (eventType == Win32Interop.EVENT_SYSTEM_FOREGROUND)
            {
                if (_hiddenHwnds.Count > 0 && IsTaskSwitcherWindow(hwnd))
                {
                    RestoreHiddenWindowsForSwitcher();
                    return;
                }

                if (_switcherRestoreActive)
                {
                    ScheduleSwitcherEndCheck();
                    return;
                }
            }

            if (eventType == Win32Interop.EVENT_SYSTEM_FOREGROUND || eventType == Win32Interop.EVENT_OBJECT_SHOW)
            {
                // Zero-delay pre-hide when a folder was just launched from a Bin:
                // Explorer creates & shows CabinetWClass before Shell.Application populates LocationURL.
                if (!string.IsNullOrEmpty(_pendingBinFolderLaunchPath) &&
                    Math.Abs(Environment.TickCount - _pendingBinFolderLaunchTick) < 2500 &&
                    !_hiddenHwnds.Contains(hwnd))
                {
                    string cls = Win32Interop.GetWindowClassNameSafe(hwnd);
                    if (string.Equals(cls, "CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
                        (_taskbarList != null || EnsureTaskbarListReady(out _)))
                    {
                        try
                        {
                            if (_taskbarList.DeleteTab(hwnd) == 0)
                            {
                                _hiddenHwnds.Add(hwnd);
                                RunningStateChanged?.Invoke();
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }

            if (!_debounceTimer.IsEnabled)
            {
                _debounceTimer.Start();
            }
        }

        public void SyncRunningWindows(bool forceReassert = false)
        {
            if (_disposed)
                return;

            try
            {
                var activeBins = new List<BinGroup>();
                var allBins = _configService.Current?.Bins;
                if (allBins != null)
                {
                    foreach (BinGroup bin in allBins)
                    {
                        if (bin == null || !bin.HideRunningAppsOnTaskbar)
                            continue;

                        bool onTaskbar = bin.IsEnabledOnTaskbar || ShortcutService.IsBinPinnedOnTaskbar(bin);
                        if (onTaskbar && bin.Items != null && bin.Items.Count > 0)
                        {
                            activeBins.Add(bin);
                        }
                    }
                }

                var targetFullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var targetFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var targetPackagePrefixes = new List<string>();
                var targetFolderPaths = new List<string>();
                bool hideExplorerWindows = false;

                foreach (BinGroup bin in activeBins)
                {
                    foreach (BinItem item in bin.Items)
                    {
                        ResolvedTargetExe resolved = ResolveItemExecutableTarget(item);
                        if (resolved == null)
                            continue;

                        if (resolved.IsExplorerExe)
                        {
                            hideExplorerWindows = true;
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(resolved.FolderFullPath))
                        {
                            if (!targetFolderPaths.Contains(resolved.FolderFullPath, StringComparer.OrdinalIgnoreCase))
                            {
                                targetFolderPaths.Add(resolved.FolderFullPath);
                            }
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(resolved.FullExePath))
                        {
                            targetFullPaths.Add(resolved.FullExePath);
                        }
                        if (!string.IsNullOrWhiteSpace(resolved.ExeFileName) &&
                            !GenericHostExeNames.Contains(resolved.ExeFileName))
                        {
                            targetFileNames.Add(resolved.ExeFileName);
                        }
                        if (!string.IsNullOrWhiteSpace(resolved.PackagePrefix) &&
                            !targetPackagePrefixes.Contains(resolved.PackagePrefix, StringComparer.OrdinalIgnoreCase))
                        {
                            targetPackagePrefixes.Add(resolved.PackagePrefix);
                        }
                    }
                }

                bool hasAnyActiveTargets =
                    targetFullPaths.Count > 0 ||
                    targetFileNames.Count > 0 ||
                    targetPackagePrefixes.Count > 0 ||
                    targetFolderPaths.Count > 0 ||
                    hideExplorerWindows;
                EnsureKeyboardHookState(hasAnyActiveTargets);

                IntPtr currentFg = Win32Interop.GetForegroundWindow();
                bool fgChanged = currentFg != _lastNotifiedFgHwnd;

                if (!hasAnyActiveTargets && _hiddenHwnds.Count == 0)
                {
                    if (fgChanged || forceReassert)
                    {
                        _lastNotifiedFgHwnd = currentFg;
                        RunningStateChanged?.Invoke();
                    }
                    return;
                }

                // While Alt+Tab / Win+Tab / Snap Assist is active, keep binned windows visible in the switcher.
                if (_switcherRestoreActive)
                {
                    if (!hasAnyActiveTargets)
                    {
                        _switcherRestoreActive = false;
                        _switcherEndTimer.Stop();
                    }
                    else if (IsAltOrWinKeyDown() ||
                             IsTaskSwitcherWindow(currentFg) ||
                             Math.Abs(Environment.TickCount - _switcherLastActivityTick) < 260)
                    {
                        return;
                    }
                    else
                    {
                        _switcherRestoreActive = false;
                        forceReassert = true;
                    }
                }

                if (!EnsureTaskbarListReady(out bool explorerRestarted))
                    return;

                bool hiddenSetChanged = false;
                if (explorerRestarted)
                {
                    if (_hiddenHwnds.Count > 0)
                        hiddenSetChanged = true;
                    _hiddenHwnds.Clear();
                }

                var pidExeCache = new Dictionary<uint, string>();
                Dictionary<IntPtr, string> explorerFoldersCache = null;
                Func<Dictionary<IntPtr, string>> getExplorerFolders = () =>
                    explorerFoldersCache ?? (explorerFoldersCache = GetCachedExplorerFolderPathsByHwnd());

                // 1. Prune closed/hidden windows and restore any previously hidden windows that are no longer targeted
                if (_hiddenHwnds.Count > 0)
                {
                    var snapshot = _hiddenHwnds.ToList();
                    foreach (IntPtr hwnd in snapshot)
                    {
                        if (!Win32Interop.IsWindow(hwnd) || !Win32Interop.IsWindowVisible(hwnd))
                        {
                            _hiddenHwnds.Remove(hwnd);
                            hiddenSetChanged = true;
                            continue;
                        }

                        bool isStillEligible = IsTaskbarEligibleAppWindow(hwnd, _currentPid, out uint pid, out string className);
                        bool stillTargeted = false;
                        if (isStillEligible &&
                            hasAnyActiveTargets &&
                            TryGetWindowProcessExe(hwnd, pid, pidExeCache, out string exePath))
                        {
                            stillTargeted = DoesProcessMatchTargets(
                                exePath,
                                className,
                                targetFullPaths,
                                targetFileNames,
                                targetPackagePrefixes,
                                hideExplorerWindows,
                                hwnd,
                                targetFolderPaths,
                                getExplorerFolders);
                        }

                        if (!stillTargeted)
                        {
                            // Never call AddTab on a closing, untitled, cloaked, or otherwise non-taskbar-eligible window
                            // (doing so can leave a blank ghost thumbnail under File Explorer or other apps).
                            if (isStillEligible)
                            {
                                try { _taskbarList.AddTab(hwnd); } catch { }
                            }
                            _hiddenHwnds.Remove(hwnd);
                            hiddenSetChanged = true;
                        }
                    }
                }

                if (!hasAnyActiveTargets)
                {
                    if (fgChanged || hiddenSetChanged || forceReassert)
                    {
                        _lastNotifiedFgHwnd = currentFg;
                        RunningStateChanged?.Invoke();
                    }
                    return;
                }

                // 2. Discover running top-level windows matching active Bins and hide standalone taskbar buttons
                Win32Interop.EnumWindows((hwnd, lParam) =>
                {
                    if (!IsTaskbarEligibleAppWindow(hwnd, _currentPid, out uint pid, out string className))
                        return true;

                    if (!TryGetWindowProcessExe(hwnd, pid, pidExeCache, out string exePath))
                        return true;

                    if (DoesProcessMatchTargets(
                        exePath,
                        className,
                        targetFullPaths,
                        targetFileNames,
                        targetPackagePrefixes,
                        hideExplorerWindows,
                        hwnd,
                        targetFolderPaths,
                        getExplorerFolders))
                    {
                        if (forceReassert || !_hiddenHwnds.Contains(hwnd))
                        {
                            try
                            {
                                if (_taskbarList.DeleteTab(hwnd) == 0)
                                {
                                    if (_hiddenHwnds.Add(hwnd))
                                        hiddenSetChanged = true;
                                }
                            }
                            catch
                            {
                            }
                        }
                    }

                    return true;
                }, IntPtr.Zero);

                if (fgChanged || hiddenSetChanged)
                {
                    _lastNotifiedFgHwnd = currentFg;
                    RunningStateChanged?.Invoke();
                }
            }
            catch
            {
            }
        }

        private static readonly System.Text.RegularExpressions.Regex LeadingParenBadgeRegex =
            new System.Text.RegularExpressions.Regex(@"^\s*[\(\[](\d{1,3})\+?[\)\]]\s+", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex TrailingParenBadgeRegex =
            new System.Text.RegularExpressions.Regex(@"\s+[\(\[](\d{1,3})\+?[\)\]]\s*$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Parses unread/notification counts commonly embedded in app window titles (e.g., "(3) Slack", "[12] Outlook", "Discord (5)").
        /// </summary>
        public static int ExtractUnreadCountFromTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return 0;

            var m = LeadingParenBadgeRegex.Match(title);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int n1) && n1 > 0)
                return n1;

            m = TrailingParenBadgeRegex.Match(title);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int n2) && n2 > 0)
                return n2;

            return 0;
        }

        public static int GetUnreadCountForWindows(IEnumerable<RunningWindowEntry> windows)
        {
            if (windows == null)
                return 0;

            int total = 0;
            foreach (RunningWindowEntry win in windows)
            {
                if (win != null && !string.IsNullOrWhiteSpace(win.Title))
                {
                    total += ExtractUnreadCountFromTitle(win.Title);
                }
            }
            return total;
        }

        /// <summary>
        /// Single-pass lookup returning all currently running items and their open windows for a BinGroup.
        /// </summary>
        public List<BinRunningAppSummary> GetRunningAppsForBin(BinGroup bin)
        {
            var summaries = new List<BinRunningAppSummary>();
            if (_disposed || bin?.Items == null || bin.Items.Count == 0)
                return summaries;

            var itemCandidates = new List<Tuple<BinItem, HashSet<string>, HashSet<string>, List<string>, List<string>, bool, List<RunningWindowEntry>>>();
            foreach (BinItem item in bin.Items)
            {
                if (item == null)
                    continue;

                ResolvedTargetExe resolved = ResolveItemExecutableTarget(item);
                if (resolved == null)
                    continue;

                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var pkgPrefixes = new List<string>();
                var folderPaths = new List<string>();

                if (!resolved.IsExplorerExe)
                {
                    if (!string.IsNullOrWhiteSpace(resolved.FolderFullPath))
                        folderPaths.Add(resolved.FolderFullPath);
                    if (!string.IsNullOrWhiteSpace(resolved.FullExePath))
                        paths.Add(resolved.FullExePath);
                    if (!string.IsNullOrWhiteSpace(resolved.ExeFileName) && !GenericHostExeNames.Contains(resolved.ExeFileName))
                        names.Add(resolved.ExeFileName);
                    if (!string.IsNullOrWhiteSpace(resolved.PackagePrefix))
                        pkgPrefixes.Add(resolved.PackagePrefix);
                }

                if (!resolved.IsExplorerExe && paths.Count == 0 && names.Count == 0 && pkgPrefixes.Count == 0 && folderPaths.Count == 0)
                    continue;

                itemCandidates.Add(Tuple.Create(item, paths, names, pkgPrefixes, folderPaths, resolved.IsExplorerExe, new List<RunningWindowEntry>()));
            }

            if (itemCandidates.Count == 0)
                return summaries;

            IntPtr fgHwnd = Win32Interop.GetForegroundWindow();
            var pidExeCache = new Dictionary<uint, string>();
            Dictionary<IntPtr, string> explorerFoldersCache = null;
            Func<Dictionary<IntPtr, string>> getExplorerFolders = () =>
                explorerFoldersCache ?? (explorerFoldersCache = GetCachedExplorerFolderPathsByHwnd());

            try
            {
                Win32Interop.EnumWindows((hwnd, lParam) =>
                {
                    if (!IsTaskbarEligibleAppWindow(hwnd, _currentPid, out uint pid, out string className, excludePictureInPicture: true))
                        return true;

                    if (!TryGetWindowProcessExe(hwnd, pid, pidExeCache, out string exePath))
                        return true;

                    string title = null;
                    bool isMin = false;
                    bool computedMeta = false;

                    for (int i = 0; i < itemCandidates.Count; i++)
                    {
                        var c = itemCandidates[i];
                        if (DoesProcessMatchTargets(exePath, className, c.Item2, c.Item3, c.Item4, c.Item6, hwnd, c.Item5, getExplorerFolders))
                        {
                            if (!computedMeta)
                            {
                                title = Win32Interop.GetWindowTextSafe(hwnd);
                                isMin = Win32Interop.IsIconic(hwnd);
                                computedMeta = true;
                            }

                            c.Item7.Add(new RunningWindowEntry
                            {
                                Hwnd = hwnd,
                                Title = string.IsNullOrWhiteSpace(title) ? c.Item1.Name : title,
                                IsForeground = hwnd == fgHwnd,
                                IsMinimized = isMin
                            });
                        }
                    }

                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            foreach (var c in itemCandidates)
            {
                if (c.Item7.Count > 0)
                {
                    summaries.Add(new BinRunningAppSummary
                    {
                        Item = c.Item1,
                        Windows = c.Item7,
                        IsForeground = c.Item7.Any(w => w.IsForeground && !w.IsMinimized)
                    });
                }
            }

            return summaries;
        }

        /// <summary>
        /// Single-pass EnumWindows lookup returning open apps grouped by BinId for all provided Bins at once.
        /// </summary>
        private sealed class BatchBinItemCandidate
        {
            public string BinId;
            public BinItem Item;
            public HashSet<string> Paths;
            public HashSet<string> Names;
            public List<string> PkgPrefixes;
            public List<string> FolderPaths;
            public bool IsExplorerExe;
            public List<RunningWindowEntry> Windows;
        }

        public Dictionary<string, List<BinRunningAppSummary>> GetRunningAppsForBins(IList<BinGroup> bins)
        {
            var result = new Dictionary<string, List<BinRunningAppSummary>>(StringComparer.OrdinalIgnoreCase);
            if (_disposed || bins == null || bins.Count == 0)
                return result;

            var candidates = new List<BatchBinItemCandidate>();

            for (int b = 0; b < bins.Count; b++)
            {
                BinGroup bin = bins[b];
                if (bin == null || string.IsNullOrWhiteSpace(bin.Id) || bin.Items == null || bin.Items.Count == 0)
                    continue;

                for (int i = 0; i < bin.Items.Count; i++)
                {
                    BinItem item = bin.Items[i];
                    if (item == null)
                        continue;

                    ResolvedTargetExe resolved = ResolveItemExecutableTarget(item);
                    if (resolved == null)
                        continue;

                    var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var pkgPrefixes = new List<string>();
                    var folderPaths = new List<string>();

                    if (!resolved.IsExplorerExe)
                    {
                        if (!string.IsNullOrWhiteSpace(resolved.FolderFullPath))
                            folderPaths.Add(resolved.FolderFullPath);
                        if (!string.IsNullOrWhiteSpace(resolved.FullExePath))
                            paths.Add(resolved.FullExePath);
                        if (!string.IsNullOrWhiteSpace(resolved.ExeFileName) && !GenericHostExeNames.Contains(resolved.ExeFileName))
                            names.Add(resolved.ExeFileName);
                        if (!string.IsNullOrWhiteSpace(resolved.PackagePrefix))
                            pkgPrefixes.Add(resolved.PackagePrefix);
                    }

                    if (!resolved.IsExplorerExe && paths.Count == 0 && names.Count == 0 && pkgPrefixes.Count == 0 && folderPaths.Count == 0)
                        continue;

                    candidates.Add(new BatchBinItemCandidate
                    {
                        BinId = bin.Id,
                        Item = item,
                        Paths = paths,
                        Names = names,
                        PkgPrefixes = pkgPrefixes,
                        FolderPaths = folderPaths,
                        IsExplorerExe = resolved.IsExplorerExe,
                        Windows = new List<RunningWindowEntry>()
                    });
                }
            }

            if (candidates.Count == 0)
                return result;

            IntPtr fgHwnd = Win32Interop.GetForegroundWindow();
            var pidExeCache = new Dictionary<uint, string>();
            Dictionary<IntPtr, string> explorerFoldersCache = null;
            Func<Dictionary<IntPtr, string>> getExplorerFolders = () =>
                explorerFoldersCache ?? (explorerFoldersCache = GetCachedExplorerFolderPathsByHwnd());

            try
            {
                Win32Interop.EnumWindows((hwnd, lParam) =>
                {
                    if (!IsTaskbarEligibleAppWindow(hwnd, _currentPid, out uint pid, out string className, excludePictureInPicture: true))
                        return true;

                    if (!TryGetWindowProcessExe(hwnd, pid, pidExeCache, out string exePath))
                        return true;

                    string title = null;
                    bool isMin = false;
                    bool computedMeta = false;

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        var c = candidates[i];
                        if (DoesProcessMatchTargets(exePath, className, c.Paths, c.Names, c.PkgPrefixes, c.IsExplorerExe, hwnd, c.FolderPaths, getExplorerFolders))
                        {
                            if (!computedMeta)
                            {
                                title = Win32Interop.GetWindowTextSafe(hwnd);
                                isMin = Win32Interop.IsIconic(hwnd);
                                computedMeta = true;
                            }

                            c.Windows.Add(new RunningWindowEntry
                            {
                                Hwnd = hwnd,
                                Title = string.IsNullOrWhiteSpace(title) ? c.Item.Name : title,
                                IsForeground = hwnd == fgHwnd,
                                IsMinimized = isMin
                            });
                        }
                    }

                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.Windows.Count > 0)
                {
                    if (!result.TryGetValue(c.BinId, out List<BinRunningAppSummary> list))
                    {
                        list = new List<BinRunningAppSummary>();
                        result[c.BinId] = list;
                    }

                    list.Add(new BinRunningAppSummary
                    {
                        Item = c.Item,
                        Windows = c.Windows,
                        IsForeground = c.Windows.Any(w => w.IsForeground && !w.IsMinimized)
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// Returns all open, taskbar-eligible windows belonging to the given BinItem's executable or folder.
        /// Works whether HideRunningAppsOnTaskbar is enabled or disabled.
        /// </summary>
        public List<RunningWindowEntry> GetRunningWindowsForItem(BinItem item)
        {
            var results = new List<RunningWindowEntry>();
            if (_disposed || item == null)
                return results;

            ResolvedTargetExe resolved = ResolveItemExecutableTarget(item);
            if (resolved == null)
                return results;

            var singlePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var singleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var singlePackages = new List<string>();
            var singleFolders = new List<string>();
            if (!resolved.IsExplorerExe)
            {
                if (!string.IsNullOrWhiteSpace(resolved.FolderFullPath))
                    singleFolders.Add(resolved.FolderFullPath);
                if (!string.IsNullOrWhiteSpace(resolved.FullExePath))
                    singlePaths.Add(resolved.FullExePath);
                if (!string.IsNullOrWhiteSpace(resolved.ExeFileName) && !GenericHostExeNames.Contains(resolved.ExeFileName))
                    singleNames.Add(resolved.ExeFileName);
                if (!string.IsNullOrWhiteSpace(resolved.PackagePrefix))
                    singlePackages.Add(resolved.PackagePrefix);
            }

            if (!resolved.IsExplorerExe && singlePaths.Count == 0 && singleNames.Count == 0 && singlePackages.Count == 0 && singleFolders.Count == 0)
                return results;

            IntPtr fgHwnd = Win32Interop.GetForegroundWindow();
            var pidExeCache = new Dictionary<uint, string>();
            Dictionary<IntPtr, string> explorerFoldersCache = null;
            Func<Dictionary<IntPtr, string>> getExplorerFolders = () =>
                explorerFoldersCache ?? (explorerFoldersCache = GetCachedExplorerFolderPathsByHwnd());

            try
            {
                Win32Interop.EnumWindows((hwnd, lParam) =>
                {
                    if (!IsTaskbarEligibleAppWindow(hwnd, _currentPid, out uint pid, out string className, excludePictureInPicture: true))
                        return true;

                    if (!TryGetWindowProcessExe(hwnd, pid, pidExeCache, out string exePath))
                        return true;

                    if (DoesProcessMatchTargets(exePath, className, singlePaths, singleNames, singlePackages, resolved.IsExplorerExe, hwnd, singleFolders, getExplorerFolders))
                    {
                        string title = Win32Interop.GetWindowTextSafe(hwnd);
                        results.Add(new RunningWindowEntry
                        {
                            Hwnd = hwnd,
                            Title = string.IsNullOrWhiteSpace(title) ? item.Name : title,
                            IsForeground = hwnd == fgHwnd,
                            IsMinimized = Win32Interop.IsIconic(hwnd)
                        });
                    }

                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            return results;
        }

        private ResolvedTargetExe ResolveItemExecutableTarget(BinItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.TargetPath))
                return null;

            if (item.Kind == BinItemKind.WebUrl || BinItem.IsWebUrl(item.TargetPath))
            {
                return null;
            }

            string rawPath = item.TargetPath.Trim();
            string cacheKey = $"{item.Kind}|{rawPath}";
            if (_resolvedItemCache.TryGetValue(cacheKey, out ResolvedTargetExe cached))
            {
                return cached;
            }

            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim('"'));

            // Handle folder items so open File Explorer windows browsing that folder (or a subfolder) group inside the Bin
            if (item.Kind == BinItemKind.Folder || Directory.Exists(expanded))
            {
                string normFolder = NormalizeFolderPath(expanded);
                if (!string.IsNullOrWhiteSpace(normFolder))
                {
                    var folderResult = new ResolvedTargetExe
                    {
                        SourceKey = cacheKey,
                        FolderFullPath = normFolder,
                        IsExplorerExe = false
                    };
                    _resolvedItemCache[cacheKey] = folderResult;
                    return folderResult;
                }
            }

            // Handle packaged Store / MSIX / UWP apps: shell:AppsFolder\<PackageFamilyName>!<AppId>
            if (expanded.StartsWith(BinItem.ShellAppsPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string aumid = expanded.Substring(BinItem.ShellAppsPrefix.Length).Trim();
                int bang = aumid.IndexOf('!');
                string family = bang > 0 ? aumid.Substring(0, bang) : aumid;
                int lastUnderscore = family.LastIndexOf('_');
                string pkgPrefix = lastUnderscore > 2 ? family.Substring(0, lastUnderscore + 1) : null;
                if (!string.IsNullOrWhiteSpace(pkgPrefix))
                {
                    var pkgResult = new ResolvedTargetExe
                    {
                        SourceKey = cacheKey,
                        PackagePrefix = pkgPrefix,
                        IsExplorerExe = false
                    };
                    _resolvedItemCache[cacheKey] = pkgResult;
                    return pkgResult;
                }
            }

            string ext = Path.GetExtension(expanded)?.ToLowerInvariant() ?? string.Empty;

            ResolvedTargetExe result = null;

            if (ext == ".exe")
            {
                string exeName = Path.GetFileName(expanded);
                if (string.Equals(exeName, "wt.exe", StringComparison.OrdinalIgnoreCase))
                {
                    result = new ResolvedTargetExe
                    {
                        SourceKey = cacheKey,
                        FullExePath = SafeNormalizeFullPath(expanded),
                        ExeFileName = "WindowsTerminal.exe",
                        PackagePrefix = "Microsoft.WindowsTerminal_",
                        IsExplorerExe = false
                    };
                }
                else if (!string.IsNullOrWhiteSpace(exeName) &&
                         !string.Equals(exeName, "Bins.exe", StringComparison.OrdinalIgnoreCase))
                {
                    result = new ResolvedTargetExe
                    {
                        SourceKey = cacheKey,
                        FullExePath = SafeNormalizeFullPath(expanded),
                        ExeFileName = exeName,
                        IsExplorerExe = string.Equals(exeName, "explorer.exe", StringComparison.OrdinalIgnoreCase)
                    };
                }
            }
            else if (ext == ".lnk" && ShortcutService.TryResolveShortcutTarget(expanded, out string lnkTarget, out string lnkArgs))
            {
                if (Directory.Exists(lnkTarget))
                {
                    string normFolder = NormalizeFolderPath(lnkTarget);
                    if (!string.IsNullOrWhiteSpace(normFolder))
                    {
                        result = new ResolvedTargetExe
                        {
                            SourceKey = cacheKey,
                            FolderFullPath = normFolder,
                            IsExplorerExe = false
                        };
                    }
                }
                else
                {
                    string targetExt = Path.GetExtension(lnkTarget)?.ToLowerInvariant() ?? string.Empty;
                    if (targetExt == ".exe")
                    {
                        string exeName = Path.GetFileName(lnkTarget);

                        // Handle Squirrel Update.exe --processStart <AppName.exe> shortcuts (Discord, Slack, etc.)
                        if (string.Equals(exeName, "Update.exe", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrWhiteSpace(lnkArgs) &&
                            TryExtractProcessStartExeName(lnkArgs, out string squirrelExe))
                        {
                            result = new ResolvedTargetExe
                            {
                                SourceKey = cacheKey,
                                FullExePath = null,
                                ExeFileName = squirrelExe,
                                IsExplorerExe = false
                            };
                        }
                        else if (!string.IsNullOrWhiteSpace(exeName) &&
                                 !string.Equals(exeName, "Bins.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            result = new ResolvedTargetExe
                            {
                                SourceKey = cacheKey,
                                FullExePath = SafeNormalizeFullPath(lnkTarget),
                                ExeFileName = exeName,
                                IsExplorerExe = string.Equals(exeName, "explorer.exe", StringComparison.OrdinalIgnoreCase)
                            };
                        }
                    }
                }
            }

            _resolvedItemCache[cacheKey] = result;
            return result;
        }

        private static bool TryExtractProcessStartExeName(string args, out string exeName)
        {
            exeName = null;
            int idx = args.IndexOf("--processStart", StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return false;

            string rest = args.Substring(idx + "--processStart".Length).TrimStart();
            if (rest.StartsWith("--process-start-args", StringComparison.OrdinalIgnoreCase) || rest.Length == 0)
                return false;

            string token;
            if (rest[0] == '"')
            {
                int endQuote = rest.IndexOf('"', 1);
                token = endQuote > 1 ? rest.Substring(1, endQuote - 1) : rest.Trim('"');
            }
            else
            {
                int space = rest.IndexOf(' ');
                token = space > 0 ? rest.Substring(0, space) : rest;
            }

            token = Path.GetFileName(token.Trim());
            if (!string.IsNullOrWhiteSpace(token) && token.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                exeName = token;
                return true;
            }

            return false;
        }

        private static string SafeNormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return path;
            }
        }

        private static bool TryGetWindowProcessExe(IntPtr hwnd, uint pid, Dictionary<uint, string> cache, out string exePath)
        {
            if (!TryGetCachedProcessExe(pid, cache, out exePath))
                return false;

            // Unwrap UWP ApplicationFrameHost.exe windows to their hosted CoreWindow's real app PID
            if (string.Equals(Path.GetFileName(exePath), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr coreChild = Win32Interop.FindWindowExW(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (coreChild != IntPtr.Zero)
                {
                    Win32Interop.GetWindowThreadProcessId(coreChild, out uint uwpPid);
                    if (uwpPid != 0 && uwpPid != pid && TryGetCachedProcessExe(uwpPid, cache, out string uwpExe))
                    {
                        exePath = uwpExe;
                    }
                }
            }

            return !string.IsNullOrWhiteSpace(exePath);
        }

        private static bool TryGetCachedProcessExe(uint pid, Dictionary<uint, string> cache, out string exePath)
        {
            if (cache.TryGetValue(pid, out exePath))
            {
                return !string.IsNullOrWhiteSpace(exePath);
            }

            Win32Interop.TryGetProcessExecutablePath(pid, out exePath);
            cache[pid] = exePath;
            return !string.IsNullOrWhiteSpace(exePath);
        }

        private static bool DoesProcessMatchTargets(
            string processExePath,
            string windowClassName,
            HashSet<string> targetFullPaths,
            HashSet<string> targetFileNames,
            List<string> targetPackagePrefixes,
            bool matchExplorerCabinet,
            IntPtr hwnd = default,
            List<string> targetFolderPaths = null,
            Func<Dictionary<IntPtr, string>> getExplorerFolders = null)
        {
            if (string.IsNullOrWhiteSpace(processExePath))
                return false;

            string procFileName = Path.GetFileName(processExePath);
            if (string.IsNullOrWhiteSpace(procFileName))
                return false;

            if (string.Equals(procFileName, "explorer.exe", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(windowClassName, "CabinetWClass", StringComparison.OrdinalIgnoreCase))
                    return false;

                if (matchExplorerCabinet)
                    return true;

                if (hwnd != IntPtr.Zero && targetFolderPaths != null && targetFolderPaths.Count > 0 && getExplorerFolders != null)
                {
                    Dictionary<IntPtr, string> explorerFolders = getExplorerFolders();
                    if (explorerFolders != null && explorerFolders.TryGetValue(hwnd, out string openFolder))
                    {
                        return DoesExplorerFolderMatchTargets(openFolder, targetFolderPaths);
                    }

                    // Explorer hasn't finished registering LocationURL in Shell.Application yet;
                    // match by window title leaf name during startup so the taskbar icon never flickers.
                    string title = Win32Interop.GetWindowTextSafe(hwnd);
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        for (int i = 0; i < targetFolderPaths.Count; i++)
                        {
                            string leaf = Path.GetFileName(targetFolderPaths[i].TrimEnd('\\'));
                            if (!string.IsNullOrWhiteSpace(leaf) &&
                                title.StartsWith(leaf, StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                }

                return false;
            }

            if (targetFullPaths != null && targetFullPaths.Contains(processExePath))
                return true;

            if (targetFileNames != null && targetFileNames.Contains(procFileName))
                return true;

            if (targetPackagePrefixes != null && targetPackagePrefixes.Count > 0 &&
                processExePath.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                for (int i = 0; i < targetPackagePrefixes.Count; i++)
                {
                    if (processExePath.IndexOf(@"\" + targetPackagePrefixes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }

            return false;
        }

        private static string NormalizeFolderPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                string full = Path.GetFullPath(path.Trim().Trim('"'));
                // Preserve drive root "C:\" but trim trailing slashes on subfolders
                if (full.Length > 3)
                    full = full.TrimEnd('\\', '/');
                return full;
            }
            catch
            {
                return null;
            }
        }

        private static bool DoesExplorerFolderMatchTargets(string openFolderPath, List<string> targetFolderPaths)
        {
            if (string.IsNullOrWhiteSpace(openFolderPath) || targetFolderPaths == null || targetFolderPaths.Count == 0)
                return false;

            for (int i = 0; i < targetFolderPaths.Count; i++)
            {
                string target = targetFolderPaths[i];
                if (string.IsNullOrWhiteSpace(target))
                    continue;

                if (string.Equals(openFolderPath, target, StringComparison.OrdinalIgnoreCase))
                    return true;

                string prefix = target.EndsWith("\\", StringComparison.Ordinal) ? target : target + "\\";
                if (openFolderPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Queries Windows Explorer via Shell.Application COM for open CabinetWClass window HWNDs
        /// and their active folder path (resolving Windows 11 tabbed Explorer windows via active tab title).
        /// </summary>
        private static Dictionary<IntPtr, string> GetOpenExplorerFolderPathsByHwnd()
        {
            var result = new Dictionary<IntPtr, string>();
            object shellApp = null;
            object windows = null;

            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null)
                    return result;

                shellApp = Activator.CreateInstance(shellType);
                if (shellApp == null)
                    return result;

                windows = shellType.InvokeMember("Windows", System.Reflection.BindingFlags.InvokeMethod, null, shellApp, null);
                if (windows == null)
                    return result;

                var tabsByHwnd = new Dictionary<IntPtr, List<string>>();
                var enumerable = windows as System.Collections.IEnumerable;
                if (enumerable != null)
                {
                    foreach (object win in enumerable)
                    {
                        if (win == null)
                            continue;

                        try
                        {
                            object hwndObj = win.GetType().InvokeMember("HWND", System.Reflection.BindingFlags.GetProperty, null, win, null);
                            if (hwndObj == null)
                                continue;

                            long rawHwnd = Convert.ToInt64(hwndObj);
                            if (rawHwnd == 0)
                                continue;

                            IntPtr hwnd = new IntPtr(rawHwnd);
                            string url = win.GetType().InvokeMember("LocationURL", System.Reflection.BindingFlags.GetProperty, null, win, null) as string;
                            if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && uri.IsFile)
                            {
                                string localPath = NormalizeFolderPath(uri.LocalPath);
                                if (!string.IsNullOrWhiteSpace(localPath))
                                {
                                    if (!tabsByHwnd.TryGetValue(hwnd, out List<string> list))
                                    {
                                        list = new List<string>(2);
                                        tabsByHwnd[hwnd] = list;
                                    }
                                    list.Add(localPath);
                                }
                            }
                        }
                        catch
                        {
                        }
                        finally
                        {
                            try { if (Marshal.IsComObject(win)) Marshal.ReleaseComObject(win); } catch { }
                        }
                    }
                }

                foreach (var kv in tabsByHwnd)
                {
                    List<string> paths = kv.Value;
                    if (paths.Count == 1)
                    {
                        result[kv.Key] = paths[0];
                        continue;
                    }

                    // Multiple tabs on one CabinetWClass HWND: prefer the tab matching the window's active title
                    string winTitle = Win32Interop.GetWindowTextSafe(kv.Key);
                    string matchedActive = null;
                    if (!string.IsNullOrWhiteSpace(winTitle))
                    {
                        for (int i = 0; i < paths.Count; i++)
                        {
                            string leaf = Path.GetFileName(paths[i].TrimEnd('\\'));
                            if (!string.IsNullOrWhiteSpace(leaf) &&
                                winTitle.StartsWith(leaf, StringComparison.OrdinalIgnoreCase))
                            {
                                matchedActive = paths[i];
                                break;
                            }
                        }
                    }
                    result[kv.Key] = matchedActive ?? paths[0];
                }
            }
            catch
            {
            }
            finally
            {
                try { if (windows != null && Marshal.IsComObject(windows)) Marshal.ReleaseComObject(windows); } catch { }
                try { if (shellApp != null && Marshal.IsComObject(shellApp)) Marshal.ReleaseComObject(shellApp); } catch { }
            }

            return result;
        }

        private static bool IsTaskbarEligibleAppWindow(
            IntPtr hwnd,
            uint currentPid,
            out uint pid,
            out string className,
            bool excludePictureInPicture = false)
        {
            pid = 0;
            className = null;

            if (hwnd == IntPtr.Zero || !Win32Interop.IsWindow(hwnd) || !Win32Interop.IsWindowVisible(hwnd))
                return false;

            if (Win32Interop.IsWindowCloaked(hwnd))
                return false;

            long exStyle = Win32Interop.GetWindowLongPtrW(hwnd, Win32Interop.GWL_EXSTYLE).ToInt64();
            bool isAppWindow = (exStyle & Win32Interop.WS_EX_APPWINDOW) != 0;
            bool isToolWindow = (exStyle & Win32Interop.WS_EX_TOOLWINDOW) != 0;

            if (isToolWindow && !isAppWindow)
                return false;

            IntPtr owner = Win32Interop.GetWindow(hwnd, Win32Interop.GW_OWNER);
            if (owner != IntPtr.Zero && !isAppWindow)
                return false;

            if (!isAppWindow && Win32Interop.GetWindowTextLengthW(hwnd) <= 0)
                return false;

            Win32Interop.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == currentPid)
                return false;

            className = Win32Interop.GetWindowClassNameSafe(hwnd);
            if (!string.IsNullOrEmpty(className) && ExcludedWindowClasses.Contains(className))
                return false;

            // Ignore untitled / closing / preloaded File Explorer host windows even if WS_EX_APPWINDOW is set
            if (string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
                Win32Interop.GetWindowTextLengthW(hwnd) <= 0)
            {
                return false;
            }

            // Optionally exclude floating always-on-top browser Picture-in-Picture overlays from Bin UI lists
            // while still allowing SyncRunningWindowsCore to hide their standalone taskbar button.
            if (excludePictureInPicture &&
                (exStyle & Win32Interop.WS_EX_TOPMOST) != 0 &&
                IsPictureInPictureWindow(hwnd, className))
            {
                return false;
            }

            return true;
        }

        private static bool IsPictureInPictureWindow(IntPtr hwnd, string className)
        {
            if (string.IsNullOrEmpty(className))
                return false;

            bool isBrowserClass =
                className.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(className, "MozillaWindowClass", StringComparison.OrdinalIgnoreCase);
            if (!isBrowserClass)
                return false;

            string title = Win32Interop.GetWindowTextSafe(hwnd).Trim();
            return string.Equals(title, "Picture in picture", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(title, "Picture-in-Picture", StringComparison.OrdinalIgnoreCase);
        }

        private bool EnsureTaskbarListReady(out bool explorerRestarted)
        {
            explorerRestarted = false;
            IntPtr shellTray = Win32Interop.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (shellTray == IntPtr.Zero)
                return false;

            if (_lastShellTrayHwnd != IntPtr.Zero && _lastShellTrayHwnd != shellTray)
            {
                explorerRestarted = true;
            }
            _lastShellTrayHwnd = shellTray;

            if (_taskbarList != null)
                return true;

            try
            {
                var candidate = Win32Interop.CreateTaskbarList();
                if (candidate.HrInit() == 0)
                {
                    _taskbarList = candidate;
                    return true;
                }
                Marshal.ReleaseComObject(candidate);
            }
            catch
            {
            }

            return false;
        }

        public void RestoreAllHiddenWindows()
        {
            _switcherRestoreActive = false;
            try { _switcherEndTimer?.Stop(); } catch { }

            if (_hiddenHwnds.Count == 0)
                return;

            if (_taskbarList != null || EnsureTaskbarListReady(out _))
            {
                foreach (IntPtr hwnd in _hiddenHwnds.ToList())
                {
                    if (IsTaskbarEligibleAppWindow(hwnd, _currentPid, out _, out _))
                    {
                        try { _taskbarList.AddTab(hwnd); } catch { }
                    }
                }
            }

            _hiddenHwnds.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            try { _debounceTimer?.Stop(); } catch { }
            try { _pollTimer?.Stop(); } catch { }
            try { _switcherEndTimer?.Stop(); } catch { }
            try { if (_sessionSwitchHandler != null) Microsoft.Win32.SystemEvents.SessionSwitch -= _sessionSwitchHandler; } catch { }
            try { if (_powerModeChangedHandler != null) Microsoft.Win32.SystemEvents.PowerModeChanged -= _powerModeChangedHandler; } catch { }

            if (_keyboardHook != IntPtr.Zero)
            {
                try { Win32Interop.UnhookWindowsHookEx(_keyboardHook); } catch { }
                _keyboardHook = IntPtr.Zero;
            }

            if (_showHook != IntPtr.Zero)
            {
                Win32Interop.UnhookWinEvent(_showHook);
                _showHook = IntPtr.Zero;
            }
            if (_foregroundHook != IntPtr.Zero)
            {
                Win32Interop.UnhookWinEvent(_foregroundHook);
                _foregroundHook = IntPtr.Zero;
            }
            if (_minimizeEndHook != IntPtr.Zero)
            {
                Win32Interop.UnhookWinEvent(_minimizeEndHook);
                _minimizeEndHook = IntPtr.Zero;
            }
            if (_switchHook != IntPtr.Zero)
            {
                Win32Interop.UnhookWinEvent(_switchHook);
                _switchHook = IntPtr.Zero;
            }

            RestoreAllHiddenWindows();

            if (_taskbarList != null)
            {
                try { Marshal.ReleaseComObject(_taskbarList); } catch { }
                _taskbarList = null;
            }
        }
    }
}
