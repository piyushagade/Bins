using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WinBins.Interop
{
    /// <summary>
    /// Displays the native Windows Explorer shell context menu (IContextMenu)
    /// for a file or folder at the given screen coordinates.
    /// </summary>
    public static class ShellContextMenu
    {
        private const uint CMD_FIRST = 1;
        private const uint CMD_LAST = 0x7FFF;

        private const uint CMF_NORMAL = 0x00000000;
        private const uint CMF_EXPLORE = 0x00000004;
        private const uint CMF_CANRENAME = 0x00000010;
        private const uint CMF_EXTENDEDVERBS = 0x00000100;

        private const uint GCS_VERBW = 0x00000004;

        private const uint TPM_RETURNCMD = 0x0100;
        private const uint TPM_RIGHTBUTTON = 0x0002;

        private const uint CMIC_MASK_UNICODE = 0x00004000;
        private const uint CMIC_MASK_ASYNCOK = 0x00100000;
        private const uint CMIC_MASK_PTINVOKE = 0x20000000;
        private const int SW_SHOWNORMAL = 1;

        private const int WM_NULL = 0x0000;
        private const int WM_INITMENUPOPUP = 0x0117;
        private const int WM_DRAWITEM = 0x002B;
        private const int WM_MEASUREITEM = 0x002C;
        private const int WM_MENUCHAR = 0x0120;

        private static Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        private static Guid IID_IContextMenu = new Guid("000214E4-0000-0000-C000-000000000046");

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CMINVOKECOMMANDINFOEX
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public IntPtr lpVerb;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpParameters;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpDirectory;
            public int nShow;
            public uint dwHotKey;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpTitle;
            public IntPtr lpVerbW;
            public string lpParametersW;
            public string lpDirectoryW;
            public string lpTitleW;
            public POINT ptInvoke;
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214E6-0000-0000-C000-000000000046")]
        private interface IShellFolder
        {
            [PreserveSig]
            int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig]
            int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
            [PreserveSig]
            int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig]
            int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
            [PreserveSig]
            int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
            [PreserveSig]
            int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
            [PreserveSig]
            int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214E4-0000-0000-C000-000000000046")]
        private interface IContextMenu
        {
            [PreserveSig]
            int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig]
            int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig]
            int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F4-0000-0000-C000-000000000046")]
        private interface IContextMenu2
        {
            [PreserveSig]
            int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig]
            int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig]
            int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
            [PreserveSig]
            int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
        private interface IContextMenu3
        {
            [PreserveSig]
            int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig]
            int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig]
            int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
            [PreserveSig]
            int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
            [PreserveSig]
            int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszName,
            IntPtr pbc,
            out IntPtr ppidl,
            uint sfgaoIn,
            out uint psfgaoOut);

        [DllImport("shell32.dll")]
        private static extern int SHBindToParent(
            IntPtr pidl,
            ref Guid riid,
            out IntPtr ppv,
            out IntPtr ppidlLast);

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern uint TrackPopupMenuEx(
            IntPtr hMenu,
            uint uFlags,
            int x,
            int y,
            IntPtr hwnd,
            IntPtr lptpm);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#136")]
        private static extern void FlushMenuThemes();

        private static void ApplyMenuTheme()
        {
            try
            {
                // 2 = ForceDark, 3 = ForceLight
                bool dark = !Views.FluentTheme.IsWindowsAppLightMode();
                SetPreferredAppMode(dark ? 2 : 3);
                FlushMenuThemes();
            }
            catch
            {
            }
        }

        private static string TryGetCommandVerb(IContextMenu contextMenu, uint verbId)
        {
            IntPtr buffer = IntPtr.Zero;
            try
            {
                const int maxChars = 256;
                buffer = Marshal.AllocHGlobal(maxChars * 2);
                int hr = contextMenu.GetCommandString((UIntPtr)verbId, GCS_VERBW, IntPtr.Zero, buffer, maxChars);
                if (hr == 0)
                {
                    return Marshal.PtrToStringUni(buffer);
                }
            }
            catch
            {
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                    Marshal.FreeHGlobal(buffer);
            }
            return null;
        }

        private static void HandleRenameVerb(Window owner, string fullPath)
        {
            bool isDir = Directory.Exists(fullPath);
            string currentName = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string parentDir = Path.GetDirectoryName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(parentDir) || string.IsNullOrEmpty(currentName))
                return;

            var dlg = new Views.RenameDialogWindow(
                isDir ? "Rename Folder" : "Rename File",
                "Enter a new name:",
                currentName)
            {
                Owner = owner
            };

            if (dlg.ShowDialog() != true)
                return;

            string newName = (dlg.ResultText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(newName) || string.Equals(newName, currentName, StringComparison.Ordinal))
                return;

            string destPath = Path.Combine(parentDir, newName);
            if (isDir)
                Directory.Move(fullPath, destPath);
            else
                File.Move(fullPath, destPath);
        }

        public static bool ShowAtCursor(Window owner, string fullPath, bool extendedVerbs = false)
        {
            if (!GetCursorPos(out POINT pt))
                return false;

            return Show(owner, fullPath, pt.x, pt.y, extendedVerbs);
        }

        public static bool Show(Window owner, string fullPath, int screenX, int screenY, bool extendedVerbs = false)
        {
            if (owner == null || string.IsNullOrWhiteSpace(fullPath))
                return false;

            if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
                return false;

            var hwndSource = PresentationSource.FromVisual(owner) as HwndSource;
            IntPtr hwnd = hwndSource?.Handle ?? new WindowInteropHelper(owner).Handle;
            if (hwnd == IntPtr.Zero)
                return false;

            IntPtr pidl = IntPtr.Zero;
            IntPtr parentFolderPtr = IntPtr.Zero;
            IntPtr ctxMenuPtr = IntPtr.Zero;
            IShellFolder parentFolder = null;
            IContextMenu contextMenu = null;
            IContextMenu2 contextMenu2 = null;
            IContextMenu3 contextMenu3 = null;
            IntPtr hMenu = IntPtr.Zero;
            HwndSourceHook hook = null;

            try
            {
                int hr = SHParseDisplayName(fullPath, IntPtr.Zero, out pidl, 0, out _);
                if (hr != 0 || pidl == IntPtr.Zero)
                    return false;

                hr = SHBindToParent(pidl, ref IID_IShellFolder, out parentFolderPtr, out IntPtr childPidl);
                if (hr != 0 || parentFolderPtr == IntPtr.Zero || childPidl == IntPtr.Zero)
                    return false;

                parentFolder = (IShellFolder)Marshal.GetObjectForIUnknown(parentFolderPtr);
                hr = parentFolder.GetUIObjectOf(hwnd, 1, new[] { childPidl }, ref IID_IContextMenu, IntPtr.Zero, out ctxMenuPtr);
                if (hr != 0 || ctxMenuPtr == IntPtr.Zero)
                    return false;

                contextMenu = (IContextMenu)Marshal.GetObjectForIUnknown(ctxMenuPtr);
                contextMenu2 = contextMenu as IContextMenu2;
                contextMenu3 = contextMenu as IContextMenu3;

                hMenu = CreatePopupMenu();
                if (hMenu == IntPtr.Zero)
                    return false;

                uint flags = CMF_NORMAL | CMF_EXPLORE | CMF_CANRENAME;
                if (extendedVerbs)
                    flags |= CMF_EXTENDEDVERBS;

                hr = contextMenu.QueryContextMenu(hMenu, 0, CMD_FIRST, CMD_LAST, flags);
                if (hr < 0)
                    return false;

                ApplyMenuTheme();

                if (hwndSource != null && (contextMenu3 != null || contextMenu2 != null))
                {
                    hook = (IntPtr msgHwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                    {
                        if (msg == WM_INITMENUPOPUP || msg == WM_DRAWITEM || msg == WM_MEASUREITEM || msg == WM_MENUCHAR)
                        {
                            if (contextMenu3 != null)
                            {
                                if (contextMenu3.HandleMenuMsg2((uint)msg, wParam, lParam, out IntPtr result) == 0)
                                {
                                    handled = true;
                                    return result;
                                }
                            }
                            else if (contextMenu2 != null)
                            {
                                if (contextMenu2.HandleMenuMsg((uint)msg, wParam, lParam) == 0)
                                {
                                    handled = true;
                                    return IntPtr.Zero;
                                }
                            }
                        }
                        return IntPtr.Zero;
                    };
                    hwndSource.AddHook(hook);
                }

                // Win32 requirement: owner must be foreground before TrackPopupMenuEx and receive WM_NULL after
                SetForegroundWindow(hwnd);
                uint selected = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, screenX, screenY, hwnd, IntPtr.Zero);
                PostMessage(hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

                if (selected < CMD_FIRST)
                    return false;

                uint verbId = selected - CMD_FIRST;
                string verb = TryGetCommandVerb(contextMenu, verbId);
                if (string.Equals(verb, "rename", StringComparison.OrdinalIgnoreCase))
                {
                    HandleRenameVerb(owner, fullPath);
                    return true;
                }

                var ici = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX)),
                    fMask = CMIC_MASK_UNICODE | CMIC_MASK_ASYNCOK | CMIC_MASK_PTINVOKE,
                    hwnd = hwnd,
                    lpVerb = (IntPtr)verbId,
                    lpVerbW = (IntPtr)verbId,
                    nShow = SW_SHOWNORMAL,
                    ptInvoke = new POINT { x = screenX, y = screenY }
                };

                contextMenu.InvokeCommand(ref ici);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hwndSource != null && hook != null)
                    hwndSource.RemoveHook(hook);

                if (hMenu != IntPtr.Zero)
                    DestroyMenu(hMenu);

                if (contextMenu != null)
                    Marshal.ReleaseComObject(contextMenu);
                if (ctxMenuPtr != IntPtr.Zero)
                    Marshal.Release(ctxMenuPtr);

                if (parentFolder != null)
                    Marshal.ReleaseComObject(parentFolder);
                if (parentFolderPtr != IntPtr.Zero)
                    Marshal.Release(parentFolderPtr);

                if (pidl != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(pidl);
            }
        }
    }
}
