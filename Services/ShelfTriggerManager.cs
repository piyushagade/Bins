using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using WinBins.Interop;
using WinBins.Models;

namespace WinBins.Services
{
    /// <summary>
    /// Handles global mouse button triggers and click-outside dismissal for the Quick Shelf.
    /// Installs WH_MOUSE_LL on a dedicated, isolated native message-pump thread (never on the WPF UI thread)
    /// so heavy UI/COM/timer work can never block WM_MOUSEMOVE delivery or cause cursor jitter.
    /// </summary>
    public sealed class ShelfTriggerManager : IDisposable
    {
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;

        private readonly Dispatcher _dispatcher;
        private readonly object _hookLifecycleLock = new object();
        private Win32Interop.LowLevelMouseProc _mouseProc;
        private IntPtr _mouseHook = IntPtr.Zero;
        private Thread _hookThread;
        private uint _hookThreadId;

        private volatile bool _enabled;
        private volatile bool _isShelfOpen;
        private volatile int _mouseButton = (int)ShelfMouseTrigger.None;
        private volatile bool _requireCtrl;
        private volatile bool _requireAlt;
        private volatile bool _requireShift;
        private bool _swallowNextMiddleUp;
        private bool _swallowNextXUp;
        private volatile bool _disposed;

        public event Action<int, int> MouseTriggered;
        public event Action ClickedOutsideShelf;
        public Func<int, int, bool> IsPointInsideOpenShelf;

        public ShelfTriggerManager(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
        }

        public void SetShelfOpen(bool isOpen)
        {
            if (_disposed)
                return;

            _isShelfOpen = isOpen;
            if (_isShelfOpen || (_enabled && (ShelfMouseTrigger)_mouseButton != ShelfMouseTrigger.None))
            {
                EnsureHook();
            }
            else
            {
                UninstallHook();
            }
        }

        public void Sync(AppConfig config)
        {
            if (_disposed)
                return;

            if (config == null || !config.ShelfEnabled || config.ShelfMouseButton == ShelfMouseTrigger.None)
            {
                _enabled = false;
                _mouseButton = (int)ShelfMouseTrigger.None;
                if (!_isShelfOpen)
                {
                    UninstallHook();
                }
                return;
            }

            _enabled = true;
            _mouseButton = (int)config.ShelfMouseButton;
            _requireCtrl = config.ShelfMouseRequireCtrl;
            _requireAlt = config.ShelfMouseRequireAlt;
            _requireShift = config.ShelfMouseRequireShift;

            EnsureHook();
        }

        private void EnsureHook()
        {
            lock (_hookLifecycleLock)
            {
                if (_hookThread != null || _disposed)
                    return;

                using (var ready = new ManualResetEventSlim(false))
                {
                    _hookThread = new Thread(() => RunHookMessageLoop(ready))
                    {
                        IsBackground = true,
                        Priority = ThreadPriority.AboveNormal,
                        Name = "WinBins_MouseHookThread"
                    };
                    _hookThread.Start();
                    ready.Wait(1500);
                }
            }
        }

        private void RunHookMessageLoop(ManualResetEventSlim ready)
        {
            _hookThreadId = Win32Interop.GetCurrentThreadId();
            _mouseProc = MouseHookCallback;

            try
            {
                IntPtr hMod = IntPtr.Zero;
                try
                {
                    using (Process curProcess = Process.GetCurrentProcess())
                    using (ProcessModule curModule = curProcess.MainModule)
                    {
                        if (curModule != null)
                        {
                            hMod = Win32Interop.GetModuleHandleW(curModule.ModuleName);
                        }
                    }
                }
                catch
                {
                }

                _mouseHook = Win32Interop.SetWindowsHookExW(Win32Interop.WH_MOUSE_LL, _mouseProc, hMod, 0);
            }
            catch
            {
                _mouseHook = IntPtr.Zero;
            }
            finally
            {
                try { ready.Set(); } catch { }
            }

            if (_mouseHook == IntPtr.Zero)
                return;

            try
            {
                while (Win32Interop.GetMessageW(out Win32Interop.MSG msg, IntPtr.Zero, 0, 0) > 0)
                {
                    Win32Interop.TranslateMessage(ref msg);
                    Win32Interop.DispatchMessageW(ref msg);
                }
            }
            catch
            {
            }
            finally
            {
                IntPtr hook = _mouseHook;
                _mouseHook = IntPtr.Zero;
                if (hook != IntPtr.Zero)
                {
                    try { Win32Interop.UnhookWindowsHookEx(hook); } catch { }
                }
                _hookThreadId = 0;
            }
        }

        private void UninstallHook()
        {
            _swallowNextMiddleUp = false;
            _swallowNextXUp = false;

            Thread threadToJoin;
            uint threadId;
            lock (_hookLifecycleLock)
            {
                threadToJoin = _hookThread;
                threadId = _hookThreadId;
                _hookThread = null;
            }

            if (threadId != 0)
            {
                try { Win32Interop.PostThreadMessageW(threadId, Win32Interop.WM_QUIT, IntPtr.Zero, IntPtr.Zero); } catch { }
            }

            if (threadToJoin != null && threadToJoin != Thread.CurrentThread)
            {
                try { threadToJoin.Join(400); } catch { }
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // Fast-path WM_MOUSEMOVE immediately (< 1us, zero allocations) so pointer motion stays 100% fluid
            int msg = wParam.ToInt32();
            if (nCode < 0 || msg == Win32Interop.WM_MOUSEMOVE)
            {
                return Win32Interop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            if (msg == Win32Interop.WM_MBUTTONUP && _swallowNextMiddleUp)
            {
                _swallowNextMiddleUp = false;
                return new IntPtr(1);
            }

            if (msg == Win32Interop.WM_XBUTTONUP && _swallowNextXUp)
            {
                _swallowNextXUp = false;
                return new IntPtr(1);
            }

            if (_isShelfOpen && (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN))
            {
                var clickInfo = Marshal.PtrToStructure<Win32Interop.MSLLHOOKSTRUCT>(lParam);
                int cx = clickInfo.pt.X;
                int cy = clickInfo.pt.Y;
                // Check hit-test on UI dispatcher so the hook thread never touches WPF UI objects directly
                _dispatcher.BeginInvoke(
                    DispatcherPriority.Send,
                    new Action(() =>
                    {
                        var checker = IsPointInsideOpenShelf;
                        if (checker != null && !checker(cx, cy))
                        {
                            ClickedOutsideShelf?.Invoke();
                        }
                    }));
            }

            if (_enabled)
            {
                var triggerButton = (ShelfMouseTrigger)_mouseButton;
                bool isMatch = false;
                bool isMiddle = false;

                if (msg == Win32Interop.WM_MBUTTONDOWN && triggerButton == ShelfMouseTrigger.MiddleButton)
                {
                    isMatch = ModifiersMatch();
                    isMiddle = true;
                }
                else if (msg == Win32Interop.WM_XBUTTONDOWN &&
                         (triggerButton == ShelfMouseTrigger.XButton1 || triggerButton == ShelfMouseTrigger.XButton2))
                {
                    var info = Marshal.PtrToStructure<Win32Interop.MSLLHOOKSTRUCT>(lParam);
                    uint xButton = (info.mouseData >> 16) & 0xFFFF;
                    if ((triggerButton == ShelfMouseTrigger.XButton1 && xButton == 1) ||
                        (triggerButton == ShelfMouseTrigger.XButton2 && xButton == 2))
                    {
                        isMatch = ModifiersMatch();
                    }
                }

                if (isMatch)
                {
                    var info = Marshal.PtrToStructure<Win32Interop.MSLLHOOKSTRUCT>(lParam);
                    if (isMiddle)
                        _swallowNextMiddleUp = true;
                    else
                        _swallowNextXUp = true;

                    int x = info.pt.X;
                    int y = info.pt.Y;
                    _dispatcher.BeginInvoke(
                        DispatcherPriority.Send,
                        new Action(() => MouseTriggered?.Invoke(x, y)));

                    return new IntPtr(1);
                }
            }

            return Win32Interop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private bool ModifiersMatch()
        {
            if (_requireCtrl && (Win32Interop.GetAsyncKeyState(VK_CONTROL) & 0x8000) == 0)
                return false;
            if (_requireAlt && (Win32Interop.GetAsyncKeyState(VK_MENU) & 0x8000) == 0)
                return false;
            if (_requireShift && (Win32Interop.GetAsyncKeyState(VK_SHIFT) & 0x8000) == 0)
                return false;
            return true;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            UninstallHook();
        }
    }
}
