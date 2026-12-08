using System;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WinBins.Interop;
using WinBins.Models;
using WinBins.Services;
using WinBins.Views;

namespace WinBins
{
    public static class Program
    {
        private const string MutexName = @"Local\WinBins_SingleInstance_Mutex_v1";
        private const string PipeName = @"WinBins_IPC_Pipe_v1";

        [STAThread]
        public static void Main(string[] args)
        {
            // Enable Per-Monitor V2 DPI Awareness (-4 = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)
            try
            {
                Win32Interop.SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch { }

            Win32Interop.ClearAppStartingCursor();
            Win32Interop.GetCursorPos(out Win32Interop.POINT launchCursor);
            string commandPayload = ParseArgsToPayload(args, launchCursor, out bool startInBackground, out bool requestQuit);

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (requestQuit)
                    {
                        SendIpcMessage("EXIT_APP");
                        return;
                    }

                    // Grant foreground activation rights to the running Bins tray instance before signaling IPC
                    Win32Interop.AllowSetForegroundWindow(-1);
                    SendIpcMessage(commandPayload);
                    return;
                }

                if (requestQuit)
                {
                    return;
                }

                Win32Interop.SetCurrentProcessExplicitAppUserModelID("WinBins.Manager.App");

                var app = new BinsApplication(commandPayload, startInBackground);
                app.Run();
            }
        }

        private static string ParseArgsToPayload(
            string[] args,
            Win32Interop.POINT launchCursor,
            out bool background,
            out bool requestQuit)
        {
            background = false;
            requestQuit = false;
            if (args == null || args.Length == 0)
                return "SHOW_MANAGER";

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? string.Empty;
                if (string.Equals(a, "--bin", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--open-bin", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"OPEN_BIN|{args[++i]}|{launchCursor.X}|{launchCursor.Y}";
                }
                else if (string.Equals(a, "--launch-item", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 2 < args.Length)
                    {
                        string binId = args[++i];
                        string itemId = args[++i];
                        return $"LAUNCH_ITEM|{binId}|{itemId}";
                    }
                }
                else if (string.Equals(a, "--open-all", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"OPEN_ALL|{args[++i]}";
                }
                else if (string.Equals(a, "--add-item", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"ADD_ITEM|{args[++i]}";
                }
                else if (string.Equals(a, "--add-path", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 2 < args.Length)
                    {
                        string binId = args[++i];
                        string itemPath = args[++i];
                        return $"ADD_PATH|{binId}|{itemPath}";
                    }
                }
                else if (string.Equals(a, "--profile", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"SWITCH_PROFILE|{args[++i]}";
                }
                else if (string.Equals(a, "--flyout-options", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"FLYOUT_OPTIONS|{args[++i]}";
                }
                else if (string.Equals(a, "--customize", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                        return $"CUSTOMIZE_BIN|{args[++i]}";
                }
                else if (string.Equals(a, "--new-bin", StringComparison.OrdinalIgnoreCase))
                {
                    return "NEW_BIN";
                }
                else if (string.Equals(a, "--search", StringComparison.OrdinalIgnoreCase))
                {
                    return "OPEN_SEARCH";
                }
                else if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase))
                {
                    return "SHOW_SETTINGS";
                }
                else if (string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase))
                {
                    background = true;
                }
                else if (string.Equals(a, "--quit", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "--exit", StringComparison.OrdinalIgnoreCase))
                {
                    requestQuit = true;
                }
            }

            return background ? string.Empty : "SHOW_MANAGER";
        }

        private static void SendIpcMessage(string message)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(400);
                    using (var writer = new StreamWriter(client) { AutoFlush = true })
                    {
                        writer.WriteLine(message);
                    }
                }
            }
            catch
            {
            }
        }
    }

    public class BinsApplication : Application
    {
        private const string PipeName = @"WinBins_IPC_Pipe_v1";

        private readonly string _initialPayload;
        private readonly bool _startInBackground;

        private ConfigService _configService;
        private IconService _iconService;
        private AnalyticsService _analyticsService;
        private UpdateCheckService _updateCheckService;
        private UpdateCheckResult _availableUpdate;
        private string _pendingBalloonClickUrl;
        private TaskbarBinHostManager _taskbarManager;
        private RunningAppsTaskbarManager _runningAppsManager;
        private TaskbarIndicatorOverlayManager _indicatorOverlayManager;
        private GlobalHotkeyManager _hotkeyManager;
        private ShelfTriggerManager _shelfTriggerManager;
        private ShelfWindow _shelfWindow;
        private StashService _stashService;
        private StashFlyoutWindow _stashFlyoutWindow;
        private StashTaskbarWidgetWindow _stashWidgetWindow;
        private BinPopupWindow _popupWindow;
        private BinRunningPeekWindow _peekWindow;
        private OmniSearchWindow _omniSearchWindow;
        private MainWindow _mainWindow;
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private TrayMenuWindow _trayMenuWindow;
        private Icon _trayDrawingIcon;
        private System.Windows.Threading.DispatcherTimer _memoryTrimTimer;
        private bool _isShuttingDown;
        private CancellationTokenSource _ipcCts;

        public BinsApplication(string initialPayload, bool startInBackground)
        {
            _initialPayload = initialPayload;
            _startInBackground = startInBackground;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    _analyticsService?.TrackError();
                    string errPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "WinBins",
                        "error.log");
                    Directory.CreateDirectory(Path.GetDirectoryName(errPath));
                    File.AppendAllText(errPath, $"[{DateTime.Now:O}] {e.Exception}\r\n");
                }
                catch { }
            };

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try { _analyticsService?.TrackError(); } catch { }
            };
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            FluentTheme.ApplyGlobalResources(Resources);

            _configService = new ConfigService();
            _configService.Load();
            if (_configService.Current != null)
            {
                FluentTheme.ApplyTheme(
                    _configService.Current.ThemeMode,
                    _configService.Current.FlyoutBackdrop,
                    _configService.Current.FlyoutOpacityPercent);

                if (_configService.IsFirstRun && !_configService.Current.HasSelectedLanguage &&
                    !_startInBackground && string.IsNullOrWhiteSpace(_initialPayload))
                {
                    var langPicker = new LanguagePickerDialogWindow(_configService.Current.LanguageCode);
                    langPicker.ShowDialog();
                    _configService.Current.LanguageCode = string.IsNullOrWhiteSpace(langPicker.SelectedLanguageCode)
                        ? "en"
                        : langPicker.SelectedLanguageCode;
                    _configService.Current.HasSelectedLanguage = true;
                    _configService.Save(notify: false);
                }

                LocalizationService.Initialize(_configService.Current.LanguageCode);
                ShellContextMenuService.SyncExplorerContextMenu(_configService.Current);
            }
            else
            {
                LocalizationService.Initialize("en");
            }

            _iconService = new IconService(_configService);
            _analyticsService = new AnalyticsService(_configService);
            _analyticsService.Start();
            LauncherService.WorkspaceLaunched += () => _analyticsService?.TrackFeature("launch-all");

            _updateCheckService = new UpdateCheckService(_configService);
            _updateCheckService.UpdateAvailable += OnUpdateAvailable;
            _updateCheckService.Start();

            _taskbarManager = new TaskbarBinHostManager(_configService, _iconService, Dispatcher);
            _runningAppsManager = new RunningAppsTaskbarManager(_configService, Dispatcher);
            _indicatorOverlayManager = new TaskbarIndicatorOverlayManager(_configService, _taskbarManager, _runningAppsManager, Dispatcher);
            _hotkeyManager = new GlobalHotkeyManager();
            _shelfTriggerManager = new ShelfTriggerManager(Dispatcher);
            _stashService = new StashService();
            _stashFlyoutWindow = new StashFlyoutWindow(
                _configService,
                _iconService,
                _stashService,
                onAddToBin: (bin, filePath) =>
                {
                    if (bin != null && !string.IsNullOrWhiteSpace(filePath) && (File.Exists(filePath) || Directory.Exists(filePath)))
                    {
                        bool exists = bin.Items.Any(it => string.Equals(it.TargetPath, filePath, StringComparison.OrdinalIgnoreCase));
                        if (!exists)
                        {
                            bin.Items.Add(BinItem.FromPath(filePath));
                            bin.IconRevision++;
                            _configService.Save();
                            _taskbarManager.RefreshBin(bin);
                            _runningAppsManager.SyncRunningWindows();
                            _mainWindow?.RefreshFullUi();
                            RebuildTrayMenu();
                        }
                    }
                },
                onOpenSettings: () => EnsureMainWindow().OpenSettingsPane());
            _stashWidgetWindow = new StashTaskbarWidgetWindow(
                _configService,
                _stashService,
                _stashFlyoutWindow,
                onOpenSettings: () => EnsureMainWindow().OpenSettingsPane());

            _popupWindow = new BinPopupWindow(
                _configService,
                _iconService,
                _runningAppsManager,
                _taskbarManager,
                onCustomizeRequested: bin => ShowManager(bin),
                onBinModified: bin =>
                {
                    _taskbarManager.RefreshBin(bin);
                    _runningAppsManager.SyncRunningWindows();
                    _hotkeyManager.SyncHotkeys(_configService.Current?.Bins, _configService.Current?.GlobalSearchHotkey, _configService.Current?.ShelfHotkey);
                    _shelfTriggerManager.Sync(_configService.Current);
                    _mainWindow?.RefreshFullUi();
                    RebuildTrayMenu();
                });

            _taskbarManager.BinTaskbarIconClicked += (bin, cursorPt) =>
            {
                _peekWindow?.HidePeek();
                _popupWindow.ToggleAtScreenPoint(bin, cursorPt);
                if (_popupWindow.IsVisible)
                    _analyticsService?.TrackFeature("flyout");
            };

            _taskbarManager.IsPopupCurrentlyOpen = () => _popupWindow != null && _popupWindow.IsVisible;

            _taskbarManager.BinTaskbarHoverTriggered += (bin, anchorPt, isDragHover) =>
            {
                _peekWindow?.HidePeek();
                // When triggered by dragging a file over the taskbar icon, keep popup open until drop/dismiss;
                // when triggered by normal cursor hover, enable auto-dismiss when cursor leaves safe zone.
                _popupWindow.ShowForBin(bin, anchorPt, openedByHover: true);
                _analyticsService?.TrackFeature("flyout");
            };

            _taskbarManager.BinTaskbarHoverSwitchTriggered += (bin, anchorPt) =>
            {
                if (_omniSearchWindow != null && _omniSearchWindow.IsVisible)
                    return;

                _peekWindow?.HidePeek();
                if (_popupWindow.SwitchToBinOnHover(bin, anchorPt))
                {
                    _analyticsService?.TrackFeature("flyout");
                }
            };

            _taskbarManager.BinTaskbarPeekTriggered += (bin, anchorPt) =>
            {
                if (!(_configService.Current?.ShowRunningPeekOnHover ?? true))
                    return;
                if (_popupWindow.IsVisible || (_omniSearchWindow != null && _omniSearchWindow.IsVisible))
                    return;

                EnsurePeekWindow().TryShowForBin(bin, anchorPt);
            };

            _hotkeyManager.BinHotkeyPressed += bin =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _peekWindow?.HidePeek();
                    _omniSearchWindow?.HideSearch();
                    if (!_taskbarManager.TryGetBinTaskbarAnchorPoint(bin.Id, out System.Drawing.Point anchorPt))
                    {
                        Win32Interop.GetCursorPos(out Win32Interop.POINT cursorPt);
                        anchorPt = new System.Drawing.Point(cursorPt.X, cursorPt.Y);
                    }
                    _popupWindow.ToggleAtScreenPoint(bin, anchorPt);
                    if (_popupWindow.IsVisible)
                        _analyticsService?.TrackFeature("flyout");
                }));
            };

            _hotkeyManager.GlobalSearchHotkeyPressed += () =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _peekWindow?.HidePeek();
                    _popupWindow?.HidePopup();
                    _shelfWindow?.CloseEntireCascade();
                    EnsureOmniSearchWindow().ToggleSearch();
                    if (_omniSearchWindow != null && _omniSearchWindow.IsVisible)
                        _analyticsService?.TrackFeature("omnisearch");
                }));
            };

            _hotkeyManager.ShelfHotkeyPressed += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => ToggleShelfAtCursor()));
            };

            _shelfTriggerManager.MouseTriggered += (x, y) =>
            {
                ToggleShelfAtPoint(x, y);
            };

            _shelfTriggerManager.IsPointInsideOpenShelf = (x, y) =>
                _shelfWindow != null && _shelfWindow.IsVisible && _shelfWindow.ContainsPhysicalPoint(x, y);

            _shelfTriggerManager.ClickedOutsideShelf += () =>
            {
                if ((_configService.Current?.ShelfCloseOnClickOutside ?? true) &&
                    _shelfWindow != null && _shelfWindow.IsVisible &&
                    !_shelfWindow.IsContextMenuOrDragActive)
                {
                    _shelfWindow.CloseEntireCascade();
                    _shelfWindow = null;
                }
            };

            _taskbarManager.BinClosedFromTaskbar += () =>
            {
                _runningAppsManager?.SyncRunningWindows();
                _mainWindow?.RefreshFullUi();
                RebuildTrayMenu();
            };

            _taskbarManager.TaskbarPinStateChanged += () =>
            {
                _runningAppsManager?.SyncRunningWindows();
                _mainWindow?.RefreshFullUi();
            };

            _taskbarManager.SyncAllBins();
            _runningAppsManager.SyncRunningWindows();
            _indicatorOverlayManager.SyncIndicators();
            _hotkeyManager.SyncHotkeys(_configService.Current?.Bins, _configService.Current?.GlobalSearchHotkey, _configService.Current?.ShelfHotkey);
            _shelfTriggerManager.Sync(_configService.Current);
            _stashWidgetWindow.SyncSettings();
            InitializeSystemTray();
            StartIpcServer();

            if (!string.IsNullOrWhiteSpace(_initialPayload))
            {
                HandleIpcCommand(_initialPayload, isInitialStartup: true);
            }
            else if (!_startInBackground)
            {
                ShowManager(null);
            }

            ScheduleMemoryTrim(6000);
        }

        private BinRunningPeekWindow EnsurePeekWindow()
        {
            if (_peekWindow == null)
            {
                _peekWindow = new BinRunningPeekWindow(
                    _configService,
                    _iconService,
                    _runningAppsManager,
                    _taskbarManager,
                    (bin, anchorPt) =>
                    {
                        _popupWindow?.ToggleAtScreenPoint(bin, anchorPt);
                    });
            }
            return _peekWindow;
        }

        private OmniSearchWindow EnsureOmniSearchWindow()
        {
            if (_omniSearchWindow == null)
            {
                _omniSearchWindow = new OmniSearchWindow(
                    _configService,
                    _iconService,
                    _runningAppsManager,
                    onOpenBinEditor: bin => ShowManager(bin));
            }
            return _omniSearchWindow;
        }

        private void ToggleShelfAtCursor()
        {
            Win32Interop.GetCursorPos(out Win32Interop.POINT pt);
            ToggleShelfAtPoint(pt.X, pt.Y);
        }

        private void ToggleShelfAtPoint(int physicalX, int physicalY)
        {
            if (_shelfWindow != null && _shelfWindow.IsVisible)
            {
                _shelfWindow.CloseEntireCascade();
                _shelfWindow = null;
                return;
            }

            _peekWindow?.HidePeek();
            _popupWindow?.HidePopup();
            _omniSearchWindow?.HideSearch();

            var shelf = new ShelfWindow(
                _configService,
                _iconService,
                onOpenSettings: () => ShowManager(null));
            shelf.Closed += (_, __) =>
            {
                if (ReferenceEquals(_shelfWindow, shelf))
                {
                    _shelfWindow = null;
                    _shelfTriggerManager?.SetShelfOpen(false);
                }
            };
            _shelfWindow = shelf;
            _shelfTriggerManager?.SetShelfOpen(true);
            shelf.ShowAtCursor(physicalX, physicalY);
            _analyticsService?.TrackFeature("shelf");
        }

        private MainWindow EnsureMainWindow()
        {
            if (_mainWindow == null)
            {
                var win = new MainWindow(
                    _configService,
                    _iconService,
                    _taskbarManager,
                    _popupWindow,
                    _runningAppsManager,
                    _hotkeyManager,
                    onOpenSearch: () =>
                    {
                        EnsureOmniSearchWindow().ShowSearch();
                        _analyticsService?.TrackFeature("omnisearch");
                    },
                    updateCheckService: _updateCheckService,
                    onShelfConfigChanged: () =>
                    {
                        _shelfTriggerManager?.Sync(_configService.Current);
                    },
                    onStashConfigChanged: () =>
                    {
                        _stashWidgetWindow?.SyncSettings();
                    },
                    onRequestAppExit: ExitCleanly);

                win.IsVisibleChanged += (_, __) => _indicatorOverlayManager?.NotifyTaskbarLayoutShifted();
                win.Closed += (_, __) =>
                {
                    _indicatorOverlayManager?.NotifyTaskbarLayoutShifted();
                    if (ReferenceEquals(_mainWindow, win))
                    {
                        _mainWindow = null;
                    }

                    if (!_isShuttingDown && !win.AllowRealClose && !(_configService.Current?.MinimizeToTrayOnClose ?? true))
                    {
                        ExitCleanly();
                        return;
                    }

                    ScheduleMemoryTrim(2000);
                };

                _mainWindow = win;
            }
            return _mainWindow;
        }

        private void ScheduleMemoryTrim(int delayMs)
        {
            if (_isShuttingDown)
                return;

            if (_memoryTrimTimer == null)
            {
                _memoryTrimTimer = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                    Dispatcher);
                _memoryTrimTimer.Tick += (_, __) =>
                {
                    _memoryTrimTimer.Stop();
                    if (_isShuttingDown)
                        return;

                    try
                    {
                        _iconService?.TrimGdiBitmapCache();
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                        Win32Interop.TrimProcessWorkingSet();
                    }
                    catch
                    {
                    }
                };
            }

            _memoryTrimTimer.Stop();
            _memoryTrimTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(500, delayMs));
            _memoryTrimTimer.Start();
        }

        private void ShowManager(BinGroup focusBin)
        {
            EnsureMainWindow().SelectAndFocusBin(focusBin);
            RebuildTrayMenu();
        }

        private void InitializeSystemTray()
        {
            _trayDrawingIcon = IconService.CreateAppDrawingIcon(32);

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Text = "Bins for Windows 11",
                Icon = _trayDrawingIcon ?? SystemIcons.Application,
                Visible = true
            };

            _trayIcon.MouseUp += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Right)
                {
                    Dispatcher.BeginInvoke(new Action(ShowTrayMenuAtCursor));
                }
            };
            _trayIcon.DoubleClick += (_, __) => Dispatcher.BeginInvoke(new Action(() => ShowManager(null)));
            _trayIcon.BalloonTipClicked += (_, __) =>
            {
                string url = _pendingBalloonClickUrl;
                _pendingBalloonClickUrl = null;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (AutoUpdaterService.CanDirectUpdate(_availableUpdate))
                    {
                        ShowManager(null);
                        _mainWindow?.ShowUpdateDialog(_availableUpdate, autoStart: false);
                        return;
                    }

                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = url,
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                }));
            };
        }

        private void ShowTrayMenuAtCursor()
        {
            if (_isShuttingDown)
                return;

            if (_trayMenuWindow != null)
            {
                _trayMenuWindow.CloseAll();
                _trayMenuWindow = null;
            }

            _peekWindow?.HidePeek();
            Win32Interop.GetCursorPos(out Win32Interop.POINT pt);

            var menu = new TrayMenuWindow(
                _configService,
                _availableUpdate,
                onOpenBin: (bin, anchorPt) =>
                {
                    _popupWindow.ShowForBin(bin, anchorPt);
                    _analyticsService?.TrackFeature("flyout");
                },
                onSwitchProfile: profileId => SwitchActiveProfile(profileId),
                onOpenShelf: ToggleShelfAtCursor,
                onOpenSearch: () =>
                {
                    _popupWindow?.HidePopup();
                    EnsureOmniSearchWindow().ShowSearch();
                    _analyticsService?.TrackFeature("omnisearch");
                },
                onOpenManager: () => ShowManager(null),
                onExit: ExitCleanly,
                onOpenReleaseUrl: url =>
                {
                    if (AutoUpdaterService.CanDirectUpdate(_availableUpdate))
                    {
                        ShowManager(null);
                        _mainWindow?.ShowUpdateDialog(_availableUpdate, autoStart: false);
                        return;
                    }

                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = url,
                            UseShellExecute = true
                        });
                    }
                    catch { }
                });

            menu.Closed += (_, __) =>
            {
                if (ReferenceEquals(_trayMenuWindow, menu))
                {
                    _trayMenuWindow = null;
                }
            };

            _trayMenuWindow = menu;
            menu.ShowAtCursor(new System.Drawing.Point(pt.X, pt.Y));
        }

        private void OnUpdateAvailable(UpdateCheckResult result, bool shouldNotifyToast)
        {
            if (_isShuttingDown || result == null || !result.IsUpdateAvailable)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isShuttingDown)
                    return;

                _availableUpdate = result;
                RebuildTrayMenu();
                _mainWindow?.SetAvailableUpdate(result);

                if (shouldNotifyToast && _trayIcon != null)
                {
                    try
                    {
                        _pendingBalloonClickUrl = result.ReleaseUrl;
                        _trayIcon.ShowBalloonTip(
                            6000,
                            "Bins Update Available",
                            $"Bins v{result.LatestVersion} is available (currently v{result.CurrentVersion}). Click to view the release.",
                            System.Windows.Forms.ToolTipIcon.Info);
                    }
                    catch { }
                }
            }));
        }

        private void RebuildTrayMenu()
        {
            // TrayMenuWindow is built dynamically from live config on right-click;
            // close any currently visible menu so stale entries are never shown.
            if (_trayMenuWindow != null)
            {
                _trayMenuWindow.CloseAll();
                _trayMenuWindow = null;
            }
        }

        private void StartIpcServer()
        {
            _ipcCts = new CancellationTokenSource();
            CancellationToken token = _ipcCts.Token;

            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
                        {
                            await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                            using (var reader = new StreamReader(server))
                            {
                                string line = await reader.ReadLineAsync().ConfigureAwait(false);
                                if (!string.IsNullOrWhiteSpace(line))
                                {
                                    _ = Dispatcher.BeginInvoke(new Action(() => HandleIpcCommand(line)));
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        await Task.Delay(150).ConfigureAwait(false);
                    }
                }
            }, token);
        }

        private void HandleIpcCommand(string command, bool isInitialStartup = false)
        {
            string[] parts = command.Split('|');
            string verb = parts[0] ?? string.Empty;

            if (string.Equals(verb, "EXIT_APP", StringComparison.OrdinalIgnoreCase))
            {
                ExitCleanly();
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "OPEN_BIN", StringComparison.OrdinalIgnoreCase))
            {
                string binId = parts[1];
                Win32Interop.GetCursorPos(out Win32Interop.POINT fallbackPt);
                int x = parts.Length > 2 && int.TryParse(parts[2], out int px) ? px : fallbackPt.X;
                int y = parts.Length > 3 && int.TryParse(parts[3], out int py) ? py : fallbackPt.Y;

                BinGroup bin = FindBin(binId);
                if (bin != null)
                {
                    _peekWindow?.HidePeek();
                    if (isInitialStartup)
                        _popupWindow.ShowForBin(bin, new System.Drawing.Point(x, y));
                    else
                        _popupWindow.ToggleAtScreenPoint(bin, new System.Drawing.Point(x, y));

                    if (_popupWindow.IsVisible)
                        _analyticsService?.TrackFeature("flyout");
                }
                else
                {
                    ShowManager(null);
                }
                return;
            }

            if (parts.Length >= 3 && string.Equals(verb, "LAUNCH_ITEM", StringComparison.OrdinalIgnoreCase))
            {
                BinGroup bin = FindBin(parts[1]);
                BinItem item = bin?.Items?.FirstOrDefault(it => string.Equals(it.Id, parts[2], StringComparison.OrdinalIgnoreCase));
                if (item != null)
                {
                    _popupWindow?.HidePopup();
                    LaunchOrActivateItem(item);
                }
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "OPEN_ALL", StringComparison.OrdinalIgnoreCase))
            {
                BinGroup bin = FindBin(parts[1]);
                if (bin?.Items != null)
                {
                    _popupWindow?.HidePopup();
                    _ = LauncherService.LaunchBinWorkspaceAsync(bin, _runningAppsManager);
                }
                return;
            }

            if (string.Equals(verb, "OPEN_SEARCH", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                EnsureOmniSearchWindow().ShowSearch();
                _analyticsService?.TrackFeature("omnisearch");
                return;
            }

            if (parts.Length >= 3 && string.Equals(verb, "ADD_PATH", StringComparison.OrdinalIgnoreCase))
            {
                string binId = parts[1];
                string rawPath = string.Join("|", parts.Skip(2)).Trim().Trim('"');
                BinGroup bin = FindBin(binId);
                if (bin != null && !string.IsNullOrWhiteSpace(rawPath) && (File.Exists(rawPath) || Directory.Exists(rawPath)))
                {
                    bool exists = bin.Items.Any(it => string.Equals(it.TargetPath, rawPath, StringComparison.OrdinalIgnoreCase));
                    if (!exists)
                    {
                        bin.Items.Add(BinItem.FromPath(rawPath));
                        bin.IconRevision++;
                        _configService.Save();
                        _taskbarManager.RefreshBin(bin);
                        _runningAppsManager.SyncRunningWindows();
                        _mainWindow?.RefreshFullUi();
                        RebuildTrayMenu();
                    }
                    try
                    {
                        _trayIcon?.ShowBalloonTip(
                            2200,
                            "Added to Bin",
                            $"Added \"{Path.GetFileName(rawPath.TrimEnd('\\'))}\" to \"{bin.Name}\".",
                            System.Windows.Forms.ToolTipIcon.None);
                    }
                    catch { }
                }
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "SWITCH_PROFILE", StringComparison.OrdinalIgnoreCase))
            {
                SwitchActiveProfile(parts[1]);
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "ADD_ITEM", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                BinGroup bin = FindBin(parts[1]);
                EnsureMainWindow().OpenBinAndPromptAddItem(bin);
                RebuildTrayMenu();
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "FLYOUT_OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                BinGroup bin = FindBin(parts[1]);
                EnsureMainWindow().OpenBinWithFlyoutOptions(bin);
                RebuildTrayMenu();
                return;
            }

            if (parts.Length >= 2 && string.Equals(verb, "CUSTOMIZE_BIN", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                BinGroup bin = FindBin(parts[1]);
                ShowManager(bin);
                return;
            }

            if (string.Equals(verb, "NEW_BIN", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                EnsureMainWindow().CreateAndFocusNewBin();
                RebuildTrayMenu();
                return;
            }

            if (string.Equals(verb, "SHOW_SETTINGS", StringComparison.OrdinalIgnoreCase))
            {
                _popupWindow?.HidePopup();
                EnsureMainWindow().OpenSettingsPane();
                RebuildTrayMenu();
                return;
            }

            ShowManager(null);
        }

        private void LaunchOrActivateItem(BinItem item)
        {
            if (item == null)
                return;

            var liveWindows = _runningAppsManager?.GetRunningWindowsForItem(item);
            if (liveWindows != null && liveWindows.Count > 0)
            {
                Win32Interop.ActivateAndRestoreWindow(liveWindows[0].Hwnd);
            }
            else
            {
                LauncherService.LaunchItem(item);
            }
        }

        private void SwitchActiveProfile(string profileIdOrAll)
        {
            if (_configService.ApplyProfile(profileIdOrAll))
            {
                _analyticsService?.TrackFeature("profiles");
                _popupWindow?.HidePopup();
                _peekWindow?.HidePeek();
                _taskbarManager?.SyncAllBins();
                _runningAppsManager?.SyncRunningWindows();
                _indicatorOverlayManager?.SyncIndicators();
                _mainWindow?.RefreshFullUi();
                RebuildTrayMenu();
            }
        }

        private BinGroup FindBin(string id)
        {
            return _configService.Current?.Bins?.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        private void ExitCleanly()
        {
            if (_isShuttingDown)
                return;
            _isShuttingDown = true;

            try { _memoryTrimTimer?.Stop(); } catch { }
            try { _ipcCts?.Cancel(); } catch { }

            if (_trayMenuWindow != null)
            {
                _trayMenuWindow.CloseAll();
                _trayMenuWindow = null;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            _trayDrawingIcon?.Dispose();

            _updateCheckService?.Dispose();
            _analyticsService?.Dispose();
            _shelfTriggerManager?.Dispose();
            _stashWidgetWindow?.Cleanup();
            _stashWidgetWindow?.Close();
            _stashFlyoutWindow?.Close();
            _stashService?.Dispose();
            _hotkeyManager?.Dispose();
            _indicatorOverlayManager?.Dispose();
            _runningAppsManager?.Dispose();
            _taskbarManager?.Dispose();
            _iconService?.Dispose();

            if (_peekWindow != null)
            {
                _peekWindow.Close();
            }

            if (_shelfWindow != null)
            {
                _shelfWindow.CloseEntireCascade();
            }

            if (_omniSearchWindow != null)
            {
                _omniSearchWindow.Close();
            }

            if (_popupWindow != null)
            {
                _popupWindow.Close();
            }

            if (_mainWindow != null)
            {
                _mainWindow.AllowRealClose = true;
                _mainWindow.Close();
            }

            Shutdown();
        }
    }
}
