using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using WinBins.Interop;
using WinBins.Models;
using WinBins.Services;

namespace WinBins.Views
{
    public class MainWindow : Window
    {
        private const string ManagerItemDragFormat = "WinBins.ManagerItemDrag";
        private const string ManagerBinDragFormat = "WinBins.ManagerBinDrag";

        private readonly ConfigService _configService;
        private readonly IconService _iconService;
        private readonly TaskbarBinHostManager _taskbarManager;
        private readonly BinPopupWindow _popupWindow;
        private readonly RunningAppsTaskbarManager _runningAppsManager;
        private readonly GlobalHotkeyManager _hotkeyManager;
        private readonly Action _onOpenSearch;
        private readonly Action _themeChangedHandler;
        private readonly Action _languageChangedHandler;
        private bool _isClosed;

        private enum WorkspacePane
        {
            Bin,
            Shelf,
            Donate,
            Settings,
            WhatsNew,
            About
        }

        private BinGroup _selectedBin;
        private WorkspacePane _activePane = WorkspacePane.Bin;
        private bool _flyoutOptionsExpanded;
        private bool _updatingUi;
        private string _editingItemId;
        private bool _isRecordingHotkey;
        private bool _isRecordingGlobalSearchHotkey;
        private bool _isRecordingShelfHotkey;
        private readonly Action _onShelfConfigChanged;
        private readonly Action _onStashConfigChanged;

        // Sidebar controls
        private StackPanel _binsListPanel;
        private Border _shelfNavRow;
        private Border _shelfNavPill;
        private Border _donateNavRow;
        private Border _donateNavPill;
        private Border _settingsNavRow;
        private Border _settingsNavPill;
        private Border _whatsNewNavRow;
        private Border _whatsNewNavPill;
        private Border _aboutNavRow;
        private Border _aboutNavPill;

        // Right sheet views
        private Grid _binWorkspaceView;
        private ScrollViewer _shelfView;
        private StackPanel _shelfBinsListPanel;
        private ScrollViewer _donateView;
        private ScrollViewer _settingsView;
        private ScrollViewer _whatsNewView;
        private ScrollViewer _aboutView;
        private Border _emptyBinsView;
        private Border _dropHighlightOverlay;

        // Bin Header & Toolbar controls
        private Image _headerBinIcon;
        private TextBox _binNameBox;
        private TextBlock _binMetaSubtitle;
        private Button _addToTaskbarBtn;
        private Button _pinGuideBtn;
        private Button _addItemsBtn;
        private TaskbarPinGuideDialog _activePinGuideDialog;
        private Border _gridSegmentBtn;
        private TextBlock _gridSegmentText;
        private Border _customSegmentBtn;
        private TextBlock _customSegmentText;
        private Button _changeCustomIconBtn;

        private Border _grid3x3SegmentBtn;
        private TextBlock _grid3x3SegmentText;
        private Border _fannedSegmentBtn;
        private TextBlock _fannedSegmentText;
        private Border _badgeSegmentBtn;
        private TextBlock _badgeSegmentText;
        private StackPanel _badgeTextRowWrapper;
        private TextBox _badgeTextBox;
        private CheckBox _showNotificationBadgesToggle;
        private CheckBox _liveRecentToggle;
        private TextBox _liveFilterTextBox;

        // Floating Flyout Options Right Sidebar controls
        private Grid _flyoutDrawerOverlay;
        private Border _flyoutOptionsCard;
        private TranslateTransform _flyoutDrawerTranslate;
        private TextBlock _flyoutDrawerSubtitle;
        private StackPanel _customIconRowWrapper;
        private Image _customIconPreviewImg;
        private TextBlock _columnsValueText;
        private TextBlock _rowsValueText;
        private Border _densityCompactBtn;
        private TextBlock _densityCompactText;
        private Border _densityNormalBtn;
        private TextBlock _densityNormalText;
        private Border _densitySpaciousBtn;
        private TextBlock _densitySpaciousText;
        private TextBlock _paddingValueText;
        private Image _flyoutIconPreviewImg;
        private TextBlock _flyoutIconPlaceholderGlyph;
        private TextBlock _flyoutIconBtnLabel;
        private Button _clearFlyoutIconBtn;
        private CheckBox _showTitleToggle;
        private CheckBox _showLaunchAllToggle;
        private CheckBox _showAddToggle;
        private CheckBox _showEditToggle;
        private CheckBox _showItemLabelsToggle;
        private CheckBox _hideRunningAppsBinToggle;
        private StackPanel _mosaicBackplateRowWrapper;
        private CheckBox _mosaicBackplateToggle;
        private readonly List<Tuple<string, Border, TextBlock>> _accentSwatchItems = new List<Tuple<string, Border, TextBlock>>();
        private Button _hotkeyRecordBtn;
        private TextBlock _hotkeyRecordLabel;
        private Button _clearHotkeyBtn;
        private Border _sectionTabsBtn;
        private TextBlock _sectionTabsText;
        private Border _sectionHeadersBtn;
        private TextBlock _sectionHeadersText;
        private CheckBox _floatOpenAppsToggle;
        private Button _liveFolderBtn;
        private TextBlock _liveFolderBtnLabel;
        private Button _clearLiveFolderBtn;
        private StackPanel _liveFolderDetailsWrapper;
        private Border _liveSortNewestBtn;
        private TextBlock _liveSortNewestText;
        private Border _liveSortNameBtn;
        private TextBlock _liveSortNameText;
        private Border _liveSortTypeBtn;
        private TextBlock _liveSortTypeText;
        private TextBlock _liveMaxItemsValueText;

        // Items list
        private StackPanel _itemsListPanel;

        // Global Settings page controls
        private ComboBox _languageCombo;
        private Border _themeDarkBtn;
        private TextBlock _themeDarkText;
        private Border _themeLightBtn;
        private TextBlock _themeLightText;
        private Border _themeSystemBtn;
        private TextBlock _themeSystemText;
        private Border _backdropAcrylicBtn;
        private TextBlock _backdropAcrylicText;
        private Border _backdropMicaBtn;
        private TextBlock _backdropMicaText;
        private Border _backdropSolidBtn;
        private TextBlock _backdropSolidText;
        private Border _opacityCard;
        private Slider _opacitySlider;
        private TextBlock _opacityValueText;
        private readonly List<Tuple<int, Border, TextBlock>> _tileIconSizeButtons = new List<Tuple<int, Border, TextBlock>>();
        private CheckBox _explorerContextMenuToggle;
        private Border _peekStyleCard;
        private Border _peekListBtn;
        private TextBlock _peekListText;
        private Border _peekCardsBtn;
        private TextBlock _peekCardsText;
        private Border _peekSplitBtn;
        private TextBlock _peekSplitText;
        private Border _hoverDelayCard;
        private Slider _hoverDelaySlider;
        private TextBlock _hoverDelayValueText;
        private WrapPanel _profilesWrapPanel;
        private Border _hoverActionOffBtn;
        private TextBlock _hoverActionOffText;
        private Border _hoverActionPeekBtn;
        private TextBlock _hoverActionPeekText;
        private Border _hoverActionFlyoutBtn;
        private TextBlock _hoverActionFlyoutText;
        private Button _globalSearchHotkeyBtn;
        private TextBlock _globalSearchHotkeyLabel;
        private Button _clearGlobalSearchHotkeyBtn;
        private CheckBox _closeOnLaunchToggle;
        private CheckBox _showFlyoutAnchorPillToggle;
        private CheckBox _hideRunningAppsGlobalToggle;
        private CheckBox _minimizeToTrayToggle;
        private CheckBox _startupToggle;
        private CheckBox _showPinGuideToggle;
        private CheckBox _sendDiagnosticsToggle;
        private CheckBox _addToShelfToggle;
        private CheckBox _shelfShowAtRootToggle;
        private CheckBox _shelfEnabledToggle;
        private CheckBox _stashEnabledToggle;
        private Border _stashPlacementCard;
        private ComboBox _stashPlacementCombo;
        private Border _stashClearOnDragCard;
        private CheckBox _stashClearOnDragToggle;
        private StackPanel _shelfConfigContainer;
        private ComboBox _shelfMouseCombo;
        private CheckBox _shelfCtrlCheck;
        private CheckBox _shelfAltCheck;
        private CheckBox _shelfShiftCheck;
        private Button _shelfHotkeyBtn;
        private TextBlock _shelfHotkeyLabel;
        private Button _clearShelfHotkeyBtn;
        private CheckBox _shelfCloseOnLaunchToggle;
        private CheckBox _shelfCloseOnClickOutsideToggle;
        private ComboBox _shelfBottomColsCombo;
        private ComboBox _shelfBottomRowsCombo;
        private ComboBox _shelfMenuMaxWidthCombo;
        private ComboBox _shelfBottomIconSizeCombo;
        private ComboBox _shelfBottomDensityCombo;
        private CheckBox _shelfBottomLabelsToggle;
        private TextBlock _syncFolderStatusText;
        private Button _resetSyncFolderBtn;
        private TextBlock _aboutDataFolderPathText;

        // Update available banner
        private readonly UpdateCheckService _updateCheckService;
        private readonly Action _onRequestAppExit;
        private Border _updateBanner;
        private TextBlock _updateBannerText;
        private Button _updateBannerPrimaryBtn;
        private UpdateCheckResult _availableUpdate;
        private bool _updateBannerDismissed;
        private bool _hasAppliedSavedPlacement;
        private bool _pendingRestoreMaximized;
        private bool _wasMaximizedBeforeMinimize;
        private bool _windowPlacementDirty;

        public bool AllowRealClose { get; set; }

        public MainWindow(
            ConfigService configService,
            IconService iconService,
            TaskbarBinHostManager taskbarManager,
            BinPopupWindow popupWindow,
            RunningAppsTaskbarManager runningAppsManager = null,
            GlobalHotkeyManager hotkeyManager = null,
            Action onOpenSearch = null,
            UpdateCheckService updateCheckService = null,
            Action onShelfConfigChanged = null,
            Action onStashConfigChanged = null,
            Action onRequestAppExit = null)
        {
            _configService = configService;
            _iconService = iconService;
            _taskbarManager = taskbarManager;
            _popupWindow = popupWindow;
            _runningAppsManager = runningAppsManager;
            FluentTheme.ApplyGlobalResources(Resources);
            _hotkeyManager = hotkeyManager;
            _onOpenSearch = onOpenSearch;
            _updateCheckService = updateCheckService;
            _onShelfConfigChanged = onShelfConfigChanged;
            _onStashConfigChanged = onStashConfigChanged;
            _onRequestAppExit = onRequestAppExit;

            Title = "Bins";
            Icon = IconService.GetAppIconBitmapSource();

            Width = 880;
            Height = 640;
            MinWidth = 720;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = FluentTheme.ShellBg;
            Foreground = FluentTheme.TextPrimary;
            FontFamily = FluentTheme.BodyFont;
            AllowDrop = true;

            ApplySavedWindowPlacement();

            SourceInitialized += (_, __) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Win32Interop.ApplyWindows11WindowStyling(
                    hwnd,
                    useMica: false,
                    captionColorRef: FluentTheme.ActiveCaptionColorRef,
                    forceDarkMode: !FluentTheme.IsLightThemeActive);

                if (_pendingRestoreMaximized)
                {
                    _pendingRestoreMaximized = false;
                    WindowState = WindowState.Maximized;
                }
                _hasAppliedSavedPlacement = true;
            };

            _themeChangedHandler = () =>
            {
                if (_isClosed)
                    return;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isClosed)
                        return;

                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        Win32Interop.ApplyWindows11WindowStyling(
                            hwnd,
                            useMica: false,
                            captionColorRef: FluentTheme.ActiveCaptionColorRef,
                            forceDarkMode: !FluentTheme.IsLightThemeActive);
                    }
                    RefreshFullUi();
                }));
            };
            FluentTheme.ThemeChanged += _themeChangedHandler;

            _languageChangedHandler = () =>
            {
                if (_isClosed)
                    return;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isClosed)
                        return;

                    BuildLayout();
                    RefreshFullUi();
                }));
            };
            LocalizationService.LanguageChanged += _languageChangedHandler;

            BuildLayout();

            _selectedBin = _configService.Current?.Bins?.FirstOrDefault();
            RefreshFullUi();

            DragOver += MainWindow_DragOver;
            DragLeave += (_, __) => _dropHighlightOverlay.Visibility = Visibility.Collapsed;
            Drop += MainWindow_Drop;
            LocationChanged += (_, __) => CaptureWindowPlacementToConfig(persistNow: false);
            SizeChanged += (_, __) => CaptureWindowPlacementToConfig(persistNow: false);
            StateChanged += (_, __) =>
            {
                if (WindowState == WindowState.Maximized)
                    _wasMaximizedBeforeMinimize = true;
                else if (WindowState == WindowState.Normal)
                    _wasMaximizedBeforeMinimize = false;

                CaptureWindowPlacementToConfig(persistNow: false);
            };
            Closing += MainWindow_Closing;
            Closed += MainWindow_Closed;
            PreviewKeyDown += MainWindow_PreviewKeyDown;
        }

        private void SyncAllHotkeys()
        {
            _hotkeyManager?.SyncHotkeys(
                _configService.Current?.Bins,
                _configService.Current?.GlobalSearchHotkey,
                _configService.Current?.ShelfHotkey);
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_isRecordingShelfHotkey && _configService.Current != null)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape)
                {
                    _isRecordingShelfHotkey = false;
                    RefreshFullUi();
                    e.Handled = true;
                    return;
                }

                if ((key == Key.Back || key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None)
                {
                    _isRecordingShelfHotkey = false;
                    _configService.Current.ShelfHotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    _onShelfConfigChanged?.Invoke();
                    RefreshFullUi();
                    e.Handled = true;
                    return;
                }

                string formatted = GlobalHotkeyManager.FormatHotkey(Keyboard.Modifiers, key);
                if (!string.IsNullOrEmpty(formatted))
                {
                    _isRecordingShelfHotkey = false;
                    _configService.Current.ShelfHotkey = formatted;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    _onShelfConfigChanged?.Invoke();
                    RefreshFullUi();
                }
                e.Handled = true;
                return;
            }

            if (_isRecordingGlobalSearchHotkey && _configService.Current != null)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape)
                {
                    _isRecordingGlobalSearchHotkey = false;
                    RefreshFullUi();
                    e.Handled = true;
                    return;
                }

                if ((key == Key.Back || key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None)
                {
                    _isRecordingGlobalSearchHotkey = false;
                    _configService.Current.GlobalSearchHotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RefreshFullUi();
                    e.Handled = true;
                    return;
                }

                string formatted = GlobalHotkeyManager.FormatHotkey(Keyboard.Modifiers, key);
                if (!string.IsNullOrEmpty(formatted))
                {
                    _isRecordingGlobalSearchHotkey = false;
                    _configService.Current.GlobalSearchHotkey = formatted;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RefreshFullUi();
                }
                e.Handled = true;
                return;
            }

            if (_isRecordingHotkey && _selectedBin != null)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape)
                {
                    _isRecordingHotkey = false;
                    RebuildRightPane();
                    e.Handled = true;
                    return;
                }

                if ((key == Key.Back || key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None)
                {
                    _isRecordingHotkey = false;
                    _selectedBin.Hotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RebuildRightPane();
                    e.Handled = true;
                    return;
                }

                string formatted = GlobalHotkeyManager.FormatHotkey(Keyboard.Modifiers, key);
                if (!string.IsNullOrEmpty(formatted))
                {
                    _isRecordingHotkey = false;
                    _selectedBin.Hotkey = formatted;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RebuildRightPane();
                }
                e.Handled = true;
                return;
            }

            if (Keyboard.Modifiers == ModifierKeys.Control &&
                (e.Key == Key.K || e.Key == Key.F) &&
                !(Keyboard.FocusedElement is TextBox))
            {
                _onOpenSearch?.Invoke();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape && _flyoutOptionsExpanded && string.IsNullOrEmpty(_editingItemId))
            {
                SetFlyoutOptionsOpen(false);
                e.Handled = true;
            }
        }

        public void SelectAndFocusBin(BinGroup bin)
        {
            if (bin != null)
            {
                _selectedBin = bin;
                _activePane = WorkspacePane.Bin;
                _flyoutOptionsExpanded = false;
            }
            RefreshFullUi();
            ShowAndActivateWindow();
        }

        public void OpenBinWithFlyoutOptions(BinGroup bin)
        {
            if (bin != null)
            {
                _selectedBin = bin;
                _activePane = WorkspacePane.Bin;
            }
            _flyoutOptionsExpanded = true;
            RefreshFullUi();
            ShowAndActivateWindow();
        }

        public void OpenBinAndPromptAddItem(BinGroup bin)
        {
            if (bin != null)
            {
                _selectedBin = bin;
                _activePane = WorkspacePane.Bin;
            }
            _flyoutOptionsExpanded = false;
            RefreshFullUi();
            ShowAndActivateWindow();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_addItemsBtn != null && _selectedBin != null)
                {
                    AddMenuButton_Click(_addItemsBtn, null);
                }
            }), DispatcherPriority.Loaded);
        }

        public void OpenSettingsPane()
        {
            _flyoutOptionsExpanded = false;
            _activePane = WorkspacePane.Settings;
            RefreshFullUi();
            ShowAndActivateWindow();
        }

        public void CreateAndFocusNewBin()
        {
            _flyoutOptionsExpanded = false;
            ShowAndActivateWindow();
            CreateNewBin_Click(null, null);
        }

        private void ShowAndActivateWindow()
        {
            if (!IsVisible)
            {
                Show();
            }
            if (WindowState == WindowState.Minimized)
            {
                WindowState = _wasMaximizedBeforeMinimize ? WindowState.Maximized : WindowState.Normal;
            }
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                Win32Interop.SetForegroundWindow(hwnd);
            }
            Activate();
        }

        public void RefreshFullUi()
        {
            _updatingUi = true;
            try
            {
                var bins = _configService.Current?.Bins ?? new List<BinGroup>();
                if (_selectedBin != null && !bins.Contains(_selectedBin))
                {
                    _selectedBin = bins.FirstOrDefault(b => string.Equals(b.Id, _selectedBin.Id, StringComparison.OrdinalIgnoreCase))
                                   ?? bins.FirstOrDefault();
                }
                else if (_selectedBin == null && bins.Count > 0)
                {
                    _selectedBin = bins[0];
                }

                RebuildSidebar();
                RebuildRightPane();

                if (_configService.Current != null)
                {
                    BinThemeMode theme = _configService.Current.ThemeMode;
                    if (_themeDarkBtn != null) ApplySegmentVisual(_themeDarkBtn, _themeDarkText, theme == BinThemeMode.Dark);
                    if (_themeLightBtn != null) ApplySegmentVisual(_themeLightBtn, _themeLightText, theme == BinThemeMode.Light);
                    if (_themeSystemBtn != null) ApplySegmentVisual(_themeSystemBtn, _themeSystemText, theme == BinThemeMode.System);

                    if (_languageCombo != null)
                    {
                        string langCode = string.IsNullOrWhiteSpace(_configService.Current.LanguageCode)
                            ? "en"
                            : _configService.Current.LanguageCode.Trim();
                        int matchIdx = 0;
                        for (int i = 0; i < LocalizationService.SupportedLanguages.Count; i++)
                        {
                            if (string.Equals(LocalizationService.SupportedLanguages[i].Code, langCode, StringComparison.OrdinalIgnoreCase))
                            {
                                matchIdx = i;
                                break;
                            }
                        }
                        _languageCombo.SelectedIndex = matchIdx;
                    }

                    BinBackdropStyle backdrop = _configService.Current.FlyoutBackdrop;
                    if (_backdropAcrylicBtn != null) ApplySegmentVisual(_backdropAcrylicBtn, _backdropAcrylicText, backdrop == BinBackdropStyle.Acrylic);
                    if (_backdropMicaBtn != null) ApplySegmentVisual(_backdropMicaBtn, _backdropMicaText, backdrop == BinBackdropStyle.Mica);
                    if (_backdropSolidBtn != null) ApplySegmentVisual(_backdropSolidBtn, _backdropSolidText, backdrop == BinBackdropStyle.Solid);
                    if (_opacitySlider != null)
                    {
                        _opacitySlider.Value = _configService.Current.FlyoutOpacityPercent;
                        _opacitySlider.IsEnabled = backdrop != BinBackdropStyle.Mica;
                    }
                    if (_opacityCard != null)
                    {
                        _opacityCard.IsEnabled = backdrop != BinBackdropStyle.Mica;
                        _opacityCard.Opacity = backdrop != BinBackdropStyle.Mica ? 1.0 : 0.45;
                    }
                    if (_opacityValueText != null)
                    {
                        _opacityValueText.Text = backdrop == BinBackdropStyle.Mica
                            ? "Auto"
                            : $"{_configService.Current.FlyoutOpacityPercent}%";
                    }
                    foreach (var szTuple in _tileIconSizeButtons)
                    {
                        ApplySegmentVisual(szTuple.Item2, szTuple.Item3, _configService.Current.TileIconSize == szTuple.Item1);
                    }
                    if (_explorerContextMenuToggle != null)
                        _explorerContextMenuToggle.IsChecked = _configService.Current.ExplorerContextMenuEnabled;
                    RebuildProfilesPanel();
                    SyncHoverActionSegmentVisuals();
                    SyncPeekStyleSegmentVisuals();
                    if (_hoverDelaySlider != null)
                        _hoverDelaySlider.Value = Math.Max(100, Math.Min(800, _configService.Current.HoverOpenDelayMs));
                    if (_hoverDelayValueText != null)
                        _hoverDelayValueText.Text = $"{Math.Max(100, Math.Min(800, _configService.Current.HoverOpenDelayMs))} ms";
                    if (_stashEnabledToggle != null)
                        _stashEnabledToggle.IsChecked = _configService.Current.StashEnabled;
                    if (_stashPlacementCombo != null)
                        _stashPlacementCombo.SelectedIndex = Math.Max(0, Math.Min(1, (int)_configService.Current.StashPlacement));
                    if (_stashClearOnDragToggle != null)
                        _stashClearOnDragToggle.IsChecked = _configService.Current.StashClearOnDragOut;
                    UpdateStashDependentControlsEnabled(_configService.Current.StashEnabled);

                    if (_globalSearchHotkeyLabel != null && _globalSearchHotkeyBtn != null && _clearGlobalSearchHotkeyBtn != null)
                    {
                        bool hasGlobalHk = !string.IsNullOrWhiteSpace(_configService.Current.GlobalSearchHotkey);
                        if (_isRecordingGlobalSearchHotkey)
                        {
                            _globalSearchHotkeyLabel.Text = L.T("common.pressKeys");
                            _globalSearchHotkeyLabel.Foreground = FluentTheme.AccentBrush;
                            _globalSearchHotkeyBtn.BorderBrush = FluentTheme.AccentBrush;
                        }
                        else
                        {
                            _globalSearchHotkeyLabel.Text = hasGlobalHk ? _configService.Current.GlobalSearchHotkey : L.T("shelf.trigger.hotkey.set");
                            _globalSearchHotkeyLabel.Foreground = hasGlobalHk ? FluentTheme.TextPrimary : FluentTheme.TextSecondary;
                            _globalSearchHotkeyBtn.BorderBrush = FluentTheme.SurfaceStroke;
                        }
                        _clearGlobalSearchHotkeyBtn.Visibility = hasGlobalHk && !_isRecordingGlobalSearchHotkey ? Visibility.Visible : Visibility.Collapsed;
                    }

                    _closeOnLaunchToggle.IsChecked = _configService.Current.ClosePopupOnLaunch;
                    if (_showFlyoutAnchorPillToggle != null)
                        _showFlyoutAnchorPillToggle.IsChecked = _configService.Current.ShowFlyoutAnchorPill;
                    if (_hideRunningAppsGlobalToggle != null)
                    {
                        _hideRunningAppsGlobalToggle.IsChecked = _configService.Current.HideRunningAppsOnTaskbar;
                    }
                    _minimizeToTrayToggle.IsChecked = _configService.Current.MinimizeToTrayOnClose;
                    _startupToggle.IsChecked = _configService.Current.LaunchAtStartup;
                    if (_showPinGuideToggle != null)
                    {
                        _showPinGuideToggle.IsChecked = !_configService.Current.HidePinToTaskbarPrompt;
                    }

                    if (_shelfEnabledToggle != null)
                    {
                        bool shelfOn = _configService.Current.ShelfEnabled;
                        _shelfEnabledToggle.IsChecked = shelfOn;
                        if (_shelfConfigContainer != null)
                        {
                            _shelfConfigContainer.IsEnabled = shelfOn;
                            _shelfConfigContainer.Opacity = shelfOn ? 1.0 : 0.45;
                        }
                    }
                    if (_shelfMouseCombo != null)
                    {
                        _shelfMouseCombo.SelectedIndex = (int)_configService.Current.ShelfMouseButton;
                    }
                    if (_shelfCtrlCheck != null)
                        _shelfCtrlCheck.IsChecked = _configService.Current.ShelfMouseRequireCtrl;
                    if (_shelfAltCheck != null)
                        _shelfAltCheck.IsChecked = _configService.Current.ShelfMouseRequireAlt;
                    if (_shelfShiftCheck != null)
                        _shelfShiftCheck.IsChecked = _configService.Current.ShelfMouseRequireShift;
                    if (_shelfCloseOnLaunchToggle != null)
                        _shelfCloseOnLaunchToggle.IsChecked = _configService.Current.ShelfCloseOnLaunch;
                    if (_shelfCloseOnClickOutsideToggle != null)
                        _shelfCloseOnClickOutsideToggle.IsChecked = _configService.Current.ShelfCloseOnClickOutside;
                    if (_shelfBottomColsCombo != null)
                        _shelfBottomColsCombo.SelectedIndex = Math.Max(0, Math.Min(6, _configService.Current.ShelfBottomColumns - 2));
                    if (_shelfBottomRowsCombo != null)
                        _shelfBottomRowsCombo.SelectedIndex = Math.Max(0, Math.Min(5, _configService.Current.ShelfBottomMaxRows - 1));
                    if (_shelfBottomIconSizeCombo != null)
                    {
                        int sz = _configService.Current.ShelfBottomIconSize;
                        _shelfBottomIconSizeCombo.SelectedIndex = sz <= 16 ? 0 : sz <= 20 ? 1 : sz <= 24 ? 2 : 3;
                    }
                    if (_shelfBottomDensityCombo != null)
                        _shelfBottomDensityCombo.SelectedIndex = (int)_configService.Current.ShelfBottomDensity;
                    if (_shelfBottomLabelsToggle != null)
                        _shelfBottomLabelsToggle.IsChecked = _configService.Current.ShelfBottomShowLabels;
                    if (_shelfMenuMaxWidthCombo != null)
                    {
                        int mw = _configService.Current.ShelfMenuMaxWidth;
                        _shelfMenuMaxWidthCombo.SelectedIndex = mw <= 340 ? 0 : mw <= 440 ? 1 : mw <= 560 ? 2 : 3;
                    }

                    if (_shelfHotkeyLabel != null && _shelfHotkeyBtn != null && _clearShelfHotkeyBtn != null)
                    {
                        bool hasShelfHk = !string.IsNullOrWhiteSpace(_configService.Current.ShelfHotkey);
                        if (_isRecordingShelfHotkey)
                        {
                            _shelfHotkeyLabel.Text = L.T("common.pressKeys");
                            _shelfHotkeyLabel.Foreground = FluentTheme.AccentBrush;
                            _shelfHotkeyBtn.BorderBrush = FluentTheme.AccentBrush;
                        }
                        else
                        {
                            _shelfHotkeyLabel.Text = hasShelfHk ? _configService.Current.ShelfHotkey : L.T("shelf.trigger.hotkey.set");
                            _shelfHotkeyLabel.Foreground = hasShelfHk ? FluentTheme.TextPrimary : FluentTheme.TextSecondary;
                            _shelfHotkeyBtn.BorderBrush = FluentTheme.SurfaceStroke;
                        }
                        _clearShelfHotkeyBtn.Visibility = hasShelfHk && !_isRecordingShelfHotkey ? Visibility.Visible : Visibility.Collapsed;
                    }
                    if (_sendDiagnosticsToggle != null)
                    {
                        _sendDiagnosticsToggle.IsChecked = _configService.Current.SendDiagnosticsAndUsage;
                    }

                    if (_syncFolderStatusText != null)
                    {
                        _syncFolderStatusText.Text = _configService.IsUsingCustomSyncFolder
                            ? $"Synced via: {_configService.AppDataFolder}"
                            : $"Local storage: {_configService.AppDataFolder}";
                    }
                    if (_resetSyncFolderBtn != null)
                    {
                        _resetSyncFolderBtn.Visibility = _configService.IsUsingCustomSyncFolder
                            ? Visibility.Visible
                            : Visibility.Collapsed;
                    }
                    if (_aboutDataFolderPathText != null)
                    {
                        _aboutDataFolderPathText.Text = _configService.AppDataFolder;
                    }
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void BuildLayout()
        {
            var rootGrid = new Grid { Background = FluentTheme.ShellBg };
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ================= LEFT NAVIGATION PANE =================
            var navGrid = new Grid { Margin = new Thickness(10, 12, 8, 10) };
            navGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            navGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            navGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var navHeader = new DockPanel { Margin = new Thickness(10, 2, 2, 8) };
            var navHeaderActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var searchAllBtn = FluentTheme.CreateIconButton("\uE721", L.T("nav.searchAllTooltip"), size: 28, iconSize: 12);
            searchAllBtn.Margin = new Thickness(0, 0, 2, 0);
            searchAllBtn.Click += (_, __) => _onOpenSearch?.Invoke();
            navHeaderActions.Children.Add(searchAllBtn);

            var newBinIconBtn = FluentTheme.CreateButton(L.T("common.new"), isSubtle: true, padding: new Thickness(8, 4, 9, 4), iconGlyph: "\uE710");
            newBinIconBtn.ToolTip = L.T("nav.newBinTooltip");
            newBinIconBtn.Click += CreateNewBin_Click;
            newBinIconBtn.MouseRightButtonUp += (s, e) =>
            {
                OpenNewBinPresetMenu(newBinIconBtn);
                e.Handled = true;
            };
            navHeaderActions.Children.Add(newBinIconBtn);

            DockPanel.SetDock(navHeaderActions, Dock.Right);
            navHeader.Children.Add(navHeaderActions);

            navHeader.Children.Add(new TextBlock
            {
                Text = L.T("nav.bins"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(navHeader, 0);
            navGrid.Children.Add(navHeader);

            var binsScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _binsListPanel = new StackPanel();
            binsScroll.Content = _binsListPanel;
            Grid.SetRow(binsScroll, 1);
            navGrid.Children.Add(binsScroll);

            var navFooter = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            navFooter.Children.Add(new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush,
                Margin = new Thickness(8, 0, 8, 6)
            });

            _shelfNavRow = CreateFooterNavRow(
                "\uE8A9",
                FluentTheme.AccentBrush,
                L.T("nav.shelf"),
                WorkspacePane.Shelf,
                out _shelfNavPill);
            navFooter.Children.Add(_shelfNavRow);

            _donateNavRow = CreateFooterNavRow(
                "\uEB51",
                FluentTheme.DangerBrush,
                "Donate",
                WorkspacePane.Donate,
                out _donateNavPill);
            _donateNavRow.Visibility = Visibility.Collapsed;
            navFooter.Children.Add(_donateNavRow);

            _settingsNavRow = CreateFooterNavRow(
                "\uE713",
                FluentTheme.TextSecondary,
                L.T("nav.settings"),
                WorkspacePane.Settings,
                out _settingsNavPill);
            navFooter.Children.Add(_settingsNavRow);

            _whatsNewNavRow = CreateFooterNavRow(
                "\uE789",
                FluentTheme.TextSecondary,
                L.T("nav.whatsNew"),
                WorkspacePane.WhatsNew,
                out _whatsNewNavPill);
            navFooter.Children.Add(_whatsNewNavRow);

            _aboutNavRow = CreateFooterNavRow(
                "\uE946",
                FluentTheme.TextSecondary,
                L.T("nav.about"),
                WorkspacePane.About,
                out _aboutNavPill);
            navFooter.Children.Add(_aboutNavRow);

            Grid.SetRow(navFooter, 2);
            navGrid.Children.Add(navFooter);

            Grid.SetColumn(navGrid, 0);
            rootGrid.Children.Add(navGrid);

            // ================= RIGHT WINUI 3 CONTENT SHEET =================
            var contentSheet = new Border
            {
                Background = FluentTheme.LayerBg,
                BorderBrush = FluentTheme.DividerBrush,
                BorderThickness = new Thickness(1, 1, 0, 0),
                CornerRadius = new CornerRadius(8, 0, 0, 0),
                Margin = new Thickness(0, 6, 0, 0)
            };

            var sheetHost = new Grid();

            _emptyBinsView = BuildEmptyBinsView();
            sheetHost.Children.Add(_emptyBinsView);

            _binWorkspaceView = BuildBinWorkspaceView();
            sheetHost.Children.Add(_binWorkspaceView);

            _flyoutDrawerOverlay = BuildFlyoutOptionsDrawerOverlay();
            sheetHost.Children.Add(_flyoutDrawerOverlay);

            _shelfView = BuildShelfView();
            sheetHost.Children.Add(_shelfView);

            _donateView = BuildDonateView();
            sheetHost.Children.Add(_donateView);

            _settingsView = BuildSettingsView();
            sheetHost.Children.Add(_settingsView);

            _whatsNewView = BuildWhatsNewView();
            sheetHost.Children.Add(_whatsNewView);

            _aboutView = BuildAboutView();
            sheetHost.Children.Add(_aboutView);

            _dropHighlightOverlay = new Border
            {
                Background = FluentTheme.BrushFromHex("#D8202020"),
                BorderBrush = FluentTheme.AccentBrush,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(18),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            var dropStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dropStack.Children.Add(FluentTheme.CreateFluentIcon("\uE710", 24, FluentTheme.AccentBrush));
            dropStack.Children.Add(new TextBlock
            {
                Text = "Drop to add to Bin",
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                Margin = new Thickness(0, 8, 0, 0)
            });
            _dropHighlightOverlay.Child = dropStack;
            sheetHost.Children.Add(_dropHighlightOverlay);

            var contentStack = new Grid();
            contentStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            contentStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _updateBanner = BuildUpdateBanner();
            Grid.SetRow(_updateBanner, 0);
            contentStack.Children.Add(_updateBanner);

            Grid.SetRow(sheetHost, 1);
            contentStack.Children.Add(sheetHost);

            contentSheet.Child = contentStack;
            Grid.SetColumn(contentSheet, 1);
            rootGrid.Children.Add(contentSheet);

            Content = rootGrid;

            if (_updateCheckService?.LatestAvailableUpdate != null)
            {
                SetAvailableUpdate(_updateCheckService.LatestAvailableUpdate);
            }
        }

        private Border BuildUpdateBanner()
        {
            var banner = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.AccentBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 10, 14, 10),
                Visibility = Visibility.Collapsed
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = FluentTheme.CreateFluentIcon("\uE896", 15, FluentTheme.AccentBrush);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            _updateBannerText = new TextBlock
            {
                Text = L.T("update.availableShort"),
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_updateBannerText, 1);
            grid.Children.Add(_updateBannerText);

            _updateBannerPrimaryBtn = FluentTheme.CreateButton(L.T("update.updateNow"), isPrimary: true, padding: new Thickness(10, 4, 10, 4));
            _updateBannerPrimaryBtn.Margin = new Thickness(10, 0, 6, 0);
            _updateBannerPrimaryBtn.Click += (_, __) =>
            {
                if (_availableUpdate == null)
                    return;

                if (AutoUpdaterService.CanDirectUpdate(_availableUpdate))
                {
                    ShowUpdateDialog(_availableUpdate, autoStart: true);
                }
                else if (!string.IsNullOrWhiteSpace(_availableUpdate.ReleaseUrl))
                {
                    OpenExternalUrl(_availableUpdate.ReleaseUrl);
                }
            };
            Grid.SetColumn(_updateBannerPrimaryBtn, 2);
            grid.Children.Add(_updateBannerPrimaryBtn);

            var dismissBtn = FluentTheme.CreateButton(L.T("common.dismiss"), padding: new Thickness(8, 4, 8, 4));
            dismissBtn.Click += (_, __) =>
            {
                _updateBannerDismissed = true;
                if (_updateBanner != null)
                    _updateBanner.Visibility = Visibility.Collapsed;
            };
            Grid.SetColumn(dismissBtn, 3);
            grid.Children.Add(dismissBtn);

            banner.Child = grid;
            return banner;
        }

        public void SetAvailableUpdate(UpdateCheckResult update)
        {
            _availableUpdate = update;
            if (_updateBanner == null || _updateBannerText == null)
                return;

            if (update != null && update.IsUpdateAvailable && !_updateBannerDismissed)
            {
                _updateBannerText.Text = L.T("update.availableDetail", update.LatestVersion, update.CurrentVersion);
                if (_updateBannerPrimaryBtn != null)
                {
                    _updateBannerPrimaryBtn.Content = AutoUpdaterService.CanDirectUpdate(update)
                        ? L.T("update.updateNow")
                        : L.T("update.viewUpdate");
                }
                _updateBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _updateBanner.Visibility = Visibility.Collapsed;
            }
        }

        public void ShowUpdateDialog(UpdateCheckResult update = null, bool autoStart = false)
        {
            UpdateCheckResult target = update ?? _availableUpdate;
            if (target == null || !target.IsUpdateAvailable)
                return;

            var dlg = new UpdateProgressDialogWindow(
                this,
                target,
                _configService,
                _onRequestAppExit,
                autoStart: autoStart);
            dlg.ShowDialog();
        }

        private Border BuildEmptyBinsView()
        {
            var container = new Border { Visibility = Visibility.Collapsed };
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(new TextBlock
            {
                Text = "No Bins yet",
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = "Create a Bin to group apps, folders, and shortcuts on your taskbar.",
                FontSize = 13,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(0, 6, 0, 16),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            var btn = FluentTheme.CreateButton("Create Bin", isPrimary: true, iconGlyph: "\uE710");
            btn.HorizontalAlignment = HorizontalAlignment.Center;
            btn.Click += CreateNewBin_Click;
            stack.Children.Add(btn);

            container.Child = stack;
            return container;
        }

        private Grid BuildBinWorkspaceView()
        {
            var grid = new Grid { Margin = new Thickness(28, 24, 28, 20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Minimal Toolbar
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Scrollable Options + Items List

            // --- ROW 0: Minimal Page Header ---
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconTile = new Border
            {
                Width = 52,
                Height = 52,
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 14, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Taskbar icon preview — Click to test flyout"
            };
            _headerBinIcon = new Image { Width = 38, Height = 38 };
            RenderOptions.SetBitmapScalingMode(_headerBinIcon, BitmapScalingMode.HighQuality);
            iconTile.Child = _headerBinIcon;
            iconTile.MouseEnter += (_, __) => iconTile.Background = FluentTheme.CardHoverBg;
            iconTile.MouseLeave += (_, __) => iconTile.Background = FluentTheme.CardBg;
            iconTile.MouseLeftButtonUp += (_, __) => OpenPopupPreview();
            Grid.SetColumn(iconTile, 0);
            headerGrid.Children.Add(iconTile);

            var titleStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -2, 16, 0)
            };
            _binNameBox = FluentTheme.CreateInlineTitleTextBox("");
            _binNameBox.MaxWidth = 340;
            _binNameBox.HorizontalAlignment = HorizontalAlignment.Left;
            _binNameBox.TextChanged += BinNameBox_TextChanged;
            _binNameBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Escape)
                {
                    Keyboard.ClearFocus();
                    e.Handled = true;
                }
            };
            titleStack.Children.Add(_binNameBox);

            _binMetaSubtitle = new TextBlock
            {
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(7, 1, 0, 0)
            };
            titleStack.Children.Add(_binMetaSubtitle);
            Grid.SetColumn(titleStack, 1);
            headerGrid.Children.Add(titleStack);

            var actionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _addToTaskbarBtn = FluentTheme.CreateButton(
                L.T("bin.addToTaskbar"),
                isPrimary: true,
                padding: new Thickness(13, 7, 14, 7),
                iconGlyph: "\uE718");
            _addToTaskbarBtn.Margin = new Thickness(0, 0, 8, 0);
            _addToTaskbarBtn.ToolTip = "Place this Bin on your Windows 11 Taskbar";
            _addToTaskbarBtn.Click += AddToTaskbar_Click;
            actionRow.Children.Add(_addToTaskbarBtn);

            _pinGuideBtn = FluentTheme.CreateButton(
                L.T("bin.howToPin"),
                padding: new Thickness(11, 7, 12, 7),
                iconGlyph: "\uE718");
            _pinGuideBtn.Margin = new Thickness(0, 0, 8, 0);
            _pinGuideBtn.ToolTip = L.T("bin.howToPinTooltip");
            _pinGuideBtn.Click += (_, __) => ShowTaskbarPinGuide(_selectedBin, forceShow: true);
            actionRow.Children.Add(_pinGuideBtn);

            var previewBtn = FluentTheme.CreateButton(L.T("common.preview"), padding: new Thickness(12, 7, 12, 7));
            previewBtn.ToolTip = "Open this Bin's flyout popup";
            previewBtn.Click += (_, __) => OpenPopupPreview();
            actionRow.Children.Add(previewBtn);

            var moreBtn = FluentTheme.CreateIconButton("\uE712", "More options", size: 32, iconSize: 14);
            moreBtn.Margin = new Thickness(4, 0, 0, 0);
            moreBtn.Click += BinMoreMenu_Click;
            actionRow.Children.Add(moreBtn);

            Grid.SetColumn(actionRow, 2);
            headerGrid.Children.Add(actionRow);

            Grid.SetRow(headerGrid, 0);
            grid.Children.Add(headerGrid);

            // --- ROW 1: Minimal Inline Toolbar ---
            var toolbarDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var rightControls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            // "Flyout options" button floating right next to "+ Add" with matching 32px height
            var flyoutExpanderContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            flyoutExpanderContent.Children.Add(new TextBlock
            {
                Text = "\uE713",
                FontFamily = FluentTheme.IconFont,
                FontSize = 12.5,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            });
            flyoutExpanderContent.Children.Add(new TextBlock
            {
                Text = L.T("bin.flyoutOptions"),
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            var flyoutExpanderBtn = FluentTheme.CreateButton("", padding: new Thickness(12, 0, 13, 0));
            flyoutExpanderBtn.Height = 32;
            flyoutExpanderBtn.Content = flyoutExpanderContent;
            flyoutExpanderBtn.ToolTip = "Open floating sidebar to customize taskbar icon, flyout layout, and header controls";
            flyoutExpanderBtn.Click += (_, __) => SetFlyoutOptionsOpen(!_flyoutOptionsExpanded);
            rightControls.Children.Add(flyoutExpanderBtn);

            _addItemsBtn = FluentTheme.CreateButton(L.T("common.add"), padding: new Thickness(12, 0, 13, 0), iconGlyph: "\uE710");
            _addItemsBtn.Height = 32;
            _addItemsBtn.Margin = new Thickness(8, 0, 0, 0);
            _addItemsBtn.Click += AddMenuButton_Click;
            rightControls.Children.Add(_addItemsBtn);

            DockPanel.SetDock(rightControls, Dock.Right);
            toolbarDock.Children.Add(rightControls);

            var itemsSectionTitle = new TextBlock
            {
                Text = L.T("bin.items"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0)
            };
            toolbarDock.Children.Add(itemsSectionTitle);

            Grid.SetRow(toolbarDock, 1);
            grid.Children.Add(toolbarDock);

            // --- ROW 2: Clean WinUI 3 Item List ---
            var itemsScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0)
            };

            _itemsListPanel = new StackPanel();
            itemsScroll.Content = _itemsListPanel;
            Grid.SetRow(itemsScroll, 2);
            grid.Children.Add(itemsScroll);

            return grid;
        }

        private Grid BuildFlyoutOptionsDrawerOverlay()
        {
            var overlay = new Grid
            {
                Visibility = Visibility.Collapsed
            };

            // Light-dismiss backdrop scrim
            var scrim = new Border
            {
                Background = FluentTheme.BrushFromHex("#30000000"),
                CornerRadius = new CornerRadius(8, 0, 0, 0)
            };
            scrim.MouseLeftButtonDown += (s, e) =>
            {
                SetFlyoutOptionsOpen(false);
                e.Handled = true;
            };
            overlay.Children.Add(scrim);

            _flyoutDrawerTranslate = new TranslateTransform(0, 0);

            _flyoutOptionsCard = new Border
            {
                Width = 356,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0, 12, 12, 12),
                Background = FluentTheme.FlyoutBg,
                BorderBrush = FluentTheme.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                RenderTransform = _flyoutDrawerTranslate,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 26,
                    ShadowDepth = 6,
                    Direction = 180,
                    Opacity = 0.48
                }
            };
            // Swallow mouse clicks inside the floating sidebar so they never bubble to scrim
            _flyoutOptionsCard.MouseLeftButtonDown += (s, e) => e.Handled = true;

            var drawerRoot = new Grid();
            drawerRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            drawerRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Divider
            drawerRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Scrollable settings

            // --- Floating Sidebar Header ---
            var headerDock = new DockPanel
            {
                Margin = new Thickness(18, 12, 12, 10),
                LastChildFill = true
            };

            var closeBtn = FluentTheme.CreateIconButton("\uE711", "Close Flyout options", size: 28, iconSize: 11);
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            closeBtn.Click += (_, __) => SetFlyoutOptionsOpen(false);
            DockPanel.SetDock(closeBtn, Dock.Right);
            headerDock.Children.Add(closeBtn);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "Flyout options",
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary
            });
            _flyoutDrawerSubtitle = new TextBlock
            {
                FontSize = 11.5,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(_flyoutDrawerSubtitle);
            headerDock.Children.Add(titleStack);

            Grid.SetRow(headerDock, 0);
            drawerRoot.Children.Add(headerDock);

            var topDivider = CreateSettingsRowDivider();
            Grid.SetRow(topDivider, 1);
            drawerRoot.Children.Add(topDivider);

            // --- Scrollable Grouped WinUI 3 Settings Sections ---
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(14, 10, 14, 12)
            };

            var sectionsStack = new StackPanel();

            // ==================== SECTION 1: APPEARANCE ====================
            sectionsStack.Children.Add(CreateDrawerSectionLabel(L.T("flyoutOpt.appearance"), isFirst: true));

            var appearanceCard = CreateDrawerGroupCard();
            var appearanceRows = new StackPanel();

            // Taskbar icon mode selector ([ Grid | Custom ]) moved into Flyout Options
            var segmentedTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2),
                ToolTip = "Taskbar button icon style"
            };
            var segRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _gridSegmentBtn = CreateSegmentOption(null, "2×2", out _gridSegmentText, () => SetIconMode(BinIconMode.GridMosaic));
            _grid3x3SegmentBtn = CreateSegmentOption(null, "3×3", out _grid3x3SegmentText, () => SetIconMode(BinIconMode.Grid3x3));
            _fannedSegmentBtn = CreateSegmentOption(null, L.T("flyoutOpt.stack"), out _fannedSegmentText, () => SetIconMode(BinIconMode.FannedStack));
            _badgeSegmentBtn = CreateSegmentOption(null, L.T("flyoutOpt.badge"), out _badgeSegmentText, () => SetIconMode(BinIconMode.BadgeMonogram));
            _customSegmentBtn = CreateSegmentOption(null, L.T("flyoutOpt.custom"), out _customSegmentText, () => SetIconMode(BinIconMode.CustomIcon));
            segRow.Children.Add(_gridSegmentBtn);
            segRow.Children.Add(_grid3x3SegmentBtn);
            segRow.Children.Add(_fannedSegmentBtn);
            segRow.Children.Add(_badgeSegmentBtn);
            segRow.Children.Add(_customSegmentBtn);
            segmentedTrack.Child = segRow;

            var iconStyleBlock = new StackPanel { Margin = new Thickness(12, 9, 12, 9) };
            iconStyleBlock.Children.Add(new TextBlock
            {
                Text = L.T("flyoutOpt.binIcon"),
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 7)
            });
            segmentedTrack.HorizontalAlignment = HorizontalAlignment.Left;
            iconStyleBlock.Children.Add(segmentedTrack);
            appearanceRows.Children.Add(iconStyleBlock);

            // Conditional Emoji / Monogram Badge text input (visible when Badge mode is active)
            _badgeTextRowWrapper = new StackPanel { Visibility = Visibility.Collapsed };
            _badgeTextRowWrapper.Children.Add(CreateSettingsRowDivider());
            _badgeTextBox = FluentTheme.CreateTextBox("", L.T("flyoutOpt.badgePlaceholder"));
            _badgeTextBox.Width = 140;
            _badgeTextBox.FontSize = 12.5;
            _badgeTextBox.TextChanged += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null)
                    return;
                _selectedBin.BadgeText = _badgeTextBox.Text ?? string.Empty;
                SaveAndSyncSelectedBin(bumpIcon: true);
            };
            _badgeTextRowWrapper.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.badgeText"), _badgeTextBox));
            appearanceRows.Children.Add(_badgeTextRowWrapper);

            // Conditional Mosaic Backplate toggle (visible when Grid/3x3/Stack mosaic is active)
            _mosaicBackplateRowWrapper = new StackPanel();
            _mosaicBackplateRowWrapper.Children.Add(CreateSettingsRowDivider());
            _mosaicBackplateToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _mosaicBackplateToggle.ToolTip = "Render a subtle frosted rounded squircle backplate behind the 2x2 taskbar mosaic icon";
            _mosaicBackplateToggle.Checked += MosaicBackplate_Changed;
            _mosaicBackplateToggle.Unchecked += MosaicBackplate_Changed;
            _mosaicBackplateRowWrapper.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.iconBackplate"), _mosaicBackplateToggle));
            appearanceRows.Children.Add(_mosaicBackplateRowWrapper);

            appearanceRows.Children.Add(CreateSettingsRowDivider());

            // Per-Bin Accent Color Tint Swatches (tints taskbar backplate, active tabs, running indicators & title)
            _accentSwatchItems.Clear();
            var swatchesRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var preset in FluentTheme.PresetBinAccents)
            {
                string presetName = preset.Item1;
                string presetHex = preset.Item2;
                bool isDefaultSwatch = string.IsNullOrEmpty(presetHex);

                var checkGlyph = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = FluentTheme.IconFont,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = isDefaultSwatch ? FluentTheme.AccentInkBrush : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };

                var swatchDot = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = isDefaultSwatch ? FluentTheme.AccentBrush : FluentTheme.BrushFromHex(presetHex),
                    BorderBrush = FluentTheme.SurfaceStroke,
                    BorderThickness = new Thickness(1.5),
                    Margin = new Thickness(_accentSwatchItems.Count == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = isDefaultSwatch ? "Default system accent" : $"{presetName} ({presetHex})",
                    Child = checkGlyph
                };
                string capturedHex = presetHex;
                swatchDot.MouseLeftButtonUp += (_, __) => SetBinAccentColor(capturedHex);
                _accentSwatchItems.Add(Tuple.Create(presetHex, swatchDot, checkGlyph));
                swatchesRow.Children.Add(swatchDot);
            }
            appearanceRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.accentTint"), swatchesRow));

            // Conditional Custom Icon picker sub-row (visible when Custom is active)
            _customIconRowWrapper = new StackPanel { Visibility = Visibility.Collapsed };
            _customIconRowWrapper.Children.Add(CreateSettingsRowDivider());

            var customBtnInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _customIconPreviewImg = new Image
            {
                Width = 15,
                Height = 15,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_customIconPreviewImg, BitmapScalingMode.HighQuality);
            customBtnInner.Children.Add(_customIconPreviewImg);
            customBtnInner.Children.Add(new TextBlock
            {
                Text = L.T("common.choose"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });

            _changeCustomIconBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 4, 10, 4));
            _changeCustomIconBtn.Content = customBtnInner;
            _changeCustomIconBtn.ToolTip = "Pick a custom taskbar icon for this Bin";
            _changeCustomIconBtn.Click += ChooseCustomIcon_Click;
            _customIconRowWrapper.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.customIcon"), _changeCustomIconBtn));
            appearanceRows.Children.Add(_customIconRowWrapper);

            appearanceRows.Children.Add(CreateSettingsRowDivider());

            // Flyout Header icon row
            var iconRightGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var flyoutBtnInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _flyoutIconPreviewImg = new Image
            {
                Width = 15,
                Height = 15,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_flyoutIconPreviewImg, BitmapScalingMode.HighQuality);
            flyoutBtnInner.Children.Add(_flyoutIconPreviewImg);

            _flyoutIconPlaceholderGlyph = new TextBlock
            {
                Text = "\uEB9F",
                FontFamily = FluentTheme.IconFont,
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            flyoutBtnInner.Children.Add(_flyoutIconPlaceholderGlyph);

            _flyoutIconBtnLabel = new TextBlock
            {
                Text = L.T("flyoutOpt.setIcon"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            flyoutBtnInner.Children.Add(_flyoutIconBtnLabel);

            var flyoutIconBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 4, 10, 4));
            flyoutIconBtn.Content = flyoutBtnInner;
            flyoutIconBtn.ToolTip = "Choose an optional icon shown before the Bin name in the flyout";
            flyoutIconBtn.Click += ChooseFlyoutIcon_Click;
            iconRightGroup.Children.Add(flyoutIconBtn);

            _clearFlyoutIconBtn = FluentTheme.CreateIconButton("\uE711", "Remove header icon", size: 26, iconSize: 10);
            _clearFlyoutIconBtn.Margin = new Thickness(6, 0, 0, 0);
            _clearFlyoutIconBtn.Click += (_, __) =>
            {
                if (_selectedBin != null)
                {
                    _selectedBin.FlyoutIconPath = string.Empty;
                    _selectedBin.FlyoutIconIndex = 0;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                }
            };
            iconRightGroup.Children.Add(_clearFlyoutIconBtn);

            appearanceRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.headerIcon"), iconRightGroup));
            appearanceRows.Children.Add(CreateSettingsRowDivider());

            _hideRunningAppsBinToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _hideRunningAppsBinToggle.ToolTip = "Prevent apps in this Bin from appearing separately on the taskbar when opened";
            _hideRunningAppsBinToggle.Checked += HideRunningAppsBin_Changed;
            _hideRunningAppsBinToggle.Unchecked += HideRunningAppsBin_Changed;
            var hideOpenRow = CreateFlyoutSettingRow(L.T("flyoutOpt.keepOpenApps"), _hideRunningAppsBinToggle);
            hideOpenRow.ToolTip = "Prevent apps in this Bin from appearing separately on the taskbar when opened";
            appearanceRows.Children.Add(hideOpenRow);
            appearanceRows.Children.Add(CreateSettingsRowDivider());

            // Global Hotkey recorder row
            var hotkeyRightGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _hotkeyRecordLabel = new TextBlock
            {
                Text = L.T("shelf.trigger.hotkey.set"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _hotkeyRecordBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 4, 10, 4));
            _hotkeyRecordBtn.Content = _hotkeyRecordLabel;
            _hotkeyRecordBtn.ToolTip = "Click and press a key combination (e.g. Alt+1 or Ctrl+Shift+B) to toggle this Bin anywhere";
            _hotkeyRecordBtn.Click += (_, __) =>
            {
                _isRecordingHotkey = !_isRecordingHotkey;
                RebuildRightPane();
                if (_isRecordingHotkey)
                {
                    Focus();
                }
            };
            hotkeyRightGroup.Children.Add(_hotkeyRecordBtn);

            _clearHotkeyBtn = FluentTheme.CreateIconButton("\uE711", "Clear shortcut key", size: 26, iconSize: 10);
            _clearHotkeyBtn.Margin = new Thickness(6, 0, 0, 0);
            _clearHotkeyBtn.Click += (_, __) =>
            {
                if (_selectedBin != null)
                {
                    _isRecordingHotkey = false;
                    _selectedBin.Hotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RebuildRightPane();
                }
            };
            hotkeyRightGroup.Children.Add(_clearHotkeyBtn);

            appearanceRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.shortcutKey"), hotkeyRightGroup));

            appearanceCard.Child = appearanceRows;
            sectionsStack.Children.Add(appearanceCard);

            // ==================== SECTION 2: LAYOUT ====================
            sectionsStack.Children.Add(CreateDrawerSectionLabel(L.T("flyoutOpt.layout")));

            var layoutCard = CreateDrawerGroupCard();
            var layoutRows = new StackPanel();

            var densityTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var densityRow = new StackPanel { Orientation = Orientation.Horizontal };
            _densityCompactBtn = CreateSegmentOption(null, L.T("shelf.bottomDensity.compact"), out _densityCompactText, () => SetDensity(BinFlyoutDensity.Compact));
            _densityNormalBtn = CreateSegmentOption(null, L.T("shelf.bottomDensity.normal"), out _densityNormalText, () => SetDensity(BinFlyoutDensity.Normal));
            _densitySpaciousBtn = CreateSegmentOption(null, L.T("shelf.bottomDensity.spacious"), out _densitySpaciousText, () => SetDensity(BinFlyoutDensity.Spacious));
            densityRow.Children.Add(_densityCompactBtn);
            densityRow.Children.Add(_densityNormalBtn);
            densityRow.Children.Add(_densitySpaciousBtn);
            densityTrack.Child = densityRow;

            layoutRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.size"), densityTrack));
            layoutRows.Children.Add(CreateSettingsRowDivider());

            layoutRows.Children.Add(CreateFlyoutSettingRow(
                L.T("flyoutOpt.columns"),
                CreateBareStepper("columns", out _columnsValueText, () => AdjustColumns(-1), () => AdjustColumns(+1), valueWidth: 32)));
            layoutRows.Children.Add(CreateSettingsRowDivider());

            layoutRows.Children.Add(CreateFlyoutSettingRow(
                L.T("flyoutOpt.rows"),
                CreateBareStepper("rows", out _rowsValueText, () => AdjustMaxRows(-1), () => AdjustMaxRows(+1), valueWidth: 40)));
            layoutRows.Children.Add(CreateSettingsRowDivider());

            layoutRows.Children.Add(CreateFlyoutSettingRow(
                L.T("flyoutOpt.padding"),
                CreateBareStepper("padding", out _paddingValueText, () => AdjustItemPadding(-2), () => AdjustItemPadding(+2), valueWidth: 42)));
            layoutRows.Children.Add(CreateSettingsRowDivider());

            var sectionLayoutTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2),
                ToolTip = "Display item categories as pill tabs or stacked headers in the flyout"
            };
            var sectionLayoutRow = new StackPanel { Orientation = Orientation.Horizontal };
            _sectionTabsBtn = CreateSegmentOption(null, L.T("flyoutOpt.tabs"), out _sectionTabsText, () => SetSectionLayout(BinSectionLayout.Tabs));
            _sectionHeadersBtn = CreateSegmentOption(null, L.T("flyoutOpt.headers"), out _sectionHeadersText, () => SetSectionLayout(BinSectionLayout.StackedHeaders));
            sectionLayoutRow.Children.Add(_sectionTabsBtn);
            sectionLayoutRow.Children.Add(_sectionHeadersBtn);
            sectionLayoutTrack.Child = sectionLayoutRow;
            layoutRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.categories"), sectionLayoutTrack));
            layoutRows.Children.Add(CreateSettingsRowDivider());

            _floatOpenAppsToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _floatOpenAppsToggle.ToolTip = "Automatically show currently open apps at the top of the Bin flyout";
            _floatOpenAppsToggle.Checked += FloatOpenAppsToggle_Changed;
            _floatOpenAppsToggle.Unchecked += FloatOpenAppsToggle_Changed;
            var floatOpenRow = CreateFlyoutSettingRow(L.T("flyoutOpt.floatOpenApps"), _floatOpenAppsToggle);
            floatOpenRow.ToolTip = "Automatically show currently open apps at the top of the Bin flyout";
            layoutRows.Children.Add(floatOpenRow);

            layoutCard.Child = layoutRows;
            sectionsStack.Children.Add(layoutCard);

            // ==================== SECTION 3: SMART FOLDER (LIVE) ====================
            sectionsStack.Children.Add(CreateDrawerSectionLabel(L.T("flyoutOpt.smartFolder")));

            var liveFolderCard = CreateDrawerGroupCard();
            var liveFolderRows = new StackPanel();

            var liveFolderRightGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var liveFolderBtnInner = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            liveFolderBtnInner.Children.Add(new TextBlock
            {
                Text = "\uE8B7",
                FontFamily = FluentTheme.IconFont,
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            _liveFolderBtnLabel = new TextBlock
            {
                Text = L.T("flyoutOpt.setFolder"),
                FontSize = 12,
                MaxWidth = 132,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            liveFolderBtnInner.Children.Add(_liveFolderBtnLabel);

            _liveFolderBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 4, 10, 4));
            _liveFolderBtn.Content = liveFolderBtnInner;
            _liveFolderBtn.ToolTip = "Dynamically mirror files and subfolders from a live folder (e.g. Downloads or Desktop) inside this Bin";
            _liveFolderBtn.Click += LiveFolderButton_Click;
            liveFolderRightGroup.Children.Add(_liveFolderBtn);

            _clearLiveFolderBtn = FluentTheme.CreateIconButton("\uE711", "Clear live folder", size: 26, iconSize: 10);
            _clearLiveFolderBtn.Margin = new Thickness(6, 0, 0, 0);
            _clearLiveFolderBtn.Click += (_, __) =>
            {
                if (_selectedBin != null)
                {
                    _selectedBin.LiveFolderPath = string.Empty;
                    _selectedBin.LiveFolderRecentMode = false;
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }
            };
            liveFolderRightGroup.Children.Add(_clearLiveFolderBtn);

            liveFolderRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.liveFolder"), liveFolderRightGroup));

            liveFolderRows.Children.Add(CreateSettingsRowDivider());
            _liveRecentToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _liveRecentToggle.ToolTip = "Mirror your Windows Recent Items instead of a specific folder";
            _liveRecentToggle.Checked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.LiveFolderRecentMode = true;
                SaveAndSyncSelectedBin(bumpIcon: true);
            };
            _liveRecentToggle.Unchecked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.LiveFolderRecentMode = false;
                SaveAndSyncSelectedBin(bumpIcon: true);
            };
            liveFolderRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.recentFiles"), _liveRecentToggle));

            _liveFolderDetailsWrapper = new StackPanel { Visibility = Visibility.Collapsed };
            _liveFolderDetailsWrapper.Children.Add(CreateSettingsRowDivider());

            _liveFilterTextBox = FluentTheme.CreateTextBox("", "e.g. *.pdf;*.docx");
            _liveFilterTextBox.Width = 148;
            _liveFilterTextBox.FontSize = 12;
            _liveFilterTextBox.ToolTip = "Optional extension filter (semicolon-separated, e.g. *.pdf;*.png). Leave blank for all files.";
            _liveFilterTextBox.LostKeyboardFocus += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                string newVal = (_liveFilterTextBox.Text ?? string.Empty).Trim();
                if (!string.Equals(newVal, _selectedBin.LiveFolderFilter ?? string.Empty, StringComparison.Ordinal))
                {
                    _selectedBin.LiveFolderFilter = newVal;
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }
            };
            _liveFilterTextBox.KeyDown += (s, ke) =>
            {
                if (ke.Key == Key.Enter && _selectedBin != null)
                {
                    _selectedBin.LiveFolderFilter = (_liveFilterTextBox.Text ?? string.Empty).Trim();
                    SaveAndSyncSelectedBin(bumpIcon: true);
                    ke.Handled = true;
                }
            };
            _liveFolderDetailsWrapper.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.fileFilter"), _liveFilterTextBox));
            _liveFolderDetailsWrapper.Children.Add(CreateSettingsRowDivider());

            var liveSortTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var liveSortRow = new StackPanel { Orientation = Orientation.Horizontal };
            _liveSortNewestBtn = CreateSegmentOption(null, L.T("flyoutOpt.newest"), out _liveSortNewestText, () => SetLiveFolderSort(LiveFolderSortOrder.NewestFirst));
            _liveSortNameBtn = CreateSegmentOption(null, L.T("flyoutOpt.name"), out _liveSortNameText, () => SetLiveFolderSort(LiveFolderSortOrder.NameAscending));
            _liveSortTypeBtn = CreateSegmentOption(null, L.T("flyoutOpt.type"), out _liveSortTypeText, () => SetLiveFolderSort(LiveFolderSortOrder.TypeThenName));
            liveSortRow.Children.Add(_liveSortNewestBtn);
            liveSortRow.Children.Add(_liveSortNameBtn);
            liveSortRow.Children.Add(_liveSortTypeBtn);
            liveSortTrack.Child = liveSortRow;
            _liveFolderDetailsWrapper.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.sortBy"), liveSortTrack));

            _liveFolderDetailsWrapper.Children.Add(CreateSettingsRowDivider());
            _liveFolderDetailsWrapper.Children.Add(CreateFlyoutSettingRow(
                L.T("flyoutOpt.maxItems"),
                CreateBareStepper("live items", out _liveMaxItemsValueText, () => AdjustLiveMaxItems(-4), () => AdjustLiveMaxItems(+4), valueWidth: 38)));

            liveFolderRows.Children.Add(_liveFolderDetailsWrapper);
            liveFolderCard.Child = liveFolderRows;
            sectionsStack.Children.Add(liveFolderCard);

            // ==================== SECTION 4: HEADER ELEMENTS ====================
            sectionsStack.Children.Add(CreateDrawerSectionLabel(L.T("flyoutOpt.headerSection")));

            var controlsCard = CreateDrawerGroupCard(isLast: true);
            var controlsRows = new StackPanel();

            _showTitleToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showTitleToggle.Checked += FlyoutHeaderVisibility_Changed;
            _showTitleToggle.Unchecked += FlyoutHeaderVisibility_Changed;
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.title"), _showTitleToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _showLaunchAllToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _showLaunchAllToggle.ToolTip = "Show a one-click Launch All button in the Bin flyout header to open all apps in this Bin at once";
            _showLaunchAllToggle.Checked += FlyoutHeaderVisibility_Changed;
            _showLaunchAllToggle.Unchecked += FlyoutHeaderVisibility_Changed;
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.launchAllBtn"), _showLaunchAllToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _showAddToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showAddToggle.Checked += FlyoutHeaderVisibility_Changed;
            _showAddToggle.Unchecked += FlyoutHeaderVisibility_Changed;
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.addBtn"), _showAddToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _showEditToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showEditToggle.Checked += FlyoutHeaderVisibility_Changed;
            _showEditToggle.Unchecked += FlyoutHeaderVisibility_Changed;
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.editBtn"), _showEditToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _showItemLabelsToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showItemLabelsToggle.ToolTip = "Show item names below icons inside the Bin flyout. Turn off for a clean icon-only grid.";
            _showItemLabelsToggle.Checked += FlyoutHeaderVisibility_Changed;
            _showItemLabelsToggle.Unchecked += FlyoutHeaderVisibility_Changed;
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("flyoutOpt.itemLabels"), _showItemLabelsToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _showNotificationBadgesToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showNotificationBadgesToggle.ToolTip = "Show unread notification counts parsed from running app titles on tiles and taskbar dots";
            _showNotificationBadgesToggle.Checked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.ShowNotificationBadges = true;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            _showNotificationBadgesToggle.Unchecked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.ShowNotificationBadges = false;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            controlsRows.Children.Add(CreateFlyoutSettingRow("Notification badges", _showNotificationBadgesToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _addToShelfToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _addToShelfToggle.ToolTip = L.T("bin.addToShelfTooltip");
            _addToShelfToggle.Checked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.IncludeInShelf = true;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            _addToShelfToggle.Unchecked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.IncludeInShelf = false;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("bin.addToShelf"), _addToShelfToggle));
            controlsRows.Children.Add(CreateSettingsRowDivider());

            _shelfShowAtRootToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _shelfShowAtRootToggle.ToolTip = L.T("bin.shelfTopLevelTooltip");
            _shelfShowAtRootToggle.Checked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.ShelfShowItemsAtRoot = true;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            _shelfShowAtRootToggle.Unchecked += (_, __) =>
            {
                if (_updatingUi || _selectedBin == null) return;
                _selectedBin.ShelfShowItemsAtRoot = false;
                SaveAndSyncSelectedBin(bumpIcon: false);
            };
            controlsRows.Children.Add(CreateFlyoutSettingRow(L.T("bin.shelfTopLevel"), _shelfShowAtRootToggle));

            controlsCard.Child = controlsRows;
            sectionsStack.Children.Add(controlsCard);

            scroll.Content = sectionsStack;
            Grid.SetRow(scroll, 2);
            drawerRoot.Children.Add(scroll);

            _flyoutOptionsCard.Child = drawerRoot;
            overlay.Children.Add(_flyoutOptionsCard);

            return overlay;
        }

        private static TextBlock CreateDrawerSectionLabel(string text, bool isFirst = false)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextMuted,
                Margin = new Thickness(4, isFirst ? 0 : 10, 0, 5)
            };
        }

        private static Border CreateDrawerGroupCard(bool isLast = false)
        {
            return new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 0, isLast ? 2 : 0)
            };
        }

        private static StackPanel CreateBareStepper(
            string tooltipNoun,
            out TextBlock valueTextOut,
            Action onMinus,
            Action onPlus,
            double valueWidth = 34)
        {
            var group = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var minusBtn = FluentTheme.CreateIconButton("\uE738", $"Decrease {tooltipNoun}", size: 26, iconSize: 10);
            minusBtn.Click += (_, __) => onMinus?.Invoke();
            group.Children.Add(minusBtn);

            var valTb = new TextBlock
            {
                Text = "4",
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                Width = valueWidth,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            valueTextOut = valTb;
            group.Children.Add(valTb);

            var plusBtn = FluentTheme.CreateIconButton("\uE710", $"Increase {tooltipNoun}", size: 26, iconSize: 10);
            plusBtn.Click += (_, __) => onPlus?.Invoke();
            group.Children.Add(plusBtn);

            return group;
        }

        private static Border CreateSettingsRowDivider()
        {
            return new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush
            };
        }

        private static Grid CreateFlyoutSettingRow(string labelText, UIElement rightControl)
        {
            var row = new Grid
            {
                Margin = new Thickness(15, 7, 15, 7),
                MinHeight = 28
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = labelText,
                FontSize = 13,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            rightControl.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            Grid.SetColumn(rightControl, 1);
            row.Children.Add(rightControl);

            return row;
        }

        private Border CreateSegmentOption(string glyph, string text, out TextBlock labelOut, Action onClick)
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(9, 4, 10, 4),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock icon = null;
            if (!string.IsNullOrEmpty(glyph))
            {
                icon = new TextBlock
                {
                    Text = glyph,
                    FontFamily = FluentTheme.IconFont,
                    FontSize = 12,
                    Foreground = FluentTheme.TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                sp.Children.Add(icon);
            }

            var lbl = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            labelOut = lbl;
            sp.Children.Add(lbl);

            pill.Child = sp;
            pill.Tag = icon;
            pill.MouseLeftButtonUp += (_, __) => onClick?.Invoke();
            return pill;
        }

        private void SetFlyoutOptionsOpen(bool open)
        {
            bool wasOpen = _flyoutOptionsExpanded;
            _flyoutOptionsExpanded = open;
            UpdateFlyoutExpanderVisual(animateIn: open && !wasOpen);
        }

        private void UpdateFlyoutExpanderVisual(bool animateIn = false)
        {
            if (_flyoutDrawerOverlay == null)
                return;

            bool shouldShow = _flyoutOptionsExpanded && _activePane == WorkspacePane.Bin && _selectedBin != null;
            _flyoutDrawerOverlay.Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;

            if (shouldShow && animateIn && _flyoutDrawerTranslate != null)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var slideAnim = new DoubleAnimation(22, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
                var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
                _flyoutDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slideAnim);
                _flyoutOptionsCard.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (shouldShow && _flyoutDrawerTranslate != null)
            {
                _flyoutDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                _flyoutDrawerTranslate.X = 0;
                _flyoutOptionsCard.BeginAnimation(OpacityProperty, null);
                _flyoutOptionsCard.Opacity = 1.0;
            }
        }

        private static TextBlock CreateSettingsSectionHeader(string text, bool isFirst = false)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextSecondary,
                Margin = new Thickness(2, isFirst ? 0 : 14, 0, 8)
            };
        }

        private ScrollViewer BuildShelfView()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(32, 24, 32, 32),
                Visibility = Visibility.Collapsed
            };

            var panel = new StackPanel { MaxWidth = 740 };

            var titleStack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            titleStack.Children.Add(new TextBlock
            {
                Text = L.T("shelf.title"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = L.T("shelf.subtitle"),
                FontSize = 12.5,
                Foreground = FluentTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            panel.Children.Add(titleStack);

            _shelfEnabledToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _shelfEnabledToggle.Checked += GlobalSetting_Changed;
            _shelfEnabledToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE8A9",
                L.T("shelf.enable.title"),
                L.T("shelf.enable.desc"),
                _shelfEnabledToggle));

            _shelfConfigContainer = new StackPanel();
            panel.Children.Add(_shelfConfigContainer);
            var configPanel = _shelfConfigContainer;

            // --- BINS ON SHELF ---
            var binsHeaderDock = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var bulkBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var addAllBtn = FluentTheme.CreateButton(L.T("shelf.bins.addAll"), isPrimary: false, isSubtle: false, padding: new Thickness(10, 4, 10, 4));
            addAllBtn.Margin = new Thickness(0, 0, 6, 0);
            addAllBtn.Click += (_, __) =>
            {
                if (_configService.Current?.Bins == null) return;
                foreach (var b in _configService.Current.Bins)
                {
                    if (b != null) b.IncludeInShelf = true;
                }
                _configService.Save(notify: false);
                RefreshFullUi();
            };
            bulkBtns.Children.Add(addAllBtn);

            var removeAllBtn = FluentTheme.CreateButton(L.T("shelf.bins.removeAll"), isPrimary: false, isSubtle: false, padding: new Thickness(10, 4, 10, 4));
            removeAllBtn.Click += (_, __) =>
            {
                if (_configService.Current?.Bins == null) return;
                foreach (var b in _configService.Current.Bins)
                {
                    if (b != null) b.IncludeInShelf = false;
                }
                _configService.Save(notify: false);
                RefreshFullUi();
            };
            bulkBtns.Children.Add(removeAllBtn);
            DockPanel.SetDock(bulkBtns, Dock.Right);
            binsHeaderDock.Children.Add(bulkBtns);

            binsHeaderDock.Children.Add(CreateSettingsSectionHeader(L.T("shelf.bins.header")));
            configPanel.Children.Add(binsHeaderDock);

            var binsCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            _shelfBinsListPanel = new StackPanel();
            binsCard.Child = _shelfBinsListPanel;
            configPanel.Children.Add(binsCard);

            // --- TRIGGER ---
            configPanel.Children.Add(CreateSettingsSectionHeader(L.T("shelf.trigger.header")));

            var mouseCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 12, 16, 14),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var mouseStack = new StackPanel();
            var mouseHeaderGrid = new Grid();
            mouseHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mouseHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var mouseIcon = new TextBlock
            {
                Text = "\uE962",
                FontFamily = FluentTheme.IconFont,
                FontSize = 18,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            Grid.SetColumn(mouseIcon, 0);
            mouseHeaderGrid.Children.Add(mouseIcon);

            var mouseTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mouseTextStack.Children.Add(new TextBlock
            {
                Text = L.T("shelf.trigger.mouse.title"),
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = FluentTheme.TextPrimary
            });
            mouseTextStack.Children.Add(new TextBlock
            {
                Text = L.T("shelf.trigger.mouse.desc"),
                FontSize = 11.5,
                Foreground = FluentTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(mouseTextStack, 1);
            mouseHeaderGrid.Children.Add(mouseTextStack);
            mouseStack.Children.Add(mouseHeaderGrid);

            var mouseTriggerPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(32, 10, 0, 0)
            };
            _shelfMouseCombo = new ComboBox
            {
                Width = 148,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfMouseCombo.Items.Add(L.T("shelf.trigger.mouse.disabled"));
            _shelfMouseCombo.Items.Add(L.T("shelf.trigger.mouse.middle"));
            _shelfMouseCombo.Items.Add(L.T("shelf.trigger.mouse.button4"));
            _shelfMouseCombo.Items.Add(L.T("shelf.trigger.mouse.button5"));
            _shelfMouseCombo.SelectedIndex = 1;
            _shelfMouseCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfMouseCombo, new RoutedEventArgs());
            mouseTriggerPanel.Children.Add(_shelfMouseCombo);

            _shelfCtrlCheck = FluentTheme.CreateTickCheckBox("Ctrl", true);
            _shelfCtrlCheck.Margin = new Thickness(0, 0, 10, 0);
            _shelfCtrlCheck.Checked += GlobalSetting_Changed;
            _shelfCtrlCheck.Unchecked += GlobalSetting_Changed;
            mouseTriggerPanel.Children.Add(_shelfCtrlCheck);

            _shelfAltCheck = FluentTheme.CreateTickCheckBox("Alt", false);
            _shelfAltCheck.Margin = new Thickness(0, 0, 10, 0);
            _shelfAltCheck.Checked += GlobalSetting_Changed;
            _shelfAltCheck.Unchecked += GlobalSetting_Changed;
            mouseTriggerPanel.Children.Add(_shelfAltCheck);

            _shelfShiftCheck = FluentTheme.CreateTickCheckBox("Shift", false);
            _shelfShiftCheck.Checked += GlobalSetting_Changed;
            _shelfShiftCheck.Unchecked += GlobalSetting_Changed;
            mouseTriggerPanel.Children.Add(_shelfShiftCheck);

            mouseStack.Children.Add(mouseTriggerPanel);
            mouseCard.Child = mouseStack;
            configPanel.Children.Add(mouseCard);

            var shelfHotkeyControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _shelfHotkeyLabel = new TextBlock
            {
                Text = L.T("shelf.trigger.hotkey.set"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfHotkeyBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 5, 10, 5));
            _shelfHotkeyBtn.Content = _shelfHotkeyLabel;
            _shelfHotkeyBtn.ToolTip = L.T("shelf.trigger.hotkey.tooltip");
            _shelfHotkeyBtn.Click += (_, __) =>
            {
                _isRecordingShelfHotkey = !_isRecordingShelfHotkey;
                RefreshFullUi();
                if (_isRecordingShelfHotkey)
                {
                    Focus();
                }
            };
            shelfHotkeyControls.Children.Add(_shelfHotkeyBtn);

            _clearShelfHotkeyBtn = FluentTheme.CreateIconButton("\uE711", L.T("shelf.trigger.hotkey.clearTooltip"), size: 28, iconSize: 10);
            _clearShelfHotkeyBtn.Margin = new Thickness(6, 0, 0, 0);
            _clearShelfHotkeyBtn.Click += (_, __) =>
            {
                if (_configService.Current != null)
                {
                    _isRecordingShelfHotkey = false;
                    _configService.Current.ShelfHotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    _onShelfConfigChanged?.Invoke();
                    RefreshFullUi();
                }
            };
            shelfHotkeyControls.Children.Add(_clearShelfHotkeyBtn);

            configPanel.Children.Add(CreateSettingsCard(
                "\uE765",
                L.T("shelf.trigger.hotkey.title"),
                L.T("shelf.trigger.hotkey.desc"),
                shelfHotkeyControls));

            // --- BEHAVIOR ---
            configPanel.Children.Add(CreateSettingsSectionHeader(L.T("shelf.behavior.header")));

            _shelfCloseOnLaunchToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _shelfCloseOnLaunchToggle.Checked += GlobalSetting_Changed;
            _shelfCloseOnLaunchToggle.Unchecked += GlobalSetting_Changed;
            configPanel.Children.Add(CreateSettingsCard(
                "\uE8BB",
                L.T("shelf.closeOnLaunch.title"),
                L.T("shelf.closeOnLaunch.desc"),
                _shelfCloseOnLaunchToggle));

            _shelfCloseOnClickOutsideToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _shelfCloseOnClickOutsideToggle.Checked += GlobalSetting_Changed;
            _shelfCloseOnClickOutsideToggle.Unchecked += GlobalSetting_Changed;
            configPanel.Children.Add(CreateSettingsCard(
                "\uE8A7",
                L.T("shelf.closeOnOutside.title"),
                L.T("shelf.closeOnOutside.desc"),
                _shelfCloseOnClickOutsideToggle));

            var bottomGridControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bottomGridControls.Children.Add(new TextBlock
            {
                Text = L.T("shelf.bottomGrid.columns"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            _shelfBottomColsCombo = new ComboBox
            {
                Width = 64,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            for (int c = 2; c <= 8; c++)
                _shelfBottomColsCombo.Items.Add(c.ToString());
            _shelfBottomColsCombo.SelectedIndex = 1; // 3
            _shelfBottomColsCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfBottomColsCombo, new RoutedEventArgs());
            bottomGridControls.Children.Add(_shelfBottomColsCombo);

            bottomGridControls.Children.Add(new TextBlock
            {
                Text = L.T("shelf.bottomGrid.maxRows"),
                FontSize = 12,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            _shelfBottomRowsCombo = new ComboBox
            {
                Width = 64,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (int r = 1; r <= 6; r++)
                _shelfBottomRowsCombo.Items.Add(r.ToString());
            _shelfBottomRowsCombo.SelectedIndex = 1; // 2
            _shelfBottomRowsCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfBottomRowsCombo, new RoutedEventArgs());
            bottomGridControls.Children.Add(_shelfBottomRowsCombo);

            configPanel.Children.Add(CreateSettingsCard(
                "\uF0E2",
                L.T("shelf.bottomGrid.title"),
                L.T("shelf.bottomGrid.desc"),
                bottomGridControls));

            _shelfMenuMaxWidthCombo = new ComboBox
            {
                Width = 152,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfMenuMaxWidthCombo.Items.Add(L.T("shelf.maxWidth.default"));
            _shelfMenuMaxWidthCombo.Items.Add(L.T("shelf.maxWidth.medium"));
            _shelfMenuMaxWidthCombo.Items.Add(L.T("shelf.maxWidth.wide"));
            _shelfMenuMaxWidthCombo.Items.Add(L.T("shelf.maxWidth.extraWide"));
            _shelfMenuMaxWidthCombo.SelectedIndex = 0;
            _shelfMenuMaxWidthCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfMenuMaxWidthCombo, new RoutedEventArgs());
            configPanel.Children.Add(CreateSettingsCard(
                "\uE740",
                L.T("shelf.maxWidth.title"),
                L.T("shelf.maxWidth.desc"),
                _shelfMenuMaxWidthCombo));

            _shelfBottomIconSizeCombo = new ComboBox
            {
                Width = 132,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfBottomIconSizeCombo.Items.Add(L.T("shelf.bottomIconSize.small"));
            _shelfBottomIconSizeCombo.Items.Add(L.T("shelf.bottomIconSize.default"));
            _shelfBottomIconSizeCombo.Items.Add(L.T("shelf.bottomIconSize.medium"));
            _shelfBottomIconSizeCombo.Items.Add(L.T("shelf.bottomIconSize.large"));
            _shelfBottomIconSizeCombo.SelectedIndex = 1;
            _shelfBottomIconSizeCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfBottomIconSizeCombo, new RoutedEventArgs());
            configPanel.Children.Add(CreateSettingsCard(
                "\uE790",
                L.T("shelf.bottomIconSize.title"),
                L.T("shelf.bottomIconSize.desc"),
                _shelfBottomIconSizeCombo));

            _shelfBottomDensityCombo = new ComboBox
            {
                Width = 110,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfBottomDensityCombo.Items.Add(L.T("shelf.bottomDensity.compact"));
            _shelfBottomDensityCombo.Items.Add(L.T("shelf.bottomDensity.normal"));
            _shelfBottomDensityCombo.Items.Add(L.T("shelf.bottomDensity.spacious"));
            _shelfBottomDensityCombo.SelectedIndex = 1;
            _shelfBottomDensityCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_shelfBottomDensityCombo, new RoutedEventArgs());
            configPanel.Children.Add(CreateSettingsCard(
                "\uE8B3",
                L.T("shelf.bottomDensity.title"),
                L.T("shelf.bottomDensity.desc"),
                _shelfBottomDensityCombo));

            _shelfBottomLabelsToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _shelfBottomLabelsToggle.Checked += GlobalSetting_Changed;
            _shelfBottomLabelsToggle.Unchecked += GlobalSetting_Changed;
            configPanel.Children.Add(CreateSettingsCard(
                "\uE8EC",
                L.T("shelf.bottomLabels.title"),
                L.T("shelf.bottomLabels.desc"),
                _shelfBottomLabelsToggle));

            scroll.Content = panel;
            return scroll;
        }

        private void RebuildShelfBinsList()
        {
            if (_shelfBinsListPanel == null)
                return;

            _shelfBinsListPanel.Children.Clear();
            var bins = _configService.Current?.Bins;
            if (bins == null || bins.Count == 0)
            {
                _shelfBinsListPanel.Children.Add(new TextBlock
                {
                    Text = L.T("shelf.bins.empty"),
                    FontSize = 12,
                    Foreground = FluentTheme.TextMuted,
                    Margin = new Thickness(4, 6, 4, 6)
                });
                return;
            }

            var orderedBins = bins.OrderBy(b => b.TaskbarOrder).ToList();
            for (int i = 0; i < orderedBins.Count; i++)
            {
                BinGroup bin = orderedBins[i];
                if (i > 0)
                {
                    _shelfBinsListPanel.Children.Add(CreateSettingsRowDivider());
                }

                var row = new DockPanel { Margin = new Thickness(2, 6, 2, 6) };

                var rightControls = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var placementCombo = new ComboBox
                {
                    Width = 116,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = bin.IncludeInShelf,
                    Opacity = bin.IncludeInShelf ? 1.0 : 0.45
                };
                placementCombo.Items.Add(L.T("shelf.bins.placement.submenu"));
                placementCombo.Items.Add(L.T("shelf.bins.placement.topLevel"));
                placementCombo.Items.Add(L.T("shelf.bins.placement.bottomBar"));
                placementCombo.SelectedIndex = (int)bin.ShelfPlacement;
                placementCombo.ToolTip = L.T("shelf.bins.placement.tooltip");
                placementCombo.SelectionChanged += (_, __) =>
                {
                    if (_updatingUi || placementCombo.SelectedIndex < 0) return;
                    bin.ShelfPlacement = (ShelfBinPlacement)placementCombo.SelectedIndex;
                    bin.ShelfShowItemsAtRoot = bin.ShelfPlacement == ShelfBinPlacement.TopLevel;
                    _configService.Save(notify: false);
                };
                rightControls.Children.Add(placementCombo);

                var includeToggle = FluentTheme.CreateToggleCheckBox(null, bin.IncludeInShelf);
                includeToggle.ToolTip = L.T("shelf.bins.includeTooltip");
                includeToggle.Checked += (_, __) =>
                {
                    if (_updatingUi) return;
                    bin.IncludeInShelf = true;
                    _configService.Save(notify: false);
                    placementCombo.IsEnabled = true;
                    placementCombo.Opacity = 1.0;
                    if (_selectedBin == bin && _addToShelfToggle != null)
                        _addToShelfToggle.IsChecked = true;
                };
                includeToggle.Unchecked += (_, __) =>
                {
                    if (_updatingUi) return;
                    bin.IncludeInShelf = false;
                    _configService.Save(notify: false);
                    placementCombo.IsEnabled = false;
                    placementCombo.Opacity = 0.45;
                    if (_selectedBin == bin && _addToShelfToggle != null)
                        _addToShelfToggle.IsChecked = false;
                };
                rightControls.Children.Add(includeToggle);

                DockPanel.SetDock(rightControls, Dock.Right);
                row.Children.Add(rightControls);

                var leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var binSrc = _iconService.CreateBinImageSource(bin);
                if (binSrc != null)
                {
                    var iconImg = new Image
                    {
                        Source = binSrc,
                        Width = 20,
                        Height = 20,
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(0, 0, 10, 0)
                    };
                    RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                    leftInfo.Children.Add(iconImg);
                }

                var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textStack.Children.Add(new TextBlock
                {
                    Text = bin.Name,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = FluentTheme.TextPrimary
                });
                int itemCount = bin.Items?.Count ?? 0;
                textStack.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrWhiteSpace(bin.LiveFolderPath)
                        ? "Smart Live Folder"
                        : (itemCount == 1 ? L.T("bin.itemCountSingle", itemCount) : L.T("bin.itemCountPlural", itemCount)),
                    FontSize = 11,
                    Foreground = FluentTheme.TextMuted
                });
                leftInfo.Children.Add(textStack);
                row.Children.Add(leftInfo);

                _shelfBinsListPanel.Children.Add(row);
            }
        }

        private ScrollViewer BuildSettingsView()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed
            };

            var panel = new StackPanel
            {
                Margin = new Thickness(32, 26, 32, 24)
            };

            panel.Children.Add(new TextBlock
            {
                Text = L.T("settings.title"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 16)
            });

            // --- APPEARANCE ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.appearance"), isFirst: true));

            // Language Picker
            _languageCombo = new ComboBox
            {
                Width = 196,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (LanguageOption opt in LocalizationService.SupportedLanguages)
            {
                _languageCombo.Items.Add(opt);
            }
            _languageCombo.SelectionChanged += (_, __) =>
            {
                if (_updatingUi || _configService.Current == null)
                    return;

                if (_languageCombo.SelectedItem is LanguageOption selected)
                {
                    if (!string.Equals(_configService.Current.LanguageCode, selected.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        _configService.Current.LanguageCode = selected.Code;
                        _configService.Save(notify: false);
                        LocalizationService.SetLanguage(selected.Code, raiseEvent: true);
                    }
                }
            };
            panel.Children.Add(CreateSettingsCard(
                "\uF2B7",
                L.T("settings.language.title"),
                L.T("settings.language.desc"),
                _languageCombo));

            var themeTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var themeRow = new StackPanel { Orientation = Orientation.Horizontal };
            _themeDarkBtn = CreateSegmentOption(null, L.T("settings.theme.dark"), out _themeDarkText, () => SetAppTheme(BinThemeMode.Dark));
            _themeLightBtn = CreateSegmentOption(null, L.T("settings.theme.light"), out _themeLightText, () => SetAppTheme(BinThemeMode.Light));
            _themeSystemBtn = CreateSegmentOption(null, L.T("settings.theme.system"), out _themeSystemText, () => SetAppTheme(BinThemeMode.System));
            themeRow.Children.Add(_themeDarkBtn);
            themeRow.Children.Add(_themeLightBtn);
            themeRow.Children.Add(_themeSystemBtn);
            themeTrack.Child = themeRow;
            panel.Children.Add(CreateSettingsCard(
                "\uE790",
                L.T("settings.theme.title"),
                L.T("settings.theme.desc"),
                themeTrack));

            // Flyout Backdrop (Acrylic / Mica / Solid)
            var backdropTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var backdropRow = new StackPanel { Orientation = Orientation.Horizontal };
            _backdropAcrylicBtn = CreateSegmentOption(null, L.T("settings.backdrop.acrylic"), out _backdropAcrylicText, () => SetFlyoutBackdrop(BinBackdropStyle.Acrylic));
            _backdropMicaBtn = CreateSegmentOption(null, L.T("settings.backdrop.mica"), out _backdropMicaText, () => SetFlyoutBackdrop(BinBackdropStyle.Mica));
            _backdropSolidBtn = CreateSegmentOption(null, L.T("settings.backdrop.solid"), out _backdropSolidText, () => SetFlyoutBackdrop(BinBackdropStyle.Solid));
            backdropRow.Children.Add(_backdropAcrylicBtn);
            backdropRow.Children.Add(_backdropMicaBtn);
            backdropRow.Children.Add(_backdropSolidBtn);
            backdropTrack.Child = backdropRow;
            panel.Children.Add(CreateSettingsCard(
                "\uE81E",
                L.T("settings.backdrop.title"),
                L.T("settings.backdrop.desc"),
                backdropTrack));

            // Flyout Opacity Slider
            var opacityControl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _opacitySlider = FluentTheme.CreateSlider(15, 100, 82, 5);
            _opacitySlider.Width = 140;
            _opacitySlider.ValueChanged += (_, __) =>
            {
                if (_updatingUi || _configService.Current == null)
                    return;
                int pct = (int)Math.Round(_opacitySlider.Value);
                _configService.Current.FlyoutOpacityPercent = pct;
                if (_opacityValueText != null) _opacityValueText.Text = $"{pct}%";
                FluentTheme.ApplyTheme(_configService.Current.ThemeMode, _configService.Current.FlyoutBackdrop, pct);
                _configService.Save(notify: false);
            };
            _opacityValueText = new TextBlock
            {
                Text = "82%",
                FontSize = 12.5,
                Foreground = FluentTheme.TextSecondary,
                Width = 38,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            opacityControl.Children.Add(_opacitySlider);
            opacityControl.Children.Add(_opacityValueText);
            _opacityCard = CreateSettingsCard(
                "\uE706",
                L.T("settings.opacity.title"),
                L.T("settings.opacity.desc"),
                opacityControl);
            panel.Children.Add(_opacityCard);

            // Tile Icon Size Selector
            _tileIconSizeButtons.Clear();
            var iconSizeTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var iconSizeRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int sz in new[] { 24, 32, 40, 48 })
            {
                int capturedSz = sz;
                var segBtn = CreateSegmentOption(null, $"{sz}px", out TextBlock segTxt, () => SetTileIconSize(capturedSz));
                _tileIconSizeButtons.Add(Tuple.Create(capturedSz, segBtn, segTxt));
                iconSizeRow.Children.Add(segBtn);
            }
            iconSizeTrack.Child = iconSizeRow;
            panel.Children.Add(CreateSettingsCard(
                "\uE740",
                L.T("settings.iconSize.title"),
                L.T("settings.iconSize.desc"),
                iconSizeTrack));

            // --- TASKBAR & FLYOUTS ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.taskbarFlyouts")));

            var hoverActionTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var hoverActionRow = new StackPanel { Orientation = Orientation.Horizontal };
            _hoverActionOffBtn = CreateSegmentOption(null, L.T("settings.hoverAction.off"), out _hoverActionOffText, () => SetTaskbarHoverAction(0));
            _hoverActionPeekBtn = CreateSegmentOption(null, L.T("settings.hoverAction.peek"), out _hoverActionPeekText, () => SetTaskbarHoverAction(1));
            _hoverActionFlyoutBtn = CreateSegmentOption(null, L.T("settings.hoverAction.flyout"), out _hoverActionFlyoutText, () => SetTaskbarHoverAction(2));
            hoverActionRow.Children.Add(_hoverActionOffBtn);
            hoverActionRow.Children.Add(_hoverActionPeekBtn);
            hoverActionRow.Children.Add(_hoverActionFlyoutBtn);
            hoverActionTrack.Child = hoverActionRow;
            panel.Children.Add(CreateSettingsCard(
                "\uE8B0",
                L.T("settings.hoverAction.title"),
                L.T("settings.hoverAction.desc"),
                hoverActionTrack));

            // Peek style (List | Cards | Split)
            var peekStyleTrack = new Border
            {
                Background = FluentTheme.SegmentedTrackBg,
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var peekStyleRow = new StackPanel { Orientation = Orientation.Horizontal };
            _peekListBtn = CreateSegmentOption(null, L.T("settings.peekStyle.list"), out _peekListText, () => SetPeekStyle(BinPeekStyle.List));
            _peekCardsBtn = CreateSegmentOption(null, L.T("settings.peekStyle.cards"), out _peekCardsText, () => SetPeekStyle(BinPeekStyle.Cards));
            _peekSplitBtn = CreateSegmentOption(null, L.T("settings.peekStyle.split"), out _peekSplitText, () => SetPeekStyle(BinPeekStyle.Split));
            peekStyleRow.Children.Add(_peekListBtn);
            peekStyleRow.Children.Add(_peekCardsBtn);
            peekStyleRow.Children.Add(_peekSplitBtn);
            peekStyleTrack.Child = peekStyleRow;
            _peekStyleCard = CreateSettingsCard(
                "\uE7FB",
                L.T("settings.peekStyle.title"),
                L.T("settings.peekStyle.desc"),
                peekStyleTrack);
            panel.Children.Add(_peekStyleCard);

            // Hover delay slider (100–800 ms)
            var hoverDelayControl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _hoverDelaySlider = FluentTheme.CreateSlider(100, 800, 280, 20);
            _hoverDelaySlider.Width = 140;
            _hoverDelaySlider.ValueChanged += (_, __) =>
            {
                if (_updatingUi || _configService.Current == null)
                    return;
                int ms = (int)(Math.Round(_hoverDelaySlider.Value / 20.0) * 20);
                ms = Math.Max(100, Math.Min(800, ms));
                _configService.Current.HoverOpenDelayMs = ms;
                if (_hoverDelayValueText != null) _hoverDelayValueText.Text = $"{ms} ms";
                _configService.Save(notify: false);
            };
            _hoverDelayValueText = new TextBlock
            {
                Text = "280 ms",
                FontSize = 12.5,
                Foreground = FluentTheme.TextSecondary,
                Width = 48,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            hoverDelayControl.Children.Add(_hoverDelaySlider);
            hoverDelayControl.Children.Add(_hoverDelayValueText);
            _hoverDelayCard = CreateSettingsCard(
                "\uE916",
                L.T("settings.hoverDelay.title"),
                L.T("settings.hoverDelay.desc"),
                hoverDelayControl);
            panel.Children.Add(_hoverDelayCard);

            _closeOnLaunchToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _closeOnLaunchToggle.Checked += GlobalSetting_Changed;
            _closeOnLaunchToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE8A7",
                L.T("settings.closeOnLaunch.title"),
                L.T("settings.closeOnLaunch.desc"),
                _closeOnLaunchToggle));

            _showFlyoutAnchorPillToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showFlyoutAnchorPillToggle.Checked += GlobalSetting_Changed;
            _showFlyoutAnchorPillToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE70D",
                L.T("settings.anchorPill.title"),
                L.T("settings.anchorPill.desc"),
                _showFlyoutAnchorPillToggle));

            _hideRunningAppsGlobalToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _hideRunningAppsGlobalToggle.Checked += GlobalSetting_Changed;
            _hideRunningAppsGlobalToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uECAA",
                L.T("settings.keepInBin.title"),
                L.T("settings.keepInBin.desc"),
                _hideRunningAppsGlobalToggle));

            _showPinGuideToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _showPinGuideToggle.Checked += GlobalSetting_Changed;
            _showPinGuideToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE718",
                L.T("settings.pinGuide.title"),
                L.T("settings.pinGuide.desc"),
                _showPinGuideToggle));

            // --- STASH DROP TRAY ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.stash")));

            _stashEnabledToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _stashEnabledToggle.Checked += GlobalSetting_Changed;
            _stashEnabledToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE8F1",
                L.T("settings.stash.enable.title"),
                L.T("settings.stash.enable.desc"),
                _stashEnabledToggle));

            _stashPlacementCombo = new ComboBox
            {
                Width = 176,
                VerticalAlignment = VerticalAlignment.Center
            };
            _stashPlacementCombo.Items.Add(L.T("settings.stash.placement.left"));
            _stashPlacementCombo.Items.Add(L.T("settings.stash.placement.tray"));
            _stashPlacementCombo.SelectedIndex = 0;
            _stashPlacementCombo.SelectionChanged += (_, __) => GlobalSetting_Changed(_stashPlacementCombo, new RoutedEventArgs());
            _stashPlacementCard = CreateSettingsCard(
                "\uE748",
                L.T("settings.stash.placement.title"),
                L.T("settings.stash.placement.desc"),
                _stashPlacementCombo);
            panel.Children.Add(_stashPlacementCard);

            _stashClearOnDragToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _stashClearOnDragToggle.Checked += GlobalSetting_Changed;
            _stashClearOnDragToggle.Unchecked += GlobalSetting_Changed;
            _stashClearOnDragCard = CreateSettingsCard(
                "\uE74D",
                L.T("settings.stash.clearOnDrag.title"),
                L.T("settings.stash.clearOnDrag.desc"),
                _stashClearOnDragToggle);
            panel.Children.Add(_stashClearOnDragCard);

            // --- SEARCH & SHORTCUTS ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.searchShortcuts")));

            var searchControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var openOmniBtn = FluentTheme.CreateButton(L.T("settings.search.now"), padding: new Thickness(10, 5, 11, 5), iconGlyph: "\uE721");
            openOmniBtn.Margin = new Thickness(0, 0, 8, 0);
            openOmniBtn.Click += (_, __) => _onOpenSearch?.Invoke();
            searchControls.Children.Add(openOmniBtn);

            _globalSearchHotkeyLabel = new TextBlock
            {
                Text = "Ctrl+Alt+Space",
                FontSize = 12,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _globalSearchHotkeyBtn = FluentTheme.CreateButton("", padding: new Thickness(10, 5, 10, 5));
            _globalSearchHotkeyBtn.Content = _globalSearchHotkeyLabel;
            _globalSearchHotkeyBtn.ToolTip = "Click and press a global shortcut to toggle Cross-Bin Search from anywhere";
            _globalSearchHotkeyBtn.Click += (_, __) =>
            {
                _isRecordingGlobalSearchHotkey = !_isRecordingGlobalSearchHotkey;
                RefreshFullUi();
                if (_isRecordingGlobalSearchHotkey)
                {
                    Focus();
                }
            };
            searchControls.Children.Add(_globalSearchHotkeyBtn);

            _clearGlobalSearchHotkeyBtn = FluentTheme.CreateIconButton("\uE711", "Clear global search shortcut", size: 28, iconSize: 10);
            _clearGlobalSearchHotkeyBtn.Margin = new Thickness(6, 0, 0, 0);
            _clearGlobalSearchHotkeyBtn.Click += (_, __) =>
            {
                if (_configService.Current != null)
                {
                    _isRecordingGlobalSearchHotkey = false;
                    _configService.Current.GlobalSearchHotkey = string.Empty;
                    _configService.Save(notify: false);
                    SyncAllHotkeys();
                    RefreshFullUi();
                }
            };
            searchControls.Children.Add(_clearGlobalSearchHotkeyBtn);

            panel.Children.Add(CreateSettingsCard(
                "\uE721",
                L.T("settings.search.title"),
                L.T("settings.search.desc"),
                searchControls));

            // --- PROFILES ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.profiles")));

            var profilesCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 12),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var profilesStack = new StackPanel();
            var profilesHeaderGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            profilesHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            profilesHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var profilesIcon = FluentTheme.CreateFluentIcon("\uE77B", 16, FluentTheme.TextSecondary);
            profilesIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            Grid.SetColumn(profilesIcon, 0);
            profilesHeaderGrid.Children.Add(profilesIcon);

            var profilesTitleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            profilesTitleStack.Children.Add(new TextBlock
            {
                Text = L.T("settings.profiles.title"),
                FontSize = 13.5,
                Foreground = FluentTheme.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            });
            profilesTitleStack.Children.Add(new TextBlock
            {
                Text = L.T("settings.profiles.desc"),
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(profilesTitleStack, 1);
            profilesHeaderGrid.Children.Add(profilesTitleStack);
            profilesStack.Children.Add(profilesHeaderGrid);

            _profilesWrapPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(30, 0, 0, 6)
            };
            profilesStack.Children.Add(_profilesWrapPanel);

            var saveProfileBtn = FluentTheme.CreateButton(L.T("settings.profiles.saveCurrent"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE74E");
            saveProfileBtn.HorizontalAlignment = HorizontalAlignment.Left;
            saveProfileBtn.Margin = new Thickness(30, 2, 0, 2);
            saveProfileBtn.Click += SaveCurrentAsProfile_Click;
            profilesStack.Children.Add(saveProfileBtn);

            profilesCard.Child = profilesStack;
            panel.Children.Add(profilesCard);

            // --- SYSTEM & INTEGRATION ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.system")));

            _startupToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _startupToggle.Checked += GlobalSetting_Changed;
            _startupToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE7E8",
                L.T("settings.startup.title"),
                L.T("settings.startup.desc"),
                _startupToggle));

            _minimizeToTrayToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _minimizeToTrayToggle.Checked += GlobalSetting_Changed;
            _minimizeToTrayToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE75B",
                L.T("settings.minimizeToTray.title"),
                L.T("settings.minimizeToTray.desc"),
                _minimizeToTrayToggle));

            _explorerContextMenuToggle = FluentTheme.CreateToggleCheckBox(null, false);
            _explorerContextMenuToggle.Checked += GlobalSetting_Changed;
            _explorerContextMenuToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uEC50",
                L.T("settings.explorerMenu.title"),
                L.T("settings.explorerMenu.desc"),
                _explorerContextMenuToggle));

            // --- BACKUP & SYNC ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.backupSync")));

            // Backup & Restore card (2-row layout so buttons never squeeze the description text)
            var backupCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 12),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var backupStack = new StackPanel();
            var backupHeaderGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            backupHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            backupHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var backupIcon = FluentTheme.CreateFluentIcon("\uE896", 16, FluentTheme.TextSecondary);
            backupIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            Grid.SetColumn(backupIcon, 0);
            backupHeaderGrid.Children.Add(backupIcon);

            var backupTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            backupTextStack.Children.Add(new TextBlock
            {
                Text = L.T("settings.backup.title"),
                FontSize = 13.5,
                Foreground = FluentTheme.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            });
            backupTextStack.Children.Add(new TextBlock
            {
                Text = L.T("settings.backup.desc"),
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(backupTextStack, 1);
            backupHeaderGrid.Children.Add(backupTextStack);
            backupStack.Children.Add(backupHeaderGrid);

            var backupButtons = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(30, 0, 0, 0)
            };
            var exportBinsBtn = FluentTheme.CreateButton(L.T("settings.backup.export"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uEDE1");
            exportBinsBtn.Margin = new Thickness(0, 0, 8, 4);
            exportBinsBtn.Click += ExportBinsBackup_Click;
            backupButtons.Children.Add(exportBinsBtn);

            var importBinsBtn = FluentTheme.CreateButton(L.T("settings.backup.import"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE896");
            importBinsBtn.Margin = new Thickness(0, 0, 8, 4);
            importBinsBtn.Click += ImportBinsBackup_Click;
            backupButtons.Children.Add(importBinsBtn);

            var autoBackupBtn = FluentTheme.CreateButton(L.T("settings.backup.autoBackups"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE81C");
            autoBackupBtn.Margin = new Thickness(0, 0, 0, 4);
            autoBackupBtn.ToolTip = "Restore one of the last 5 automatic configuration snapshots";
            autoBackupBtn.Click += RestoreAutoBackup_Click;
            backupButtons.Children.Add(autoBackupBtn);

            backupStack.Children.Add(backupButtons);
            backupCard.Child = backupStack;
            panel.Children.Add(backupCard);

            // Cloud Sync Folder card
            var syncCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var syncGrid = new Grid();
            syncGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            syncGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            syncGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var syncIcon = FluentTheme.CreateFluentIcon("\uE753", 16, FluentTheme.TextSecondary);
            syncIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            Grid.SetColumn(syncIcon, 0);
            syncGrid.Children.Add(syncIcon);

            var syncTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            syncTextStack.Children.Add(new TextBlock
            {
                Text = L.T("settings.sync.title"),
                FontSize = 13.5,
                Foreground = FluentTheme.TextPrimary
            });
            _syncFolderStatusText = new TextBlock
            {
                Text = $"Local storage: {_configService.AppDataFolder}",
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 16, 0)
            };
            syncTextStack.Children.Add(_syncFolderStatusText);
            Grid.SetColumn(syncTextStack, 1);
            syncGrid.Children.Add(syncTextStack);

            var syncButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chooseSyncBtn = FluentTheme.CreateButton(L.T("settings.sync.chooseFolder"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE8B7");
            chooseSyncBtn.Click += ChooseSyncFolder_Click;
            syncButtons.Children.Add(chooseSyncBtn);

            _resetSyncFolderBtn = FluentTheme.CreateButton("Reset", padding: new Thickness(10, 6, 11, 6));
            _resetSyncFolderBtn.Margin = new Thickness(8, 0, 0, 0);
            _resetSyncFolderBtn.Visibility = Visibility.Collapsed;
            _resetSyncFolderBtn.Click += ResetSyncFolder_Click;
            syncButtons.Children.Add(_resetSyncFolderBtn);

            Grid.SetColumn(syncButtons, 2);
            syncGrid.Children.Add(syncButtons);
            syncCard.Child = syncGrid;
            panel.Children.Add(syncCard);

            // --- PRIVACY ---
            panel.Children.Add(CreateSettingsSectionHeader(L.T("settings.section.privacy")));

            _sendDiagnosticsToggle = FluentTheme.CreateToggleCheckBox(null, true);
            _sendDiagnosticsToggle.Checked += GlobalSetting_Changed;
            _sendDiagnosticsToggle.Unchecked += GlobalSetting_Changed;
            panel.Children.Add(CreateSettingsCard(
                "\uE9D9",
                L.T("settings.privacy.title"),
                L.T("settings.privacy.desc"),
                _sendDiagnosticsToggle));

            scroll.Content = panel;
            return scroll;
        }

        private Border CreateSettingsCard(string glyph, string title, string description, UIElement rightControl)
        {
            var card = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = FluentTheme.CreateFluentIcon(glyph, 16, FluentTheme.TextSecondary);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                Foreground = FluentTheme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 16, 0)
            });
            textStack.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                Foreground = FluentTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 16, 0)
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            rightControl.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            Grid.SetColumn(rightControl, 2);
            grid.Children.Add(rightControl);

            card.Child = grid;
            return card;
        }

        private void SetTaskbarHoverAction(int mode)
        {
            if (_configService.Current == null)
                return;

            _configService.Current.HoverToOpenFlyout = mode == 2;
            _configService.Current.ShowRunningPeekOnHover = mode == 1;
            _configService.Save(notify: false);
            SyncHoverActionSegmentVisuals();
        }

        private void SyncHoverActionSegmentVisuals()
        {
            if (_configService.Current == null)
                return;

            int mode = _configService.Current.HoverToOpenFlyout
                ? 2
                : (_configService.Current.ShowRunningPeekOnHover ? 1 : 0);

            if (_hoverActionOffBtn != null && _hoverActionOffText != null)
                ApplySegmentVisual(_hoverActionOffBtn, _hoverActionOffText, mode == 0);
            if (_hoverActionPeekBtn != null && _hoverActionPeekText != null)
                ApplySegmentVisual(_hoverActionPeekBtn, _hoverActionPeekText, mode == 1);
            if (_hoverActionFlyoutBtn != null && _hoverActionFlyoutText != null)
                ApplySegmentVisual(_hoverActionFlyoutBtn, _hoverActionFlyoutText, mode == 2);

            UpdateHoverDependentControlsEnabled(mode);
        }

        private void SetPeekStyle(BinPeekStyle style)
        {
            if (_configService.Current == null)
                return;

            _configService.Current.PeekStyle = style;
            _configService.Current.ShowLiveWindowThumbnails = style != BinPeekStyle.List;
            _configService.Save(notify: false);
            SyncPeekStyleSegmentVisuals();
        }

        private void SyncPeekStyleSegmentVisuals()
        {
            if (_configService.Current == null)
                return;

            BinPeekStyle style = _configService.Current.PeekStyle;
            if (_peekListBtn != null && _peekListText != null)
                ApplySegmentVisual(_peekListBtn, _peekListText, style == BinPeekStyle.List);
            if (_peekCardsBtn != null && _peekCardsText != null)
                ApplySegmentVisual(_peekCardsBtn, _peekCardsText, style == BinPeekStyle.Cards);
            if (_peekSplitBtn != null && _peekSplitText != null)
                ApplySegmentVisual(_peekSplitBtn, _peekSplitText, style == BinPeekStyle.Split);
        }

        private void UpdateHoverDependentControlsEnabled(int hoverMode)
        {
            bool peekEnabled = hoverMode == 1;
            if (_peekStyleCard != null)
            {
                _peekStyleCard.IsEnabled = peekEnabled;
                _peekStyleCard.Opacity = peekEnabled ? 1.0 : 0.45;
            }

            bool anyHover = hoverMode != 0;
            if (_hoverDelayCard != null)
            {
                _hoverDelayCard.IsEnabled = anyHover;
                _hoverDelayCard.Opacity = anyHover ? 1.0 : 0.45;
            }
        }

        private void UpdateStashDependentControlsEnabled(bool stashEnabled)
        {
            if (_stashPlacementCard != null)
            {
                _stashPlacementCard.IsEnabled = stashEnabled;
                _stashPlacementCard.Opacity = stashEnabled ? 1.0 : 0.45;
            }
            if (_stashClearOnDragCard != null)
            {
                _stashClearOnDragCard.IsEnabled = stashEnabled;
                _stashClearOnDragCard.Opacity = stashEnabled ? 1.0 : 0.45;
            }
        }

        private Border CreateFooterNavRow(
            string glyph,
            Brush iconBrush,
            string labelText,
            WorkspacePane targetPane,
            out Border pillBorder)
        {
            var row = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(0, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand
            };

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            pillBorder = new Border
            {
                Width = 3,
                Height = 16,
                CornerRadius = new CornerRadius(1.5),
                Background = FluentTheme.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Hidden
            };
            Grid.SetColumn(pillBorder, 0);
            rowGrid.Children.Add(pillBorder);

            var icon = FluentTheme.CreateFluentIcon(glyph, 14.5, iconBrush);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 11, 0));
            Grid.SetColumn(icon, 1);
            rowGrid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = labelText,
                FontSize = 13,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 2);
            rowGrid.Children.Add(label);

            row.Child = rowGrid;
            row.MouseEnter += (_, __) =>
            {
                if (_activePane != targetPane)
                    row.Background = FluentTheme.SubtleHoverBg;
            };
            row.MouseLeave += (_, __) =>
            {
                if (_activePane != targetPane)
                    row.Background = Brushes.Transparent;
            };
            row.MouseLeftButtonUp += (_, __) =>
            {
                _editingItemId = null;
                _activePane = targetPane;
                RefreshFullUi();
            };

            return row;
        }

        private ScrollViewer BuildDonateView()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed
            };

            var panel = new StackPanel
            {
                Margin = new Thickness(32, 26, 32, 24)
            };

            panel.Children.Add(new TextBlock
            {
                Text = "Donate",
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            panel.Children.Add(new TextBlock
            {
                Text = "Bins is free to use. If it helps keep your Windows 11 taskbar organized, consider supporting Piyush Agade's development with a tip.",
                FontSize = 13,
                Foreground = FluentTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 20)
            });

            panel.Children.Add(CreatePaymentMethodCard(
                badgeSymbol: "$",
                badgeFgHex: "#00D632",
                badgeBgHex: "#1E00D632",
                badgeBorderHex: "#4500D632",
                serviceName: "Cash App",
                handle: "$piyushagade",
                webUrl: "https://cash.app/$piyushagade",
                isPrimaryAction: true));

            panel.Children.Add(CreatePaymentMethodCard(
                badgeSymbol: "V",
                badgeFgHex: "#38A8FF",
                badgeBgHex: "#1E008CFF",
                badgeBorderHex: "#45008CFF",
                serviceName: "Venmo",
                handle: "@piyushagade",
                webUrl: "https://venmo.com/u/piyushagade",
                isPrimaryAction: true));

            scroll.Content = panel;
            return scroll;
        }

        private Border CreatePaymentMethodCard(
            string badgeSymbol,
            string badgeFgHex,
            string badgeBgHex,
            string badgeBorderHex,
            string serviceName,
            string handle,
            string webUrl,
            bool isPrimaryAction)
        {
            var card = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(8),
                Background = FluentTheme.BrushFromHex(badgeBgHex),
                BorderBrush = FluentTheme.BrushFromHex(badgeBorderHex),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = badgeSymbol,
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = FluentTheme.BrushFromHex(badgeFgHex),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = serviceName,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary
            });
            textStack.Children.Add(new TextBlock
            {
                Text = handle,
                FontSize = 13,
                Foreground = FluentTheme.AccentBrush,
                Margin = new Thickness(0, 2, 16, 0)
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var copyBtn = FluentTheme.CreateButton("Copy", padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE8C8");
            copyBtn.Margin = new Thickness(0, 0, 8, 0);
            copyBtn.ToolTip = $"Copy {handle} to clipboard";
            copyBtn.Click += (_, __) =>
            {
                try
                {
                    Clipboard.SetText(handle);
                    if (copyBtn.Content is StackPanel sp && sp.Children.Count >= 2 &&
                        sp.Children[0] is TextBlock glyphTb && sp.Children[1] is TextBlock labelTb)
                    {
                        glyphTb.Text = "\uE73E";
                        glyphTb.Foreground = FluentTheme.SuccessBrush;
                        labelTb.Text = "Copied";

                        var resetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                        resetTimer.Tick += (ts, te) =>
                        {
                            resetTimer.Stop();
                            glyphTb.Text = "\uE8C8";
                            glyphTb.Foreground = FluentTheme.TextPrimary;
                            labelTb.Text = "Copy";
                        };
                        resetTimer.Start();
                    }
                }
                catch { }
            };
            actions.Children.Add(copyBtn);

            var openBtn = FluentTheme.CreateButton($"Open {serviceName}", isPrimary: isPrimaryAction, padding: new Thickness(12, 6, 13, 6), iconGlyph: "\uE8A7");
            openBtn.ToolTip = webUrl;
            openBtn.Click += (_, __) => OpenExternalUrl(webUrl);
            actions.Children.Add(openBtn);

            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);

            card.Child = grid;
            return card;
        }

        private sealed class ReleaseNotesEntry
        {
            public string Version;
            public string Headline;
            public bool IsLatest;
            public string[] Highlights;
        }

        private ScrollViewer BuildWhatsNewView()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed
            };

            var panel = new StackPanel
            {
                Margin = new Thickness(32, 26, 32, 28)
            };

            panel.Children.Add(new TextBlock
            {
                Text = L.T("nav.whatsNew"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });

            panel.Children.Add(new TextBlock
            {
                Text = L.T("whatsNew.subtitle"),
                FontSize = 13,
                Foreground = FluentTheme.TextSecondary,
                Margin = new Thickness(0, 0, 0, 18)
            });

            var releases = new[]
            {
                new ReleaseNotesEntry
                {
                    Version = "v1.9.6",
                    Headline = "Taskbar Hover Preview & Flyout Fix",
                    IsLatest = true,
                    Highlights = new[]
                    {
                        "Fixed clicking Windows 11 taskbar hover thumbnail previews, Quick Settings, or Notification Center from falsely restoring hidden binned apps to the taskbar."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.5",
                    Headline = "Polished Update Dialog, Shortcut Auto-Repair & Taskbar Fixes",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Redesigned the in-app Update Available dialog to render clean formatted release notes and a compact VirusTotal verification badge with a direct report link.",
                        "Automatically repairs stale pinned taskbar/Start Menu shortcuts and cross-profile Jump Lists whenever Bins.exe is moved or updated.",
                        "Fixed Windows 11 taskbar hover previews and flyouts falsely triggering Alt+Tab window restoration, localized Omni-Search across all 9 languages, and cleaned up legacy Inno Setup uninstall entries on upgrade."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.4",
                    Headline = "New Single-Screen Fluent Installer & Wake/Unlock Taskbar Fix",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Replaced the legacy wizard with a sleek, 900 KB single-screen frameless dark WPF installer & uninstaller (full silent & 1-click auto-updater support).",
                        "Added session unlock and sleep/resume hooks plus periodic taskbar re-assertion so binned apps stay cleanly tucked inside their Bin after waking or badge updates."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.3",
                    Headline = "Taskbar Pin Guide & What's New Localization",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Localized the 'Pin Bin to Taskbar' guide dialog, 'How to pin' controls, and What's New labels across all 9 built-in languages."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.2",
                    Headline = "Dedicated Mouse Hook Thread & Async Explorer Sync",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Moved the Shelf low-level mouse hook onto a dedicated Win32 message-pump thread to eliminate any mouse stutter during UI activity.",
                        "Moved File Explorer open-folder enumeration off the UI thread with background caching for smoother, stutter-free running-app taskbar syncing."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.1",
                    Headline = "Flyout Anchor Indicator, Hover Delay & Auto-Hide Polish",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added a subtle accent anchor indicator pill along the flyout edge aligned with its pinned taskbar Bin icon (configurable in Settings).",
                        "Added configurable hover delay (100–800 ms) and further auto-hide taskbar, Stash widget, and running-indicator overlay reliability fixes across all 9 languages."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.9.0",
                    Headline = "1-Click In-App Auto-Updater, Multi-Monitor & Auto-Hide Taskbar",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added a built-in 1-click Auto-Updater with a Fluent download progress dialog so you can update Bins directly inside the app.",
                        "Added full multi-monitor taskbar support (primary + all secondary taskbars) and auto-hide taskbar awareness for Bin flyouts, hover peeks, and running-app indicators.",
                        "Improved cloud backup & sync reliability."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.8.3",
                    Headline = "Localization & Dialog Polish",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Localized remaining dialog placeholders, Delete Bin confirmation prompts, and Taskbar picker labels across all 9 languages, with Fluent theme and launcher refinements."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.8.2",
                    Headline = "Complete Dialog Localization & Reorganized Settings",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Completed 9-language localization across Bin Flyout options, About, Add/Edit URL, Quick Text Snippet, and Item Properties dialogs.",
                        "Reorganized Settings into clearer grouped sections (Appearance, Taskbar & Flyouts, Stash Drop Tray, Search & Shortcuts, Bin Profiles, System & Integration)."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.8.1",
                    Headline = "Shelf Context Menu & Click-Outside Fix",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Fixed an issue where interacting with a Shelf item's context menu or invoking 'Show more options' could prematurely dismiss the Shelf cascade."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.8.0",
                    Headline = "Taskbar Stash — Drag & Drop File Holding Shelf",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Introduced Stash — a built-in taskbar dropzone widget (placed on the Left or Next to System Tray) for temporarily holding files, folders, and pasted screenshots (Ctrl+V).",
                        "Drag all stashed items together into any app or folder, copy full paths, send items straight into any Bin, or auto-clear on drag-out — fully localized in all 9 languages."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.8",
                    Headline = "Complete 9-Language Localization for Shelf & Context Menus",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Extended full localization across all 9 languages (EN, DE, ES, FR, HI, JA, KO, PL, ZH) to cover Shelf settings, Bin tile context menus, and flyout actions."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.7",
                    Headline = "Shelf Context Menu & Cascade Stability",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Prevented Shelf hover submenus from switching selection while a context menu is open across cascaded menus, and fixed 'Show more options' dismissal timing."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.6",
                    Headline = "Reliable Alt+Tab / Win+Tab Detection",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Fixed false Alt+Tab / Win+Tab switcher restores on plain Tab presses when 'Keep open apps inside their Bin' is enabled, using authoritative kernel modifier flags and explicit key-hold tracking."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.5",
                    Headline = "Polish Language Support (Polski)",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added full Polish (Polski) UI localization, expanding Bins to 9 built-in languages selectable from Settings and the first-run Language Picker."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.4",
                    Headline = "Compact Windows 11-Style Tile Context Menus",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Redesigned the Bin tile right-click menu into 3 crisp groups (Window & Launch, File & Shell, Tile Management) with a compact Windows 11-style bottom icon toolbar for Rename, Change icon, Move earlier/later, and Properties.",
                        "Aligned Shelf's item context menu to match the same group ordering and visual separators."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.3",
                    Headline = "Dark-Themed Shell Context Menu & Inline Rename",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Native Windows Explorer shell context menus in Shelf and Bin flyouts now follow Windows Dark / Light mode automatically.",
                        "Added inline Rename support directly from the shell context menu alongside improved Win32 menu focus, dismissal, and async command invocation."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.2",
                    Headline = "Native Shell Context Menu, Custom Commands & PiP Filtering",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added native Windows Explorer shell right-click context menu (IContextMenu) support for files and folders directly inside Shelf and Bin flyouts.",
                        "Added 'Custom Command / App...' creation and an 'Edit properties after adding' option in the app picker.",
                        "Added configurable Shelf menu max width (260–800 px) and ignored floating browser Picture-in-Picture overlays in taskbar running-app tracking."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.1",
                    Headline = "Rock-Solid Taskbar Running Indicators",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Fixed intermittent taskbar running-app indicator dropouts via improved UIA taskbar rect merging, Z-order hooks/guards, and Windows 11 XAML shell window exclusions."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.7.0",
                    Headline = "Multi-Language UI, Fluent Tray Menu & Window Persistence",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added full multi-language UI (i18n) supporting English, German, Spanish, French, Hindi, Japanese, Korean, and Chinese, plus a first-run Language Picker dialog.",
                        "Replaced the system tray context menu with a custom Windows 11 Fluent tray menu with live theme support.",
                        "Added window placement persistence so Bins Manager remembers its size and position across launches."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.6.0",
                    Headline = "Cursor-Triggered Shelf Launcher",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Introduced Shelf — a cursor-triggered launcher menu that opens anywhere under your pointer via Middle-click / Mouse 4 / Mouse 5 (with optional Ctrl/Alt/Shift modifiers) or a global hotkey.",
                        "Supports both cascading vertical List mode (with hover submenus for Bins and live Folders) and compact Grid mode.",
                        "Customize per-Bin placement (Submenu, Top-level, or Bottom Bar) with configurable columns, rows, icon size, density, and label visibility."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.14",
                    Headline = "Instant Taskbar Tooltip Suppression & Portable ZIP Releases",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Upgraded Windows 11 taskbar tooltip & thumbnail suppression to event-driven hooks (EVENT_OBJECT_SHOW / EVENT_OBJECT_UNCLOAKED) for instant, flicker-free flyouts and hover peeks.",
                        "Added Portable ZIP releases alongside the Inno Setup installer, with both artifacts automatically scanned by VirusTotal."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.13",
                    Headline = "Crisper Tile Spacing & Automated VirusTotal Verification",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Preserved a crisp 5 px minimum gutter between adjacent flyout tiles even at 0 px item padding, with tighter outer flyout margins.",
                        "Added automated VirusTotal scanning on every GitHub release with public scan reports included in release notes."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.12",
                    Headline = "Icon-Only Tiles & Taskbar-Centered Flyouts",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added an Item labels toggle per Bin to hide text labels inside the flyout for a clean icon-only grid (hover tooltips still show item names).",
                        "Clicking a pinned Bin now centers the flyout directly above the pinned taskbar icon instead of the cursor position."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.11",
                    Headline = "What's New & Release History",
                    IsLatest = false,
                    Highlights = new[]
                    {
                        "Added a dedicated What's New sidebar view in Bins Manager with release-by-release feature highlights."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.10",
                    Headline = "Taskbar Picker & Faster App Discovery",
                    Highlights = new[]
                    {
                        "Added \"Add from Taskbar\" picker to import pinned and running taskbar apps and folders directly into a Bin.",
                        "Rebuilt the Start Menu & Store App Picker with UI virtualization, a 45-second discovery cache, and background async icon loading.",
                        "Refreshed the high-resolution app icon and refined flyout & theme styling."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.9",
                    Headline = "Fluent Fanned-Stack App Icon",
                    Highlights = new[]
                    {
                        "Introduced a calm Windows 11 Fluent fanned-stack app icon across the taskbar, system tray, and About view.",
                        "Improved high-DPI icon rendering for app and tray icons."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.8",
                    Headline = "Navigation Cleanup",
                    Highlights = new[]
                    {
                        "Streamlined sidebar navigation and simplified the About Bins page."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.7",
                    Headline = "Update Checker & UI Refinements",
                    Highlights = new[]
                    {
                        "Added automatic background update checking and privacy-friendly anonymous usage counters.",
                        "Polished Bin Manager, Flyout, and Omni-Search visuals."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.6",
                    Headline = "Live Centered-Taskbar Tracking",
                    Highlights = new[]
                    {
                        "Tracked centered Windows 11 taskbar button shifts in real time so indicator dots and hover peek stay perfectly aligned.",
                        "Decoupled Icon Backplate from Bin accent tint for independent customization."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.4",
                    Headline = "Memory & Idle CPU Optimization",
                    Highlights = new[]
                    {
                        "Eliminated UIA COM and GDI bitmap leaks, cached taskbar pin lookups, and switched MainWindow to lazy initialization.",
                        "Fixed Windows 11 taskbar UIA rect lookup for indicator dots and hover peek."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.1 – v1.5.3",
                    Headline = "Backplate Sizing & Padding",
                    Highlights = new[]
                    {
                        "Enlarged backplate Bins and sub-icons to match unplated Bin footprints with balanced 9px inner padding.",
                        "Updated About Bins with the official website link."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.5.0",
                    Headline = "Profiles, Explorer Menu & Appearance Controls",
                    Highlights = new[]
                    {
                        "Added Bin Profiles (Work, Dev, Gaming) with 1-click and CLI switching (Bins.exe --profile <name>).",
                        "Added per-user File Explorer \"Add to Bin\" right-click context menu (no admin required).",
                        "Added Broken Link & Duplicate Health Checker with 1-click Relocate.",
                        "Added Flyout Appearance Controls: Acrylic, Mica, or Solid backdrops, surface opacity slider, and tile icon scaling.",
                        "Added Inno Setup installer and WinGet manifest packaging."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.4.0 – v1.4.6",
                    Headline = "Omni-Search, Smart Live Folders & Running Indicators",
                    Highlights = new[]
                    {
                        "Added Global Cross-Bin Omni-Search (Ctrl+Alt+Space), Smart Live Folders, Category Tabs, and 7 Windows 11 accent tints.",
                        "Added built-in System, Media & Utility tiles, Quick Text Snippets, Item Properties, and staggered Open Workspace launches.",
                        "Added native taskbar running dots/active pill, Acrylic hover peek strip, unread badge parsing, and Keep open apps inside their Bin while preserving Alt+Tab, Win+Tab, and Snap Assist."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.3.0",
                    Headline = "Drag-and-Drop Power Workflows & Themes",
                    Highlights = new[]
                    {
                        "Added drag files onto tiles, drag-hover pop-open, drag-and-drop reordering & cross-Bin moves, and Quick Folder Peek.",
                        "Added Microsoft Store / UWP app support, per-Bin global hotkeys, Hover-to-Open mode, Dark / Light / System themes, and .bins archive backup & cloud sync."
                    }
                },
                new ReleaseNotesEntry
                {
                    Version = "v1.2.0",
                    Headline = "Native Windows 11 Jump Lists",
                    Highlights = new[]
                    {
                        "Added Windows 11 Taskbar Jump Lists (ICustomDestinationList) and sidebar Bin context menus."
                    }
                }
            };

            foreach (var rel in releases)
            {
                var card = new Border
                {
                    Background = FluentTheme.CardBg,
                    BorderBrush = FluentTheme.CardBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(18, 14, 18, 14),
                    Margin = new Thickness(0, 0, 0, 10)
                };

                var cardStack = new StackPanel();

                var headerDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var leftHeader = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                leftHeader.Children.Add(new TextBlock
                {
                    Text = rel.Version,
                    FontFamily = FluentTheme.DisplayFont,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = FluentTheme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                });

                if (rel.IsLatest)
                {
                    leftHeader.Children.Add(new Border
                    {
                        Background = FluentTheme.AccentBrush,
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(8, 2, 8, 2),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = L.T("whatsNew.latest"),
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = FluentTheme.AccentInkBrush
                        }
                    });
                }

                var headlineText = new TextBlock
                {
                    Text = rel.Headline,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = FluentTheme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(headlineText, Dock.Right);
                headerDock.Children.Add(headlineText);
                headerDock.Children.Add(leftHeader);
                cardStack.Children.Add(headerDock);

                foreach (var item in rel.Highlights)
                {
                    var row = new Grid { Margin = new Thickness(0, 2.5, 0, 2.5) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var bullet = new Border
                    {
                        Width = 5,
                        Height = 5,
                        CornerRadius = new CornerRadius(2.5),
                        Background = FluentTheme.AccentBrush,
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(2, 6.5, 0, 0)
                    };
                    Grid.SetColumn(bullet, 0);
                    row.Children.Add(bullet);

                    var text = new TextBlock
                    {
                        Text = item,
                        FontSize = 12.5,
                        Foreground = FluentTheme.TextSecondary,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 18
                    };
                    Grid.SetColumn(text, 1);
                    row.Children.Add(text);

                    cardStack.Children.Add(row);
                }

                card.Child = cardStack;
                panel.Children.Add(card);
            }

            scroll.Content = panel;
            return scroll;
        }

        private ScrollViewer BuildAboutView()
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed
            };

            var panel = new StackPanel
            {
                Margin = new Thickness(32, 26, 32, 24)
            };

            panel.Children.Add(new TextBlock
            {
                Text = L.T("nav.about"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 18)
            });

            // Hero identity card
            var heroCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(18, 16, 18, 16),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var appIconTile = new Border
            {
                Width = 48,
                Height = 48,
                Background = FluentTheme.BrushFromHex("#14FFFFFF"),
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var appImg = new Image
            {
                Source = IconService.GetAppIconBitmapSource()
            };
            RenderOptions.SetBitmapScalingMode(appImg, BitmapScalingMode.HighQuality);
            appIconTile.Child = appImg;
            Grid.SetColumn(appIconTile, 0);
            heroGrid.Children.Add(appIconTile);

            var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = L.T("app.fullName"),
                FontFamily = FluentTheme.DisplayFont,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            var versionBadge = new Border
            {
                Background = FluentTheme.BrushFromHex("#18FFFFFF"),
                BorderBrush = FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 1, 7, 2),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = AppVersion.Display,
                    FontSize = 11.5,
                    Foreground = FluentTheme.TextSecondary
                }
            };
            titleRow.Children.Add(versionBadge);
            heroText.Children.Add(titleRow);

            heroText.Children.Add(new TextBlock
            {
                Text = L.T("app.tagline"),
                FontSize = 12.5,
                Foreground = FluentTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 16, 0)
            });
            Grid.SetColumn(heroText, 1);
            heroGrid.Children.Add(heroText);

            var heroActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var checkUpdateBtn = FluentTheme.CreateButton(L.T("update.checkForUpdates"), padding: new Thickness(11, 6, 12, 6), iconGlyph: "\uE72C");
            checkUpdateBtn.Click += CheckForUpdates_Click;
            heroActions.Children.Add(checkUpdateBtn);

            var supportBtn = FluentTheme.CreateButton("Donate", padding: new Thickness(12, 6, 13, 6), iconGlyph: "\uEB51");
            supportBtn.Visibility = Visibility.Collapsed;
            supportBtn.Click += (_, __) =>
            {
                _activePane = WorkspacePane.Donate;
                RefreshFullUi();
            };
            heroActions.Children.Add(supportBtn);

            Grid.SetColumn(heroActions, 2);
            heroGrid.Children.Add(heroActions);

            heroCard.Child = heroGrid;
            panel.Children.Add(heroCard);

            // Details card (WinUI 3 grouped rows)
            var detailsCard = new Border
            {
                Background = FluentTheme.CardBg,
                BorderBrush = FluentTheme.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6)
            };
            var detailsStack = new StackPanel();
            detailsStack.Children.Add(CreateAboutDetailRow(L.T("about.author"), "Piyush Agade", showTopDivider: false));
            detailsStack.Children.Add(CreateAboutWebsiteRow());
            detailsStack.Children.Add(CreateAboutDetailRow(L.T("about.architecture"), "Windows 11 x64  •  WPF & Win32 Shell / DWM Interop", showTopDivider: true));
            detailsStack.Children.Add(CreateAboutDataFolderRow());
            detailsCard.Child = detailsStack;
            panel.Children.Add(detailsCard);

            scroll.Content = panel;
            return scroll;
        }

        private UIElement CreateAboutWebsiteRow()
        {
            var wrapper = new StackPanel();
            wrapper.Children.Add(new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush
            });

            var grid = new Grid { Margin = new Thickness(18, 10, 18, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock
            {
                Text = L.T("about.website"),
                FontSize = 13,
                Foreground = FluentTheme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            var urlText = new TextBlock
            {
                Text = BackupSyncService.WebsiteUrl,
                FontSize = 12.5,
                Foreground = FluentTheme.AccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0),
                Cursor = Cursors.Hand
            };
            urlText.MouseLeftButtonUp += (_, __) => OpenExternalUrl(BackupSyncService.WebsiteUrl);
            Grid.SetColumn(urlText, 1);
            grid.Children.Add(urlText);

            var openSiteBtn = FluentTheme.CreateButton(L.T("about.openWebsite"), padding: new Thickness(10, 5, 11, 5), iconGlyph: "\uE8A7");
            openSiteBtn.Click += (_, __) => OpenExternalUrl(BackupSyncService.WebsiteUrl);
            Grid.SetColumn(openSiteBtn, 2);
            grid.Children.Add(openSiteBtn);

            wrapper.Children.Add(grid);
            return wrapper;
        }

        private UIElement CreateAboutDetailRow(string label, string value, bool showTopDivider)
        {
            var wrapper = new StackPanel();
            if (showTopDivider)
            {
                wrapper.Children.Add(new Border
                {
                    Height = 1,
                    Background = FluentTheme.DividerBrush
                });
            }

            var grid = new Grid { Margin = new Thickness(18, 12, 18, 12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lbl = new TextBlock
            {
                Text = label,
                FontSize = 13,
                Foreground = FluentTheme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            var val = new TextBlock
            {
                Text = value,
                FontSize = 13,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(val, 1);
            grid.Children.Add(val);

            wrapper.Children.Add(grid);
            return wrapper;
        }

        private UIElement CreateAboutDataFolderRow()
        {
            var wrapper = new StackPanel();
            wrapper.Children.Add(new Border
            {
                Height = 1,
                Background = FluentTheme.DividerBrush
            });

            var grid = new Grid { Margin = new Thickness(18, 10, 18, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock
            {
                Text = L.T("about.configFolder"),
                FontSize = 13,
                Foreground = FluentTheme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            _aboutDataFolderPathText = new TextBlock
            {
                Text = _configService.AppDataFolder,
                FontSize = 12.5,
                Foreground = FluentTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(_aboutDataFolderPathText, 1);
            grid.Children.Add(_aboutDataFolderPathText);

            var openFolderBtn = FluentTheme.CreateButton(L.T("about.openFolder"), padding: new Thickness(10, 5, 11, 5), iconGlyph: "\uE8B7");
            openFolderBtn.Click += (_, __) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{_configService.AppDataFolder}\"",
                        UseShellExecute = true
                    });
                }
                catch { }
            };
            Grid.SetColumn(openFolderBtn, 2);
            grid.Children.Add(openFolderBtn);

            wrapper.Children.Add(grid);
            return wrapper;
        }

        private static void OpenExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private void RebuildSidebar()
        {
            _binsListPanel.Children.Clear();
            var bins = _configService.Current?.Bins ?? new List<BinGroup>();

            for (int binIdx = 0; binIdx < bins.Count; binIdx++)
            {
                BinGroup bin = bins[binIdx];
                int capturedBinIdx = binIdx;
                bool isSelected = _activePane == WorkspacePane.Bin && _selectedBin != null &&
                                  string.Equals(bin.Id, _selectedBin.Id, StringComparison.OrdinalIgnoreCase);

                var row = new Border
                {
                    Background = isSelected ? FluentTheme.CardSelectedBg : Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(0, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 2),
                    Cursor = Cursors.Hand,
                    AllowDrop = true
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var pill = new Border
                {
                    Width = 3,
                    Height = 16,
                    CornerRadius = new CornerRadius(1.5),
                    Background = FluentTheme.GetEffectiveAccentBrush(bin.AccentColorHex),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = isSelected ? Visibility.Visible : Visibility.Hidden
                };
                Grid.SetColumn(pill, 0);
                grid.Children.Add(pill);

                var icon = new Image
                {
                    Width = 22,
                    Height = 22,
                    Source = _iconService.CreateBinImageSource(bin),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                Grid.SetColumn(icon, 1);
                grid.Children.Add(icon);

                var nameText = new TextBlock
                {
                    Text = bin.Name,
                    FontSize = 13,
                    FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = FluentTheme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(nameText, 2);
                grid.Children.Add(nameText);

                bool binPinned = ShortcutService.IsBinPinnedOnTaskbar(bin);
                if (bin.IsEnabledOnTaskbar || binPinned)
                {
                    var pinGlyph = FluentTheme.CreateFluentIcon("\uE718", 10.5, binPinned ? FluentTheme.AccentBrush : FluentTheme.TextMuted);
                    pinGlyph.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
                    pinGlyph.SetValue(FrameworkElement.ToolTipProperty, binPinned ? "Pinned on Taskbar" : "On Taskbar");
                    Grid.SetColumn(pinGlyph, 3);
                    grid.Children.Add(pinGlyph);
                }

                row.Child = grid;

                Point? dragStart = null;
                bool dragged = false;

                row.MouseEnter += (_, __) =>
                {
                    if (!isSelected)
                        row.Background = FluentTheme.SubtleHoverBg;
                };
                row.MouseLeave += (_, __) =>
                {
                    if (!isSelected)
                        row.Background = Brushes.Transparent;
                    row.BorderBrush = Brushes.Transparent;
                };
                row.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    dragStart = e.GetPosition(this);
                    dragged = false;
                };
                row.MouseMove += (s, e) =>
                {
                    if (e.LeftButton == MouseButtonState.Pressed && dragStart.HasValue)
                    {
                        Point cur = e.GetPosition(this);
                        if (Math.Abs(cur.X - dragStart.Value.X) > 7 || Math.Abs(cur.Y - dragStart.Value.Y) > 7)
                        {
                            dragged = true;
                            dragStart = null;
                            DragDrop.DoDragDrop(row, new DataObject(ManagerBinDragFormat, capturedBinIdx), DragDropEffects.Move);
                        }
                    }
                };
                row.MouseLeftButtonUp += (_, __) =>
                {
                    dragStart = null;
                    if (dragged)
                    {
                        dragged = false;
                        return;
                    }
                    _isRecordingHotkey = false;
                    _isRecordingGlobalSearchHotkey = false;
                    _editingItemId = null;
                    _activePane = WorkspacePane.Bin;
                    _selectedBin = bin;
                    RefreshFullUi();
                };
                row.MouseRightButtonUp += (s, e) =>
                {
                    _isRecordingHotkey = false;
                    _isRecordingGlobalSearchHotkey = false;
                    _editingItemId = null;
                    _activePane = WorkspacePane.Bin;
                    _selectedBin = bin;
                    RefreshFullUi();
                    OpenSidebarBinContextMenu(row, bin);
                    e.Handled = true;
                };

                // Accept Bin reordering, Item move from right pane, OR external FileDrop directly onto a Bin!
                row.DragOver += (s, e) =>
                {
                    if (e.Data.GetDataPresent(ManagerBinDragFormat))
                    {
                        int fromBinIdx = (int)e.Data.GetData(ManagerBinDragFormat);
                        if (fromBinIdx != capturedBinIdx)
                        {
                            e.Effects = DragDropEffects.Move;
                            row.BorderBrush = FluentTheme.AccentBrush;
                        }
                        else
                        {
                            e.Effects = DragDropEffects.None;
                        }
                        e.Handled = true;
                    }
                    else if (e.Data.GetDataPresent(ManagerItemDragFormat) && _selectedBin != null && !ReferenceEquals(_selectedBin, bin))
                    {
                        e.Effects = DragDropEffects.Move;
                        row.BorderBrush = FluentTheme.AccentBrush;
                        row.Background = FluentTheme.CardSelectedBg;
                        e.Handled = true;
                    }
                    else if (e.Data.GetDataPresent(DataFormats.FileDrop))
                    {
                        e.Effects = DragDropEffects.Copy;
                        row.BorderBrush = FluentTheme.AccentBrush;
                        e.Handled = true;
                    }
                };

                row.DragLeave += (s, e) =>
                {
                    row.BorderBrush = Brushes.Transparent;
                    row.Background = isSelected ? FluentTheme.CardSelectedBg : Brushes.Transparent;
                };

                row.Drop += (s, e) =>
                {
                    row.BorderBrush = Brushes.Transparent;
                    if (e.Data.GetDataPresent(ManagerBinDragFormat))
                    {
                        int fromBinIdx = (int)e.Data.GetData(ManagerBinDragFormat);
                        if (fromBinIdx >= 0 && fromBinIdx < bins.Count && fromBinIdx != capturedBinIdx)
                        {
                            BinGroup moving = bins[fromBinIdx];
                            bins.RemoveAt(fromBinIdx);
                            bins.Insert(capturedBinIdx, moving);
                            _configService.Save(notify: false);
                            JumpListService.SyncManagerJumpList(_configService, _iconService);
                            RefreshFullUi();
                        }
                        e.Handled = true;
                    }
                    else if (e.Data.GetDataPresent(ManagerItemDragFormat) && _selectedBin != null && !ReferenceEquals(_selectedBin, bin))
                    {
                        int itemIdx = (int)e.Data.GetData(ManagerItemDragFormat);
                        MoveItemToAnotherBin(_selectedBin, itemIdx, bin);
                        e.Handled = true;
                    }
                    else if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                             e.Data.GetData(DataFormats.FileDrop) is string[] files &&
                             files.Length > 0)
                    {
                        bool any = false;
                        foreach (string f in files)
                        {
                            if (File.Exists(f) || Directory.Exists(f))
                            {
                                bin.Items.Add(BinItem.FromPath(f));
                                any = true;
                            }
                        }
                        if (any)
                        {
                            bin.IconRevision++;
                            _configService.Save(notify: false);
                            _taskbarManager.RefreshBin(bin);
                            _runningAppsManager?.SyncRunningWindows();
                            _popupWindow.RefreshIfShowing(bin);
                            RefreshFullUi();
                        }
                        e.Handled = true;
                    }
                };

                _binsListPanel.Children.Add(row);
            }

            if (_shelfNavRow != null)
            {
                ApplyFooterNavState(_shelfNavRow, _shelfNavPill, _activePane == WorkspacePane.Shelf);
            }
            ApplyFooterNavState(_donateNavRow, _donateNavPill, _activePane == WorkspacePane.Donate);
            ApplyFooterNavState(_settingsNavRow, _settingsNavPill, _activePane == WorkspacePane.Settings);
            ApplyFooterNavState(_whatsNewNavRow, _whatsNewNavPill, _activePane == WorkspacePane.WhatsNew);
            ApplyFooterNavState(_aboutNavRow, _aboutNavPill, _activePane == WorkspacePane.About);
        }

        private void OpenSidebarBinContextMenu(FrameworkElement anchor, BinGroup bin)
        {
            if (bin == null)
                return;

            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.MousePoint;

            int wsCount = (bin.Items ?? new List<BinItem>())
                .Count(it => it != null && it.IncludeInOpenAll && !BinItem.IsSystemCommand(it.TargetPath));
            if (wsCount > 0)
            {
                string wsCountLabel = wsCount == 1
                    ? L.T("bin.itemCountSingle", wsCount)
                    : L.T("bin.itemCountPlural", wsCount);
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.openWorkspace", wsCountLabel), () =>
                {
                    _ = LauncherService.LaunchBinWorkspaceAsync(bin, _runningAppsManager);
                }, iconGlyph: "\uE8A7"));
                menu.Items.Add(FluentTheme.CreateMenuSeparator());
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.previewFlyout"), () =>
            {
                _selectedBin = bin;
                OpenPopupPreview();
            }, iconGlyph: "\uE8A7"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.flyoutOptionsMenu"), () =>
            {
                _selectedBin = bin;
                _activePane = WorkspacePane.Bin;
                SetFlyoutOptionsOpen(true);
                RefreshFullUi();
            }, iconGlyph: "\uE9E9"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.addItem"), () =>
            {
                OpenBinAndPromptAddItem(bin);
            }, iconGlyph: "\uE710"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.renameBin"), () =>
            {
                _selectedBin = bin;
                _activePane = WorkspacePane.Bin;
                _flyoutOptionsExpanded = false;
                RefreshFullUi();
                _binNameBox?.Focus();
                _binNameBox?.SelectAll();
            }, iconGlyph: "\uE70F"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.changeTaskbarIcon"), () =>
            {
                _selectedBin = bin;
                ChooseCustomIcon_Click(null, null);
            }, iconGlyph: "\uEB9F"));

            menu.Items.Add(FluentTheme.CreateMenuSeparator());

            bool isPinned = ShortcutService.IsBinPinnedOnTaskbar(bin);
            if (isPinned)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.unpinFromTaskbar"), () =>
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        L.T("bin.pinnedOnTaskbar"),
                        $"To remove \"{bin.Name}\" from the taskbar, right-click its icon on your Windows 11 Taskbar and select \"Unpin from taskbar\".",
                        "Got it");
                }, iconGlyph: "\uE77A"));
            }
            else if (bin.IsEnabledOnTaskbar)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.howToPin"), () =>
                {
                    ShowTaskbarPinGuide(bin, forceShow: true);
                }, iconGlyph: "\uE718"));

                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.removeFromTaskbar"), () =>
                {
                    _selectedBin = bin;
                    bin.IsEnabledOnTaskbar = false;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                }, iconGlyph: "\uE77A"));
            }
            else
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addToTaskbar"), () =>
                {
                    _selectedBin = bin;
                    bin.IsEnabledOnTaskbar = true;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                    ShowTaskbarPinGuide(bin, forceShow: false);
                }, iconGlyph: "\uE718"));
            }

            string hideToggleLabel = bin.HideRunningAppsOnTaskbar
                ? "Show open apps separately on taskbar"
                : "Keep open apps inside Bin";
            menu.Items.Add(FluentTheme.CreateMenuItem(hideToggleLabel, () =>
            {
                bin.HideRunningAppsOnTaskbar = !bin.HideRunningAppsOnTaskbar;
                var allBins = _configService.Current?.Bins;
                if (_configService.Current != null && allBins != null && allBins.Count > 0)
                {
                    if (allBins.All(b => b.HideRunningAppsOnTaskbar))
                        _configService.Current.HideRunningAppsOnTaskbar = true;
                    else if (allBins.All(b => !b.HideRunningAppsOnTaskbar))
                        _configService.Current.HideRunningAppsOnTaskbar = false;
                }
                _configService.Save(notify: false);
                _runningAppsManager?.SyncRunningWindows(forceReassert: bin.HideRunningAppsOnTaskbar);
                RefreshFullUi();
            }, iconGlyph: "\uECAA"));

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.exportShortcut"), () =>
            {
                _selectedBin = bin;
                ExportShortcut_Click(null, null);
            }, iconGlyph: "\uE8A7"));

            menu.Items.Add(FluentTheme.CreateMenuSeparator());

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.deleteBin"), () =>
            {
                _selectedBin = bin;
                DeleteSelectedBin_Click(null, null);
            }, isDanger: true, iconGlyph: "\uE74D"));

            menu.IsOpen = true;
        }

        private static void ApplyFooterNavState(Border row, Border pill, bool active)
        {
            if (row != null)
                row.Background = active ? FluentTheme.CardSelectedBg : Brushes.Transparent;
            if (pill != null)
                pill.Visibility = active ? Visibility.Visible : Visibility.Hidden;
        }

        private void RebuildRightPane()
        {
            if (_shelfView != null)
            {
                _shelfView.Visibility = _activePane == WorkspacePane.Shelf ? Visibility.Visible : Visibility.Collapsed;
                if (_activePane == WorkspacePane.Shelf)
                {
                    RebuildShelfBinsList();
                }
            }
            _donateView.Visibility = _activePane == WorkspacePane.Donate ? Visibility.Visible : Visibility.Collapsed;
            _settingsView.Visibility = _activePane == WorkspacePane.Settings ? Visibility.Visible : Visibility.Collapsed;
            _whatsNewView.Visibility = _activePane == WorkspacePane.WhatsNew ? Visibility.Visible : Visibility.Collapsed;
            _aboutView.Visibility = _activePane == WorkspacePane.About ? Visibility.Visible : Visibility.Collapsed;

            if (_activePane != WorkspacePane.Bin)
            {
                _binWorkspaceView.Visibility = Visibility.Collapsed;
                _emptyBinsView.Visibility = Visibility.Collapsed;
                UpdateFlyoutExpanderVisual();
                return;
            }

            if (_selectedBin == null)
            {
                _binWorkspaceView.Visibility = Visibility.Collapsed;
                _emptyBinsView.Visibility = Visibility.Visible;
                UpdateFlyoutExpanderVisual();
                return;
            }

            _emptyBinsView.Visibility = Visibility.Collapsed;
            _binWorkspaceView.Visibility = Visibility.Visible;

            _headerBinIcon.Source = _iconService.CreateBinImageSource(_selectedBin);

            if (_binNameBox.Text != _selectedBin.Name)
            {
                _binNameBox.Text = _selectedBin.Name;
            }

            int count = _selectedBin.Items?.Count ?? 0;
            string itemWord = count == 1
                ? L.T("bin.itemCountSingle", count)
                : L.T("bin.itemCountPlural", count);
            if (!string.IsNullOrWhiteSpace(_selectedBin.LiveFolderPath))
            {
                string liveLeaf = GetFolderLeafLabel(_selectedBin.LiveFolderPath);
                itemWord = count == 0
                    ? $"Live folder: {liveLeaf}"
                    : $"{itemWord}  •  Live: {liveLeaf}";
            }
            bool isPinned = ShortcutService.IsBinPinnedOnTaskbar(_selectedBin);
            if (isPinned)
            {
                _binMetaSubtitle.Text = $"{itemWord}  •  {L.T("bin.pinnedOnTaskbar")}";
                _binMetaSubtitle.ToolTip = "Taskbar position is saved across restarts and hover window preview is disabled";
            }
            else if (_selectedBin.IsEnabledOnTaskbar)
            {
                _binMetaSubtitle.Text = $"{itemWord}  •  {L.T("bin.onTaskbarUnpinned")}";
                _binMetaSubtitle.ToolTip = "Right-click this Bin on your taskbar and select 'Pin to taskbar' so Windows saves its location and hides hover previews.";
            }
            else
            {
                _binMetaSubtitle.Text = itemWord;
                _binMetaSubtitle.ToolTip = null;
            }

            _addToTaskbarBtn.Visibility = (_selectedBin.IsEnabledOnTaskbar || isPinned)
                ? Visibility.Collapsed
                : Visibility.Visible;
            _pinGuideBtn.Visibility = (_selectedBin.IsEnabledOnTaskbar && !isPinned)
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Taskbar icon mode segmented control (inside Floating Flyout Options sidebar)
            BinIconMode iconMode = _selectedBin.IconMode;
            bool isMosaicStyle = iconMode == BinIconMode.GridMosaic || iconMode == BinIconMode.Grid3x3 || iconMode == BinIconMode.FannedStack;
            bool isBadge = iconMode == BinIconMode.BadgeMonogram;
            bool isCustom = iconMode == BinIconMode.CustomIcon;
            ApplySegmentVisual(_gridSegmentBtn, _gridSegmentText, iconMode == BinIconMode.GridMosaic);
            if (_grid3x3SegmentBtn != null) ApplySegmentVisual(_grid3x3SegmentBtn, _grid3x3SegmentText, iconMode == BinIconMode.Grid3x3);
            if (_fannedSegmentBtn != null) ApplySegmentVisual(_fannedSegmentBtn, _fannedSegmentText, iconMode == BinIconMode.FannedStack);
            if (_badgeSegmentBtn != null) ApplySegmentVisual(_badgeSegmentBtn, _badgeSegmentText, isBadge);
            ApplySegmentVisual(_customSegmentBtn, _customSegmentText, isCustom);

            if (_badgeTextRowWrapper != null)
            {
                _badgeTextRowWrapper.Visibility = isBadge ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_badgeTextBox != null && !_badgeTextBox.IsKeyboardFocused)
            {
                _badgeTextBox.Text = _selectedBin.BadgeText ?? string.Empty;
            }
            if (_mosaicBackplateRowWrapper != null)
            {
                _mosaicBackplateRowWrapper.Visibility = isMosaicStyle ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_mosaicBackplateToggle != null)
            {
                _mosaicBackplateToggle.IsChecked = _selectedBin.ShowMosaicBackplate;
            }
            string activeAccentHex = (_selectedBin.AccentColorHex ?? string.Empty).Trim();
            foreach (var sw in _accentSwatchItems)
            {
                bool match = string.Equals(sw.Item1 ?? string.Empty, activeAccentHex, StringComparison.OrdinalIgnoreCase);
                sw.Item3.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                sw.Item2.BorderBrush = match ? FluentTheme.TextPrimary : FluentTheme.SurfaceStroke;
            }
            _customIconRowWrapper.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
            if (isCustom && !string.IsNullOrWhiteSpace(_selectedBin.CustomIconPath))
            {
                _customIconPreviewImg.Source = _iconService.GetPathImageSource(_selectedBin.CustomIconPath, _selectedBin.CustomIconIndex);
                _customIconPreviewImg.Visibility = Visibility.Visible;
            }
            else
            {
                _customIconPreviewImg.Source = null;
                _customIconPreviewImg.Visibility = Visibility.Collapsed;
            }

            if (_hotkeyRecordLabel != null && _hotkeyRecordBtn != null && _clearHotkeyBtn != null)
            {
                bool hasHotkey = !string.IsNullOrWhiteSpace(_selectedBin.Hotkey);
                if (_isRecordingHotkey)
                {
                    _hotkeyRecordLabel.Text = L.T("common.pressKeys");
                    _hotkeyRecordLabel.Foreground = FluentTheme.AccentBrush;
                    _hotkeyRecordBtn.BorderBrush = FluentTheme.AccentBrush;
                }
                else
                {
                    _hotkeyRecordLabel.Text = hasHotkey ? _selectedBin.Hotkey : L.T("shelf.trigger.hotkey.set");
                    _hotkeyRecordLabel.Foreground = hasHotkey ? FluentTheme.TextPrimary : FluentTheme.TextSecondary;
                    _hotkeyRecordBtn.BorderBrush = FluentTheme.SurfaceStroke;
                }
                _clearHotkeyBtn.Visibility = hasHotkey && !_isRecordingHotkey ? Visibility.Visible : Visibility.Collapsed;
            }

            // Floating Flyout Options sidebar state
            _flyoutDrawerSubtitle.Text = _selectedBin.Name;
            UpdateFlyoutExpanderVisual();
            _columnsValueText.Text = _selectedBin.Columns.ToString();
            _rowsValueText.Text = _selectedBin.MaxRows <= 0 ? "Auto" : _selectedBin.MaxRows.ToString();
            _paddingValueText.Text = $"{_selectedBin.ItemPadding} px";

            ApplySegmentVisual(_densityCompactBtn, _densityCompactText, _selectedBin.Density == BinFlyoutDensity.Compact);
            ApplySegmentVisual(_densityNormalBtn, _densityNormalText, _selectedBin.Density == BinFlyoutDensity.Normal);
            ApplySegmentVisual(_densitySpaciousBtn, _densitySpaciousText, _selectedBin.Density == BinFlyoutDensity.Spacious);

            if (_sectionTabsBtn != null && _sectionHeadersBtn != null)
            {
                ApplySegmentVisual(_sectionTabsBtn, _sectionTabsText, _selectedBin.SectionLayout == BinSectionLayout.Tabs);
                ApplySegmentVisual(_sectionHeadersBtn, _sectionHeadersText, _selectedBin.SectionLayout == BinSectionLayout.StackedHeaders);
            }

            bool hasLiveFolder = !string.IsNullOrWhiteSpace(_selectedBin.LiveFolderPath) || _selectedBin.LiveFolderRecentMode;
            if (_liveRecentToggle != null)
            {
                _liveRecentToggle.IsChecked = _selectedBin.LiveFolderRecentMode;
            }
            if (_liveFilterTextBox != null && !_liveFilterTextBox.IsKeyboardFocused)
            {
                _liveFilterTextBox.Text = _selectedBin.LiveFolderFilter ?? string.Empty;
            }
            if (_showNotificationBadgesToggle != null)
            {
                _showNotificationBadgesToggle.IsChecked = _selectedBin.ShowNotificationBadges;
            }
            if (_liveFolderBtnLabel != null && _clearLiveFolderBtn != null && _liveFolderDetailsWrapper != null)
            {
                if (hasLiveFolder)
                {
                    _liveFolderBtnLabel.Text = _selectedBin.LiveFolderRecentMode
                        ? "Recent Files"
                        : GetFolderLeafLabel(_selectedBin.LiveFolderPath);
                    _liveFolderBtnLabel.Foreground = FluentTheme.TextPrimary;
                    _liveFolderBtn.ToolTip = _selectedBin.LiveFolderRecentMode
                        ? "Windows Recent Items"
                        : _selectedBin.LiveFolderPath;
                    _clearLiveFolderBtn.Visibility = Visibility.Visible;
                    _liveFolderDetailsWrapper.Visibility = Visibility.Visible;
                }
                else
                {
                    _liveFolderBtnLabel.Text = L.T("flyoutOpt.setFolder");
                    _liveFolderBtnLabel.Foreground = FluentTheme.TextSecondary;
                    _liveFolderBtn.ToolTip = "Dynamically mirror files and subfolders from a live folder (e.g. Downloads or Desktop) inside this Bin";
                    _clearLiveFolderBtn.Visibility = Visibility.Collapsed;
                    _liveFolderDetailsWrapper.Visibility = Visibility.Collapsed;
                }

                ApplySegmentVisual(_liveSortNewestBtn, _liveSortNewestText, _selectedBin.LiveFolderSort == LiveFolderSortOrder.NewestFirst);
                ApplySegmentVisual(_liveSortNameBtn, _liveSortNameText, _selectedBin.LiveFolderSort == LiveFolderSortOrder.NameAscending);
                ApplySegmentVisual(_liveSortTypeBtn, _liveSortTypeText, _selectedBin.LiveFolderSort == LiveFolderSortOrder.TypeThenName);
                if (_liveMaxItemsValueText != null)
                {
                    _liveMaxItemsValueText.Text = Math.Max(1, Math.Min(48, _selectedBin.LiveFolderMaxItems)).ToString();
                }
            }

            bool hasFlyoutIcon = !string.IsNullOrWhiteSpace(_selectedBin.FlyoutIconPath);
            if (hasFlyoutIcon)
            {
                _flyoutIconPreviewImg.Source = _iconService.GetPathImageSource(_selectedBin.FlyoutIconPath, _selectedBin.FlyoutIconIndex);
                _flyoutIconPreviewImg.Visibility = Visibility.Visible;
                _flyoutIconPlaceholderGlyph.Visibility = Visibility.Collapsed;
                _flyoutIconBtnLabel.Text = L.T("common.change");
                _clearFlyoutIconBtn.Visibility = Visibility.Visible;
            }
            else
            {
                _flyoutIconPreviewImg.Source = null;
                _flyoutIconPreviewImg.Visibility = Visibility.Collapsed;
                _flyoutIconPlaceholderGlyph.Visibility = Visibility.Visible;
                _flyoutIconBtnLabel.Text = L.T("flyoutOpt.setIcon");
                _clearFlyoutIconBtn.Visibility = Visibility.Collapsed;
            }

            _showTitleToggle.IsChecked = _selectedBin.ShowFlyoutTitle;
            if (_showLaunchAllToggle != null)
            {
                _showLaunchAllToggle.IsChecked = _selectedBin.ShowFlyoutLaunchAllButton;
            }
            _showAddToggle.IsChecked = _selectedBin.ShowFlyoutAddButton;
            _showEditToggle.IsChecked = _selectedBin.ShowFlyoutEditButton;
            if (_showItemLabelsToggle != null)
            {
                _showItemLabelsToggle.IsChecked = _selectedBin.ShowItemLabels;
            }
            if (_hideRunningAppsBinToggle != null)
            {
                _hideRunningAppsBinToggle.IsChecked = _selectedBin.HideRunningAppsOnTaskbar;
            }
            if (_floatOpenAppsToggle != null)
            {
                _floatOpenAppsToggle.IsChecked = _selectedBin.FloatOpenAppsFirst;
            }
            if (_addToShelfToggle != null)
            {
                _addToShelfToggle.IsChecked = _selectedBin.IncludeInShelf;
            }
            if (_shelfShowAtRootToggle != null)
            {
                _shelfShowAtRootToggle.IsChecked = _selectedBin.ShelfShowItemsAtRoot;
            }

            RebuildItemsList();
        }

        private static void ApplySegmentVisual(Border pill, TextBlock label, bool active)
        {
            pill.Background = active ? FluentTheme.CardSelectedBg : Brushes.Transparent;
            label.Foreground = active ? FluentTheme.TextPrimary : FluentTheme.TextMuted;
            label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            if (pill.Tag is TextBlock iconTb)
            {
                iconTb.Foreground = active ? FluentTheme.AccentBrush : FluentTheme.TextMuted;
            }
        }

        private void RebuildItemsList()
        {
            _itemsListPanel.Children.Clear();
            if (_selectedBin == null)
                return;

            var items = _selectedBin.Items ?? new List<BinItem>();
            bool hasLiveFolder = !string.IsNullOrWhiteSpace(_selectedBin.LiveFolderPath) || _selectedBin.LiveFolderRecentMode;
            if (hasLiveFolder)
            {
                _itemsListPanel.Children.Add(BuildLiveFolderBannerCard(_selectedBin));
            }

            // Broken link & duplicate detector
            var brokenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BinItem it in items)
            {
                if (LauncherService.IsItemTargetBroken(it, _configService.Current))
                    brokenIds.Add(it.Id);
            }
            var duplicateIds = LauncherService.FindDuplicateItemIds(_selectedBin);

            if (brokenIds.Count > 0 || duplicateIds.Count > 0)
            {
                _itemsListPanel.Children.Add(BuildHealthCheckBannerCard(brokenIds, duplicateIds));
            }

            if (items.Count == 0)
            {
                if (hasLiveFolder)
                {
                    return;
                }

                var emptyBorder = new Border
                {
                    Background = FluentTheme.CardBg,
                    BorderBrush = FluentTheme.CardBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(24, 48, 24, 48)
                };
                var st = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                st.Children.Add(FluentTheme.CreateFluentIcon("\uE710", 20, FluentTheme.TextMuted));
                st.Children.Add(new TextBlock
                {
                    Text = "Empty Bin",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = FluentTheme.TextSecondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 4)
                });
                st.Children.Add(new TextBlock
                {
                    Text = "Drag apps, folders, shortcuts, or URLs here, or click Add.",
                    FontSize = 12.5,
                    Foreground = FluentTheme.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                emptyBorder.Child = st;
                _itemsListPanel.Children.Add(emptyBorder);
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                BinItem item = items[i];
                int index = i;
                bool isEditing = !string.IsNullOrEmpty(_editingItemId) &&
                                 string.Equals(_editingItemId, item.Id, StringComparison.OrdinalIgnoreCase);

                var row = new Border
                {
                    Background = isEditing ? FluentTheme.CardSelectedBg : FluentTheme.CardBg,
                    BorderBrush = isEditing ? FluentTheme.AccentBrush : FluentTheme.CardBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(14, isEditing ? 5 : 8, 10, isEditing ? 5 : 8),
                    Margin = new Thickness(0, 0, 0, 4),
                    AllowDrop = !isEditing,
                    ToolTip = item.TargetPath
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var img = new Image
                {
                    Width = 26,
                    Height = 26,
                    Source = _iconService.GetItemImageSource(item),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                var iconButtonTile = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(3),
                    Margin = new Thickness(-3, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    ToolTip = "Click to change item icon",
                    Child = img
                };
                iconButtonTile.MouseEnter += (_, __) => iconButtonTile.Background = FluentTheme.SubtleHoverBg;
                iconButtonTile.MouseLeave += (_, __) => iconButtonTile.Background = Brushes.Transparent;
                iconButtonTile.MouseLeftButtonDown += (s, e) => e.Handled = true;
                iconButtonTile.MouseLeftButtonUp += (s, e) =>
                {
                    ChooseItemIcon(item);
                    e.Handled = true;
                };
                Grid.SetColumn(iconButtonTile, 0);
                grid.Children.Add(iconButtonTile);

                if (isEditing)
                {
                    bool editFinished = false;
                    var editBox = FluentTheme.CreateTextBox(item.Name, "Display name in Bins...");
                    editBox.Margin = new Thickness(0, 0, 8, 0);
                    editBox.VerticalAlignment = VerticalAlignment.Center;

                    Action commitEdit = () =>
                    {
                        if (editFinished)
                            return;
                        editFinished = true;
                        _editingItemId = null;

                        string trimmed = (editBox.Text ?? string.Empty).Trim();
                        if (!string.IsNullOrEmpty(trimmed) && !string.Equals(trimmed, item.Name, StringComparison.Ordinal))
                        {
                            item.Name = trimmed;
                            SaveAndSyncSelectedBin(bumpIcon: false);
                        }
                        else
                        {
                            RebuildItemsList();
                        }
                    };

                    Action cancelEdit = () =>
                    {
                        if (editFinished)
                            return;
                        editFinished = true;
                        _editingItemId = null;
                        RebuildItemsList();
                    };

                    editBox.KeyDown += (s, e) =>
                    {
                        if (e.Key == Key.Enter)
                        {
                            commitEdit();
                            e.Handled = true;
                        }
                        else if (e.Key == Key.Escape)
                        {
                            cancelEdit();
                            e.Handled = true;
                        }
                    };

                    var editActions = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var saveEditBtn = FluentTheme.CreateIconButton("\uE73E", "Save name", size: 28, iconSize: 12);
                    saveEditBtn.Focusable = false;
                    saveEditBtn.Click += (_, __) => commitEdit();
                    editActions.Children.Add(saveEditBtn);

                    var cancelEditBtn = FluentTheme.CreateIconButton("\uE711", "Cancel", size: 28, iconSize: 11);
                    cancelEditBtn.Focusable = false;
                    cancelEditBtn.Click += (_, __) => cancelEdit();
                    editActions.Children.Add(cancelEditBtn);

                    editBox.LostKeyboardFocus += (_, __) => commitEdit();
                    editBox.Loaded += (_, __) =>
                    {
                        editBox.Focus();
                        editBox.SelectAll();
                    };

                    Grid.SetColumn(editBox, 1);
                    grid.Children.Add(editBox);

                    Grid.SetColumn(editActions, 2);
                    grid.Children.Add(editActions);

                    row.Child = grid;
                    _itemsListPanel.Children.Add(row);
                    continue;
                }

                var infoRow = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var nameBlock = new TextBlock
                {
                    Text = item.Name,
                    FontSize = 13.5,
                    MaxWidth = 240,
                    Foreground = FluentTheme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                infoRow.Children.Add(nameBlock);

                bool isBroken = brokenIds.Contains(item.Id);
                bool isDuplicate = duplicateIds.Contains(item.Id);

                if (isBroken)
                {
                    var brokenPill = new Border
                    {
                        Background = FluentTheme.BrushFromHex("#2AE81123"),
                        BorderBrush = FluentTheme.DangerBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Target file or folder no longer exists. Click Relocate to update its path.",
                        Child = new TextBlock
                        {
                            Text = "Missing",
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = FluentTheme.DangerBrush
                        }
                    };
                    infoRow.Children.Add(brokenPill);

                    var relocateBtn = FluentTheme.CreateButton("Relocate...", isSubtle: true, padding: new Thickness(7, 1, 7, 1));
                    relocateBtn.FontSize = 11;
                    relocateBtn.Margin = new Thickness(4, 0, 0, 0);
                    BinItem capturedBroken = item;
                    relocateBtn.Click += (s, e) =>
                    {
                        e.Handled = true;
                        RelocateBrokenItem(capturedBroken);
                    };
                    infoRow.Children.Add(relocateBtn);
                }
                else if (isDuplicate)
                {
                    var dupPill = new Border
                    {
                        Background = FluentTheme.BrushFromHex("#2AF59E0B"),
                        BorderBrush = FluentTheme.BrushFromHex("#F59E0B"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Duplicate target already exists in this Bin",
                        Child = new TextBlock
                        {
                            Text = "Duplicate",
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = FluentTheme.BrushFromHex("#F59E0B")
                        }
                    };
                    infoRow.Children.Add(dupPill);
                }

                int openWinCount = _runningAppsManager?.GetRunningWindowsForItem(item)?.Count ?? 0;
                if (openWinCount > 0)
                {
                    infoRow.Children.Add(new Border
                    {
                        Width = 7,
                        Height = 7,
                        CornerRadius = new CornerRadius(3.5),
                        Background = FluentTheme.SuccessBrush,
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = openWinCount == 1 ? "Running (1 open window)" : $"Running ({openWinCount} open windows)"
                    });
                }

                if (item.RunAsAdmin)
                {
                    var shieldIcon = FluentTheme.CreateFluentIcon("\uEA18", 11.5, FluentTheme.BrushFromHex("#F59E0B"));
                    shieldIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 0, 0));
                    shieldIcon.SetValue(FrameworkElement.ToolTipProperty, "Always run as administrator");
                    infoRow.Children.Add(shieldIcon);
                }

                if (!string.IsNullOrWhiteSpace(item.Section))
                {
                    infoRow.Children.Add(new Border
                    {
                        Background = FluentTheme.GetTintedPillBgBrush(_selectedBin.AccentColorHex, 36),
                        BorderBrush = FluentTheme.SurfaceStroke,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 1.5),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = item.Section.Trim(),
                            FontSize = 10.5,
                            Foreground = FluentTheme.TextSecondary
                        }
                    });
                }

                Grid.SetColumn(infoRow, 1);
                grid.Children.Add(infoRow);

                var actions = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0
                };

                var renameBtn = FluentTheme.CreateIconButton("\uE70F", "Rename in Bin", size: 28, iconSize: 11.5);
                renameBtn.Click += (_, __) => BeginInlineItemRename(item);
                actions.Children.Add(renameBtn);

                var changeIconBtn = FluentTheme.CreateIconButton("\uEB9F", "Change icon", size: 28, iconSize: 11.5);
                changeIconBtn.Click += (_, __) => ChooseItemIcon(item);
                actions.Children.Add(changeIconBtn);

                var propsBtn = FluentTheme.CreateIconButton("\uE713", "Item properties", size: 28, iconSize: 11.5);
                propsBtn.Click += (_, __) => OpenItemProperties(item);
                actions.Children.Add(propsBtn);

                var upBtn = FluentTheme.CreateIconButton("\uE74A", "Move up", size: 28, iconSize: 11.5);
                upBtn.IsEnabled = index > 0;
                upBtn.Click += (_, __) => MoveSelectedBinItem(index, index - 1);
                actions.Children.Add(upBtn);

                var downBtn = FluentTheme.CreateIconButton("\uE74B", "Move down", size: 28, iconSize: 11.5);
                downBtn.IsEnabled = index < items.Count - 1;
                downBtn.Click += (_, __) => MoveSelectedBinItem(index, index + 1);
                actions.Children.Add(downBtn);

                var itemMoreBtn = FluentTheme.CreateIconButton("\uE712", "More", size: 28, iconSize: 12);
                itemMoreBtn.Click += (_, __) => OpenItemContextMenu(itemMoreBtn, item, index);
                actions.Children.Add(itemMoreBtn);

                var removeBtn = FluentTheme.CreateIconButton("\uE711", "Remove", isDanger: true, size: 28, iconSize: 11);
                removeBtn.Click += (_, __) =>
                {
                    _selectedBin.Items.RemoveAt(index);
                    SaveAndSyncSelectedBin(bumpIcon: true);
                };
                actions.Children.Add(removeBtn);

                Grid.SetColumn(actions, 2);
                grid.Children.Add(actions);

                row.Child = grid;

                Point? itemDragStart = null;

                row.MouseEnter += (_, __) =>
                {
                    row.Background = FluentTheme.CardHoverBg;
                    actions.Opacity = 1;
                };
                row.MouseLeave += (_, __) =>
                {
                    row.Background = FluentTheme.CardBg;
                    row.BorderBrush = FluentTheme.CardBorder;
                    actions.Opacity = 0;
                };
                row.MouseRightButtonUp += (s, e) =>
                {
                    OpenItemContextMenu(row, item, index);
                    e.Handled = true;
                };
                row.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    // Avoid starting drag if user clicked an action button on the right
                    if (e.OriginalSource is DependencyObject dep)
                    {
                        DependencyObject cur = dep;
                        while (cur != null && !ReferenceEquals(cur, row))
                        {
                            if (cur is Button)
                            {
                                itemDragStart = null;
                                return;
                            }
                            cur = VisualTreeHelper.GetParent(cur);
                        }
                    }
                    itemDragStart = e.GetPosition(this);
                };
                row.MouseMove += (s, e) =>
                {
                    if (e.LeftButton == MouseButtonState.Pressed && itemDragStart.HasValue)
                    {
                        Point cur = e.GetPosition(this);
                        if (Math.Abs(cur.X - itemDragStart.Value.X) > 7 || Math.Abs(cur.Y - itemDragStart.Value.Y) > 7)
                        {
                            itemDragStart = null;
                            DragDrop.DoDragDrop(row, new DataObject(ManagerItemDragFormat, index), DragDropEffects.Move);
                        }
                    }
                };
                row.MouseLeftButtonUp += (_, __) => itemDragStart = null;
                row.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2)
                    {
                        itemDragStart = null;
                        LauncherService.LaunchItem(item);
                        e.Handled = true;
                    }
                };

                row.DragOver += (s, e) =>
                {
                    if (e.Data.GetDataPresent(ManagerItemDragFormat))
                    {
                        int fromIdx = (int)e.Data.GetData(ManagerItemDragFormat);
                        if (fromIdx != index)
                        {
                            e.Effects = DragDropEffects.Move;
                            row.BorderBrush = FluentTheme.AccentBrush;
                            row.Background = FluentTheme.CardSelectedBg;
                        }
                        else
                        {
                            e.Effects = DragDropEffects.None;
                        }
                        e.Handled = true;
                    }
                };

                row.DragLeave += (s, e) =>
                {
                    row.BorderBrush = FluentTheme.CardBorder;
                    row.Background = FluentTheme.CardBg;
                };

                row.Drop += (s, e) =>
                {
                    row.BorderBrush = FluentTheme.CardBorder;
                    row.Background = FluentTheme.CardBg;
                    if (e.Data.GetDataPresent(ManagerItemDragFormat))
                    {
                        int fromIdx = (int)e.Data.GetData(ManagerItemDragFormat);
                        if (fromIdx != index)
                        {
                            MoveSelectedBinItem(fromIdx, index);
                        }
                        e.Handled = true;
                    }
                };

                _itemsListPanel.Children.Add(row);
            }
        }

        private void BeginInlineItemRename(BinItem item)
        {
            if (item == null)
                return;

            _editingItemId = item.Id;
            RebuildItemsList();
        }

        private void ChooseItemIcon(BinItem item)
        {
            if (item == null || _selectedBin == null)
                return;

            var picker = new IconPickerWindow(
                _iconService,
                item.CustomIconPath,
                item.CustomIconIndex,
                allowClear: !string.IsNullOrWhiteSpace(item.CustomIconPath),
                dialogTitle: $"Choose Icon — {item.Name}",
                clearButtonLabel: "Reset Default Icon",
                clearButtonGlyph: "\uE777")
            {
                Owner = this
            };

            if (picker.ShowDialog() == true)
            {
                item.CustomIconPath = picker.SelectedIconPath ?? string.Empty;
                item.CustomIconIndex = picker.SelectedIconIndex;
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private void EditUrlItem(BinItem item)
        {
            if (item == null || _selectedBin == null)
                return;

            string previousPath = item.TargetPath;
            var dlg = new AddUrlDialogWindow(
                _iconService,
                item.TargetPath,
                item.Name,
                item.CustomIconPath,
                item.CustomIconIndex)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                bool urlChanged = !string.Equals(previousPath, dlg.NormalizedUrl, StringComparison.OrdinalIgnoreCase);
                item.TargetPath = dlg.NormalizedUrl;
                item.Name = dlg.DisplayName;
                item.Kind = BinItemKind.WebUrl;
                item.CustomIconPath = dlg.CustomIconPath ?? string.Empty;
                item.CustomIconIndex = dlg.CustomIconIndex;

                SaveAndSyncSelectedBin(bumpIcon: true);

                if (string.IsNullOrWhiteSpace(item.CustomIconPath) && urlChanged)
                {
                    FetchFaviconAndRefresh(_selectedBin, item);
                }
            }
        }

        private void FetchFaviconAndRefresh(BinGroup owningBin, BinItem item)
        {
            if (owningBin == null || item == null)
                return;

            _iconService.TryFetchWebsiteFaviconAsync(item, savedPngPath =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (string.IsNullOrWhiteSpace(item.CustomIconPath) && File.Exists(savedPngPath))
                    {
                        item.CustomIconPath = savedPngPath;
                        item.CustomIconIndex = 0;
                        owningBin.IconRevision++;
                        _configService.Save(notify: false);
                        _taskbarManager.RefreshBin(owningBin);
                        _popupWindow.RefreshIfShowing(owningBin);
                        RefreshFullUi();
                    }
                }));
            });
        }

        private void OpenItemContextMenu(FrameworkElement anchor, BinItem item, int index)
        {
            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;

            bool isSystem = item.Kind == BinItemKind.SystemCommand || BinItem.IsSystemCommand(item.TargetPath);
            bool isUrl = !isSystem && (item.Kind == BinItemKind.WebUrl || BinItem.IsWebUrl(item.TargetPath));
            bool isPackaged = !isSystem && (item.Kind == BinItemKind.PackagedApp || BinItem.IsPackagedApp(item.TargetPath));
            string expandedPath = Environment.ExpandEnvironmentVariables((item.TargetPath ?? string.Empty).Trim());
            bool isFolder = !isSystem && (item.Kind == BinItemKind.Folder || (!string.IsNullOrEmpty(expandedPath) && Directory.Exists(expandedPath)));

            if (isSystem)
            {
                string sysKey = BinItem.GetSystemActionKey(item.TargetPath);
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.execute"), () => LauncherService.LaunchItem(item), iconGlyph: "\uE768"));
                if (string.Equals(sysKey, "recyclebin", StringComparison.OrdinalIgnoreCase))
                {
                    menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.emptyRecycleBin"), () =>
                    {
                        Win32Interop.EmptyRecycleBin(new WindowInteropHelper(this).Handle, noConfirm: false);
                        SaveAndSyncSelectedBin(bumpIcon: true);
                    }, iconGlyph: "\uE74D"));
                }
            }
            else if (isUrl)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.openInBrowser"), () => LauncherService.LaunchItem(item), iconGlyph: "\uE774"));
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.editUrl"), () => EditUrlItem(item), iconGlyph: "\uE71B"));
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.copyUrl"), () =>
                {
                    try { Clipboard.SetText(item.TargetPath ?? string.Empty); } catch { }
                }, iconGlyph: "\uE8C8"));
            }
            else
            {
                if (isFolder && Directory.Exists(expandedPath))
                {
                    var peekSub = new MenuItem
                    {
                        Header = L.T("menu.peekFolder"),
                        Style = FluentTheme.CreateWin11MenuItemStyle(),
                        Icon = new TextBlock
                        {
                            Text = "\uE8B7",
                            FontFamily = FluentTheme.IconFont,
                            FontSize = 13.5,
                            Foreground = FluentTheme.TextSecondary,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    peekSub.Items.Add(new MenuItem { Header = L.T("menu.loading") });
                    bool populated = false;
                    peekSub.SubmenuOpened += (_, __) =>
                    {
                        if (!populated)
                        {
                            populated = true;
                            BinPopupWindow.PopulateFolderPeekMenu(peekSub, expandedPath, _iconService, null, depth: 0);
                        }
                    };
                    menu.Items.Add(peekSub);
                }

                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.open"), () => LauncherService.LaunchItem(item), iconGlyph: "\uE8A7"));
                if (!isFolder && !isPackaged)
                {
                    menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.runAsAdmin"), () => LauncherService.LaunchItem(item, runAsAdmin: true), iconGlyph: "\uE7EF"));
                }
                if (!isPackaged)
                {
                    menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.openFileLocation"), () => LauncherService.OpenItemLocation(item), iconGlyph: "\uE8B7"));
                }
            }

            menu.Items.Add(FluentTheme.CreateMenuSeparator());
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.renameTooltip"), () => BeginInlineItemRename(item), iconGlyph: "\uE70F"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.changeIconTooltip"), () => ChooseItemIcon(item), iconGlyph: "\uEB9F"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.propertiesTooltip"), () => OpenItemProperties(item), iconGlyph: "\uE713"));

            if (_selectedBin != null)
            {
                var catMenu = new MenuItem
                {
                    Header = L.T("menu.categoryTab"),
                    Style = FluentTheme.CreateWin11MenuItemStyle(),
                    Icon = FluentTheme.CreateFluentIcon("\uE8EC", 13.5, FluentTheme.TextSecondary)
                };
                bool isGeneral = string.IsNullOrWhiteSpace(item.Section);
                catMenu.Items.Add(FluentTheme.CreateMenuItem(
                    isGeneral ? "✓ General (Default)" : "General (Default)",
                    () =>
                    {
                        item.Section = string.Empty;
                        SaveAndSyncSelectedBin(bumpIcon: false);
                    }));

                var existingCats = (_selectedBin.Items ?? new List<BinItem>())
                    .Where(it => it != null && !string.IsNullOrWhiteSpace(it.Section))
                    .Select(it => it.Section.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                foreach (string cat in existingCats)
                {
                    string capturedCat = cat;
                    bool isCurCat = string.Equals((item.Section ?? string.Empty).Trim(), capturedCat, StringComparison.OrdinalIgnoreCase);
                    catMenu.Items.Add(FluentTheme.CreateMenuItem(
                        isCurCat ? $"✓ {capturedCat}" : capturedCat,
                        () =>
                        {
                            item.Section = capturedCat;
                            SaveAndSyncSelectedBin(bumpIcon: false);
                        }));
                }

                catMenu.Items.Add(FluentTheme.CreateMenuSeparator());
                catMenu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.newEditCategory"), () => OpenItemProperties(item), iconGlyph: "\uE710"));
                menu.Items.Add(catMenu);
            }

            var otherBins = _configService.Current?.Bins?.Where(b => _selectedBin != null && !ReferenceEquals(b, _selectedBin)).ToList();
            if (otherBins != null && otherBins.Count > 0)
            {
                var moveToBinMenu = new MenuItem
                {
                    Header = L.T("menu.moveToBin"),
                    Style = FluentTheme.CreateWin11MenuItemStyle(),
                    Icon = new TextBlock
                    {
                        Text = "\uE8DE",
                        FontFamily = FluentTheme.IconFont,
                        FontSize = 13.5,
                        Foreground = FluentTheme.TextSecondary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                foreach (BinGroup destBin in otherBins)
                {
                    BinGroup capturedDest = destBin;
                    moveToBinMenu.Items.Add(FluentTheme.CreateMenuItem(capturedDest.Name, () =>
                    {
                        MoveItemToAnotherBin(_selectedBin, index, capturedDest);
                    }));
                }
                menu.Items.Add(moveToBinMenu);
            }

            if (!string.IsNullOrWhiteSpace(item.CustomIconPath))
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.resetDefaultIcon"), () =>
                {
                    item.CustomIconPath = string.Empty;
                    item.CustomIconIndex = 0;
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }, iconGlyph: "\uE777"));
            }
            else if (isUrl)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.fetchWebsiteIcon"), () =>
                {
                    FetchFaviconAndRefresh(_selectedBin, item);
                }, iconGlyph: "\uE774"));
            }

            string defaultName = BinItem.DeriveDisplayName(item.TargetPath);
            if (!string.IsNullOrWhiteSpace(defaultName) &&
                !string.Equals(item.Name, defaultName, StringComparison.Ordinal))
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.resetDefaultName"), () =>
                {
                    item.Name = defaultName;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                }, iconGlyph: "\uE777"));
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.remove"), () =>
            {
                _selectedBin?.Items.RemoveAt(index);
                SaveAndSyncSelectedBin(bumpIcon: true);
            }, isDanger: true, iconGlyph: "\uE74D"));

            menu.IsOpen = true;
        }

        private void AddToTaskbar_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null || _selectedBin.IsEnabledOnTaskbar)
                return;

            _selectedBin.IsEnabledOnTaskbar = true;
            SaveAndSyncSelectedBin(bumpIcon: false);
            ShowTaskbarPinGuide(_selectedBin, forceShow: false);
        }

        private void ShowTaskbarPinGuide(BinGroup bin, bool forceShow)
        {
            if (bin == null)
                return;

            if (!forceShow)
            {
                if (_configService.Current?.HidePinToTaskbarPrompt == true)
                    return;

                if (ShortcutService.IsBinPinnedOnTaskbar(bin))
                    return;
            }

            if (_activePinGuideDialog != null && _activePinGuideDialog.IsLoaded)
            {
                _activePinGuideDialog.UpdateForBin(bin);
                _activePinGuideDialog.Activate();
                return;
            }

            var dlg = new TaskbarPinGuideDialog(_configService, _iconService, _taskbarManager, bin)
            {
                Owner = IsVisible ? this : null,
                WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };
            dlg.SuppressionPreferenceChanged += () =>
            {
                if (_showPinGuideToggle != null && _configService.Current != null)
                {
                    _updatingUi = true;
                    try
                    {
                        _showPinGuideToggle.IsChecked = !_configService.Current.HidePinToTaskbarPrompt;
                    }
                    finally
                    {
                        _updatingUi = false;
                    }
                }
            };
            dlg.Closed += (_, __) =>
            {
                if (ReferenceEquals(_activePinGuideDialog, dlg))
                {
                    _activePinGuideDialog = null;
                }
            };

            _activePinGuideDialog = dlg;
            dlg.Show();
        }

        private void BinMoreMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null || !(sender is FrameworkElement btn))
                return;

            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = btn;
            menu.Placement = PlacementMode.Bottom;

            int wsCount = (_selectedBin.Items ?? new List<BinItem>())
                .Count(it => it != null && it.IncludeInOpenAll && !BinItem.IsSystemCommand(it.TargetPath));
            if (wsCount > 0)
            {
                BinGroup targetBin = _selectedBin;
                string wsCountLabel = wsCount == 1
                    ? L.T("bin.itemCountSingle", wsCount)
                    : L.T("bin.itemCountPlural", wsCount);
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.openWorkspace", wsCountLabel), () =>
                {
                    _ = LauncherService.LaunchBinWorkspaceAsync(targetBin, _runningAppsManager);
                }, iconGlyph: "\uE8A7"));
                menu.Items.Add(FluentTheme.CreateMenuSeparator());
            }

            bool selectedPinned = ShortcutService.IsBinPinnedOnTaskbar(_selectedBin);
            if (selectedPinned)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.unpinFromTaskbar"), () =>
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        L.T("bin.pinnedOnTaskbar"),
                        $"To remove \"{_selectedBin.Name}\" from the taskbar, right-click its icon on your Windows 11 Taskbar and select \"Unpin from taskbar\".",
                        "Got it");
                }, iconGlyph: "\uE77A"));
            }
            else if (_selectedBin.IsEnabledOnTaskbar)
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.howToPin"), () =>
                {
                    ShowTaskbarPinGuide(_selectedBin, forceShow: true);
                }, iconGlyph: "\uE718"));

                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.removeFromTaskbar"), () =>
                {
                    _selectedBin.IsEnabledOnTaskbar = false;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                }, iconGlyph: "\uE77A"));
            }
            else
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addToTaskbar"), () =>
                {
                    _selectedBin.IsEnabledOnTaskbar = true;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                    ShowTaskbarPinGuide(_selectedBin, forceShow: false);
                }, iconGlyph: "\uE718"));
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.setFlyoutIcon"), () => ChooseFlyoutIcon_Click(null, null), iconGlyph: "\uEB9F"));
            if (!string.IsNullOrWhiteSpace(_selectedBin.FlyoutIconPath))
            {
                menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.removeFlyoutIcon"), () =>
                {
                    _selectedBin.FlyoutIconPath = string.Empty;
                    _selectedBin.FlyoutIconIndex = 0;
                    SaveAndSyncSelectedBin(bumpIcon: false);
                }, iconGlyph: "\uE711"));
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.exportShortcut"), () => ExportShortcut_Click(null, null), iconGlyph: "\uE8A7"));
            menu.Items.Add(FluentTheme.CreateMenuSeparator());
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.deleteBin"), () => DeleteSelectedBin_Click(null, null), isDanger: true, iconGlyph: "\uE74D"));

            menu.IsOpen = true;
        }

        private void AddMenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null || !(sender is FrameworkElement btn))
                return;

            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = btn;
            menu.Placement = PlacementMode.Bottom;

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.taskbar"), () => AddFromTaskbar_Click(null, null), iconGlyph: "\uE718"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.installed"), () => AddFromStartMenu_Click(null, null), iconGlyph: "\uE737"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.appOrShortcut"), () => AddAppOrShortcut_Click(null, null), iconGlyph: "\uE7C3"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.customCommand"), () => AddCustomCommand_Click(), iconGlyph: "\uE756"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.folder"), () => AddFolder_Click(null, null), iconGlyph: "\uE8B7"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.url"), () => AddUrl_Click(null, null), iconGlyph: "\uE774"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.snippet"), () => AddSnippet_Click(), iconGlyph: "\uE8C8"));
            menu.Items.Add(BuildSubBinSubmenu());
            menu.Items.Add(FluentTheme.CreateMenuSeparator());
            menu.Items.Add(BuildSystemActionsSubmenu());
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.addMenu.liveFolder"), () =>
            {
                SetFlyoutOptionsOpen(true);
            }, iconGlyph: "\uE8F4"));

            menu.IsOpen = true;
        }

        private MenuItem BuildSubBinSubmenu()
        {
            var subMenu = new MenuItem
            {
                Header = L.T("bin.addMenu.subBin"),
                Style = FluentTheme.CreateWin11MenuItemStyle(),
                Icon = FluentTheme.CreateFluentIcon("\uE8B7", 13.5, FluentTheme.TextSecondary)
            };

            var otherBins = (_configService.Current?.Bins ?? new List<BinGroup>())
                .Where(b => b != null && !string.Equals(b.Id, _selectedBin?.Id, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (otherBins.Count == 0)
            {
                var emptyItem = FluentTheme.CreateMenuItem(L.T("menu.createAnotherBinFirst"), () => { });
                emptyItem.IsEnabled = false;
                subMenu.Items.Add(emptyItem);
                return subMenu;
            }

            foreach (BinGroup candidate in otherBins)
            {
                BinGroup captured = candidate;
                subMenu.Items.Add(FluentTheme.CreateMenuItem(captured.Name, () =>
                {
                    if (_selectedBin == null) return;
                    _selectedBin.Items.Add(BinItem.FromSubBin(captured.Id, captured.Name));
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }, iconGlyph: "\uF0E2"));
            }

            return subMenu;
        }

        private void AddSnippet_Click()
        {
            if (_selectedBin == null)
                return;

            var nameDlg = new RenameDialogWindow(
                L.T("dialog.snippet.title"),
                L.T("dialog.snippet.step1"),
                "")
            {
                Owner = this
            };
            if (nameDlg.ShowDialog() != true || string.IsNullOrWhiteSpace(nameDlg.ResultText))
                return;

            var textDlg = new RenameDialogWindow(
                L.T("dialog.snippet.step2Title"),
                L.T("dialog.snippet.step2", nameDlg.ResultText),
                "")
            {
                Owner = this
            };
            if (textDlg.ShowDialog() != true || string.IsNullOrEmpty(textDlg.ResultText))
                return;

            _selectedBin.Items.Add(BinItem.FromSnippet(nameDlg.ResultText, textDlg.ResultText));
            SaveAndSyncSelectedBin(bumpIcon: true);
        }

        private MenuItem BuildSystemActionsSubmenu()
        {
            var sysMenu = new MenuItem
            {
                Header = L.T("sys.title"),
                Style = FluentTheme.CreateWin11MenuItemStyle(),
                Icon = FluentTheme.CreateFluentIcon("\uE770", 13.5, FluentTheme.TextSecondary)
            };

            void AddSys(string label, string key, string glyph)
            {
                sysMenu.Items.Add(FluentTheme.CreateMenuItem(label, () =>
                {
                    if (_selectedBin == null)
                        return;
                    _selectedBin.Items.Add(BinItem.FromSystemAction(key, label));
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }, iconGlyph: glyph));
            }

            AddSys(L.T("sys.recyclebin"), "recyclebin", "\uE74D");
            AddSys(L.T("sys.snip"), "snip", "\uE7A6");
            AddSys(L.T("sys.taskmgr"), "taskmgr", "\uE9D9");
            AddSys(L.T("sys.settings"), "settings", "\uE713");
            sysMenu.Items.Add(FluentTheme.CreateMenuSeparator());
            AddSys(L.T("sys.mute"), "mute", "\uE74F");
            AddSys(L.T("sys.playpause"), "playpause", "\uE768");
            AddSys(L.T("sys.nexttrack"), "nexttrack", "\uE893");
            AddSys(L.T("sys.prevtrack"), "prevtrack", "\uE892");
            AddSys(L.T("sys.soundsettings"), "soundsettings", "\uE767");
            AddSys(L.T("sys.toggletheme"), "toggletheme", "\uE793");
            AddSys(L.T("sys.clearclipboard"), "clearclipboard", "\uE77F");
            sysMenu.Items.Add(FluentTheme.CreateMenuSeparator());
            AddSys(L.T("sys.lock"), "lock", "\uE72E");
            AddSys(L.T("sys.sleep"), "sleep", "\uE708");
            AddSys(L.T("sys.restart"), "restart", "\uE777");
            AddSys(L.T("sys.shutdown"), "shutdown", "\uE7E8");
            sysMenu.Items.Add(FluentTheme.CreateMenuSeparator());
            sysMenu.Items.Add(FluentTheme.CreateMenuItem(L.T("sys.powershell"), () =>
            {
                if (_selectedBin == null)
                    return;
                BinItem draft = BinItem.FromSystemAction("powershell", "PowerShell Command", "");
                var existingSections = _selectedBin.Items?.Select(i => i?.Section).Where(s => !string.IsNullOrWhiteSpace(s));
                var dlg = new ItemPropertiesDialogWindow(draft, existingSections) { Owner = this };
                if (dlg.ShowDialog() == true)
                {
                    _selectedBin.Items.Add(draft);
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }
            }, iconGlyph: "\uE756"));

            return sysMenu;
        }

        private Border BuildHealthCheckBannerCard(HashSet<string> brokenIds, HashSet<string> duplicateIds)
        {
            var card = new Border
            {
                Background = FluentTheme.BrushFromHex("#1AE81123"),
                BorderBrush = FluentTheme.BrushFromHex("#55E81123"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var dock = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            if (duplicateIds.Count > 0)
            {
                var removeDupsBtn = FluentTheme.CreateButton($"Remove {duplicateIds.Count} duplicate{(duplicateIds.Count == 1 ? "" : "s")}", padding: new Thickness(9, 4, 9, 4));
                removeDupsBtn.FontSize = 11.5;
                removeDupsBtn.Margin = new Thickness(0, 0, 6, 0);
                removeDupsBtn.Click += (_, __) =>
                {
                    if (_selectedBin?.Items == null) return;
                    _selectedBin.Items.RemoveAll(it => it != null && duplicateIds.Contains(it.Id));
                    SaveAndSyncSelectedBin(bumpIcon: true);
                };
                actions.Children.Add(removeDupsBtn);
            }

            if (brokenIds.Count > 0)
            {
                var removeBrokenBtn = FluentTheme.CreateButton($"Remove {brokenIds.Count} missing", isDanger: true, padding: new Thickness(9, 4, 9, 4));
                removeBrokenBtn.FontSize = 11.5;
                removeBrokenBtn.Click += (_, __) =>
                {
                    if (_selectedBin?.Items == null) return;
                    _selectedBin.Items.RemoveAll(it => it != null && brokenIds.Contains(it.Id));
                    SaveAndSyncSelectedBin(bumpIcon: true);
                };
                actions.Children.Add(removeBrokenBtn);
            }

            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);

            var msgParts = new List<string>();
            if (brokenIds.Count > 0) msgParts.Add($"{brokenIds.Count} missing target{(brokenIds.Count == 1 ? "" : "s")}");
            if (duplicateIds.Count > 0) msgParts.Add($"{duplicateIds.Count} duplicate{(duplicateIds.Count == 1 ? "" : "s")}");

            var labelStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var warnIcon = FluentTheme.CreateFluentIcon("\uE7BA", 14, FluentTheme.DangerBrush);
            warnIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            labelStack.Children.Add(warnIcon);
            labelStack.Children.Add(new TextBlock
            {
                Text = "Detected " + string.Join(" and ", msgParts),
                FontSize = 12.5,
                Foreground = FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            dock.Children.Add(labelStack);

            card.Child = dock;
            return card;
        }

        private void RelocateBrokenItem(BinItem item)
        {
            if (item == null || _selectedBin == null)
                return;

            if (item.Kind == BinItemKind.Folder)
            {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog
                {
                    Description = $"Relocate folder for \"{item.Name}\""
                })
                {
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                    {
                        item.TargetPath = dlg.SelectedPath;
                        SaveAndSyncSelectedBin(bumpIcon: true);
                    }
                }
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = $"Relocate target for \"{item.Name}\"",
                    Filter = "All Files (*.*)|*.*|Applications (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd"
                };
                if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
                {
                    item.TargetPath = dlg.FileName;
                    item.Kind = BinItem.DetectKind(dlg.FileName);
                    SaveAndSyncSelectedBin(bumpIcon: true);
                }
            }
        }

        private void OpenItemProperties(BinItem item)
        {
            if (item == null || _selectedBin == null)
                return;

            var existingSections = (_selectedBin.Items ?? new List<BinItem>())
                .Where(it => it != null && !string.IsNullOrWhiteSpace(it.Section))
                .Select(it => it.Section.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var dlg = new ItemPropertiesDialogWindow(item, existingSections)
            {
                Owner = this
            };
            if (dlg.ShowDialog() == true)
            {
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private Border BuildLiveFolderBannerCard(BinGroup bin)
        {
            string expandedFolder = bin.LiveFolderRecentMode
                ? Environment.GetFolderPath(Environment.SpecialFolder.Recent)
                : Environment.ExpandEnvironmentVariables((bin.LiveFolderPath ?? string.Empty).Trim());
            string leaf = bin.LiveFolderRecentMode ? "Windows Recent Files" : GetFolderLeafLabel(expandedFolder);
            string sortLabel = bin.LiveFolderSort == LiveFolderSortOrder.NewestFirst
                ? "Newest first"
                : (bin.LiveFolderSort == LiveFolderSortOrder.TypeThenName ? "Type & name" : "Name A–Z");
            string filterSuffix = !string.IsNullOrWhiteSpace(bin.LiveFolderFilter)
                ? $"  •  Filter: {bin.LiveFolderFilter.Trim()}"
                : string.Empty;

            var card = new Border
            {
                Background = FluentTheme.GetTintedPillBgBrush(bin.AccentColorHex, 24),
                BorderBrush = FluentTheme.GetEffectiveAccentBrush(bin.AccentColorHex),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var folderIcon = FluentTheme.CreateFluentIcon("\uE8F4", 16, FluentTheme.GetEffectiveAccentBrush(bin.AccentColorHex));
            folderIcon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 12, 0));
            Grid.SetColumn(folderIcon, 0);
            grid.Children.Add(folderIcon);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = $"Smart Live Folder: {leaf}",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = FluentTheme.TextPrimary
            });
            textStack.Children.Add(new TextBlock
            {
                Text = $"{expandedFolder}  •  Up to {Math.Max(1, bin.LiveFolderMaxItems)} items ({sortLabel}){filterSuffix}",
                FontSize = 11.5,
                Foreground = FluentTheme.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 10, 0)
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var openDirBtn = FluentTheme.CreateButton("Open", padding: new Thickness(10, 4, 10, 4), iconGlyph: "\uE8A7");
            openDirBtn.Margin = new Thickness(0, 0, 6, 0);
            openDirBtn.Click += (_, __) =>
            {
                try
                {
                    if (Directory.Exists(expandedFolder))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"{expandedFolder}\"",
                            UseShellExecute = true
                        });
                    }
                }
                catch { }
            };
            btns.Children.Add(openDirBtn);

            var cfgBtn = FluentTheme.CreateIconButton("\uE713", "Configure Smart Live Folder", size: 28, iconSize: 11.5);
            cfgBtn.Click += (_, __) => SetFlyoutOptionsOpen(true);
            btns.Children.Add(cfgBtn);

            var clearBtn = FluentTheme.CreateIconButton("\uE711", "Disconnect live folder", size: 28, iconSize: 10.5);
            clearBtn.Click += (_, __) =>
            {
                bin.LiveFolderPath = string.Empty;
                bin.LiveFolderRecentMode = false;
                SaveAndSyncSelectedBin(bumpIcon: true);
            };
            btns.Children.Add(clearBtn);

            Grid.SetColumn(btns, 2);
            grid.Children.Add(btns);
            card.Child = grid;
            return card;
        }

        private void OpenNewBinPresetMenu(FrameworkElement anchor)
        {
            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("bin.emptyTitle"), () => CreateNewBin_Click(null, null), iconGlyph: "\uE710"));
            menu.Items.Add(FluentTheme.CreateMenuSeparator());
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.smartDownloads"), () =>
            {
                CreateSmartFolderBin("Downloads", GetDownloadsFolderPath(), "#06B6D4", LiveFolderSortOrder.NewestFirst);
            }, iconGlyph: "\uE896"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.smartDesktop"), () =>
            {
                CreateSmartFolderBin("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "#3B82F6", LiveFolderSortOrder.NewestFirst);
            }, iconGlyph: "\uE8FC"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.smartDocuments"), () =>
            {
                CreateSmartFolderBin("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "#8B5CF6", LiveFolderSortOrder.NewestFirst);
            }, iconGlyph: "\uE8A5"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.customLiveFolderBin"), () =>
            {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.Description = "Choose a folder to create a Smart Live Bin";
                    dlg.ShowNewFolderButton = false;
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                    {
                        CreateSmartFolderBin(GetFolderLeafLabel(dlg.SelectedPath), dlg.SelectedPath, "#10B981", LiveFolderSortOrder.NewestFirst);
                    }
                }
            }, iconGlyph: "\uE8F4"));

            menu.IsOpen = true;
        }

        private void CreateSmartFolderBin(string name, string folderPath, string accentHex, LiveFolderSortOrder sortOrder)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || _configService.Current == null)
                return;

            var newBin = new BinGroup
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                Name = string.IsNullOrWhiteSpace(name) ? "Smart Bin" : name,
                IconMode = BinIconMode.GridMosaic,
                ShowMosaicBackplate = true,
                AccentColorHex = accentHex ?? string.Empty,
                Columns = 4,
                LiveFolderPath = folderPath,
                LiveFolderMaxItems = 12,
                LiveFolderSort = sortOrder,
                IsEnabledOnTaskbar = false,
                HideRunningAppsOnTaskbar = _configService.Current?.HideRunningAppsOnTaskbar ?? false
            };

            _configService.Current.Bins.Add(newBin);
            _activePane = WorkspacePane.Bin;
            _selectedBin = newBin;
            _configService.Save(notify: false);
            JumpListService.SyncManagerJumpList(_configService, _iconService);
            RefreshFullUi();
        }

        private void SetBinAccentColor(string hex)
        {
            if (_selectedBin == null)
                return;

            string normalized = (hex ?? string.Empty).Trim();
            if (string.Equals(_selectedBin.AccentColorHex ?? string.Empty, normalized, StringComparison.OrdinalIgnoreCase))
                return;

            _selectedBin.AccentColorHex = normalized;
            bool iconUsesAccent = _selectedBin.ShowMosaicBackplate || _selectedBin.IconMode == BinIconMode.BadgeMonogram;
            SaveAndSyncSelectedBin(bumpIcon: iconUsesAccent);
            _runningAppsManager?.SyncRunningWindows();
        }

        private void SetSectionLayout(BinSectionLayout layout)
        {
            if (_selectedBin == null || _selectedBin.SectionLayout == layout)
                return;

            _selectedBin.SectionLayout = layout;
            SaveAndSyncSelectedBin(bumpIcon: false);
        }

        private void FloatOpenAppsToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingUi || _selectedBin == null || _floatOpenAppsToggle == null)
                return;

            bool next = _floatOpenAppsToggle.IsChecked == true;
            if (_selectedBin.FloatOpenAppsFirst == next)
                return;

            _selectedBin.FloatOpenAppsFirst = next;
            SaveAndSyncSelectedBin(bumpIcon: false);
        }

        private void LiveFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null || !(sender is FrameworkElement anchor))
                return;

            var menu = FluentTheme.CreateDarkContextMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;

            void ApplyLivePath(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || _selectedBin == null)
                    return;
                _selectedBin.LiveFolderPath = path;
                SaveAndSyncSelectedBin(bumpIcon: true);
            }

            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.downloads"), () => ApplyLivePath(GetDownloadsFolderPath()), iconGlyph: "\uE896"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.desktop"), () => ApplyLivePath(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)), iconGlyph: "\uE8FC"));
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.documents"), () => ApplyLivePath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), iconGlyph: "\uE8A5"));
            menu.Items.Add(FluentTheme.CreateMenuSeparator());
            menu.Items.Add(FluentTheme.CreateMenuItem(L.T("menu.chooseFolder"), () =>
            {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.Description = "Choose a folder whose files & subfolders should appear live inside this Bin";
                    dlg.ShowNewFolderButton = false;
                    if (!string.IsNullOrWhiteSpace(_selectedBin.LiveFolderPath) && Directory.Exists(_selectedBin.LiveFolderPath))
                    {
                        dlg.SelectedPath = _selectedBin.LiveFolderPath;
                    }
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                    {
                        ApplyLivePath(dlg.SelectedPath);
                    }
                }
            }, iconGlyph: "\uE8B7"));

            menu.IsOpen = true;
        }

        private void SetLiveFolderSort(LiveFolderSortOrder sort)
        {
            if (_selectedBin == null || _selectedBin.LiveFolderSort == sort)
                return;

            _selectedBin.LiveFolderSort = sort;
            SaveAndSyncSelectedBin(bumpIcon: true);
        }

        private void AdjustLiveMaxItems(int delta)
        {
            if (_selectedBin == null)
                return;

            int cur = Math.Max(4, Math.Min(48, _selectedBin.LiveFolderMaxItems <= 0 ? 12 : _selectedBin.LiveFolderMaxItems));
            int next = Math.Max(4, Math.Min(48, cur + delta));
            if (next != _selectedBin.LiveFolderMaxItems)
            {
                _selectedBin.LiveFolderMaxItems = next;
                SaveAndSyncSelectedBin(bumpIcon: false);
            }
        }

        private static string GetFolderLeafLabel(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "Folder";

            string trimmed = path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string leaf = Path.GetFileName(trimmed);
            return string.IsNullOrWhiteSpace(leaf) ? trimmed : leaf;
        }

        private static string GetDownloadsFolderPath()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "Downloads");
        }

        private void CreateNewBin_Click(object sender, RoutedEventArgs e)
        {
            int nextNum = (_configService.Current?.Bins?.Count ?? 0) + 1;
            var newBin = new BinGroup
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                Name = $"Bin {nextNum}",
                IconMode = BinIconMode.GridMosaic,
                Columns = 4,
                IsEnabledOnTaskbar = false,
                HideRunningAppsOnTaskbar = _configService.Current?.HideRunningAppsOnTaskbar ?? false
            };

            _configService.Current.Bins.Add(newBin);
            _activePane = WorkspacePane.Bin;
            _selectedBin = newBin;
            _configService.Save(notify: false);
            JumpListService.SyncManagerJumpList(_configService, _iconService);
            RefreshFullUi();

            _binNameBox.Focus();
            _binNameBox.SelectAll();
        }

        private void DeleteSelectedBin_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            bool confirmed = ContentDialogWindow.ShowConfirm(
                this,
                L.T("dialog.deleteBin.title", _selectedBin.Name),
                L.T("dialog.deleteBin.message"),
                primaryText: L.T("common.delete"),
                cancelText: L.T("common.cancel"),
                isDestructive: true);

            if (!confirmed)
                return;

            BinGroup toDelete = _selectedBin;
            toDelete.IsEnabledOnTaskbar = false;
            _taskbarManager.RefreshBin(toDelete);

            _configService.Current.Bins.Remove(toDelete);
            _selectedBin = _configService.Current.Bins.FirstOrDefault();
            _configService.Save(notify: false);
            JumpListService.SyncManagerJumpList(_configService, _iconService);
            _runningAppsManager?.SyncRunningWindows();
            RefreshFullUi();
        }

        private void BinNameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingUi || _selectedBin == null)
                return;

            string trimmed = (_binNameBox.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(trimmed) && trimmed != _selectedBin.Name)
            {
                _selectedBin.Name = trimmed;
                _flyoutDrawerSubtitle.Text = trimmed;
                _configService.Save(notify: false);
                _taskbarManager.RefreshBin(_selectedBin);
                RebuildSidebar();
            }
        }

        private void SetIconMode(BinIconMode mode)
        {
            if (_selectedBin == null)
                return;

            if (mode == BinIconMode.CustomIcon)
            {
                if (string.IsNullOrWhiteSpace(_selectedBin.CustomIconPath) || _selectedBin.IconMode == BinIconMode.CustomIcon)
                {
                    var picker = new IconPickerWindow(
                        _iconService,
                        _selectedBin.CustomIconPath,
                        _selectedBin.CustomIconIndex,
                        allowClear: false,
                        dialogTitle: "Choose Taskbar Icon")
                    {
                        Owner = this
                    };
                    if (picker.ShowDialog() == true)
                    {
                        _selectedBin.CustomIconPath = picker.SelectedIconPath;
                        _selectedBin.CustomIconIndex = picker.SelectedIconIndex;
                    }
                    else if (string.IsNullOrWhiteSpace(_selectedBin.CustomIconPath))
                    {
                        return;
                    }
                }
            }

            _selectedBin.IconMode = mode;
            SaveAndSyncSelectedBin(bumpIcon: true);
        }

        private void ChooseCustomIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var picker = new IconPickerWindow(
                _iconService,
                _selectedBin.CustomIconPath,
                _selectedBin.CustomIconIndex,
                allowClear: false,
                dialogTitle: "Choose Taskbar Icon")
            {
                Owner = this
            };

            if (picker.ShowDialog() == true)
            {
                _selectedBin.CustomIconPath = picker.SelectedIconPath;
                _selectedBin.CustomIconIndex = picker.SelectedIconIndex;
                _selectedBin.IconMode = BinIconMode.CustomIcon;
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private void ChooseFlyoutIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var picker = new IconPickerWindow(
                _iconService,
                _selectedBin.FlyoutIconPath,
                _selectedBin.FlyoutIconIndex,
                allowClear: !string.IsNullOrWhiteSpace(_selectedBin.FlyoutIconPath),
                dialogTitle: "Choose Bin Flyout Icon")
            {
                Owner = this
            };

            if (picker.ShowDialog() == true)
            {
                _selectedBin.FlyoutIconPath = picker.SelectedIconPath;
                _selectedBin.FlyoutIconIndex = picker.SelectedIconIndex;
                SaveAndSyncSelectedBin(bumpIcon: false);
            }
        }

        private void AdjustColumns(int delta)
        {
            if (_selectedBin == null)
                return;

            int next = Math.Max(1, Math.Min(10, _selectedBin.Columns + delta));
            if (next != _selectedBin.Columns)
            {
                _selectedBin.Columns = next;
                SaveAndSyncSelectedBin(bumpIcon: false);
            }
        }

        private void AdjustMaxRows(int delta)
        {
            if (_selectedBin == null)
                return;

            int next = Math.Max(0, Math.Min(12, _selectedBin.MaxRows + delta));
            if (next != _selectedBin.MaxRows)
            {
                _selectedBin.MaxRows = next;
                SaveAndSyncSelectedBin(bumpIcon: false);
            }
        }

        private void SetDensity(BinFlyoutDensity density)
        {
            if (_selectedBin == null || _selectedBin.Density == density)
                return;

            _selectedBin.Density = density;
            SaveAndSyncSelectedBin(bumpIcon: false);
        }

        private void AdjustItemPadding(int delta)
        {
            if (_selectedBin == null)
                return;

            int next = Math.Max(0, Math.Min(20, _selectedBin.ItemPadding + delta));
            if (next != _selectedBin.ItemPadding)
            {
                _selectedBin.ItemPadding = next;
                SaveAndSyncSelectedBin(bumpIcon: false);
            }
        }

        private void FlyoutHeaderVisibility_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingUi || _selectedBin == null)
                return;

            _selectedBin.ShowFlyoutTitle = _showTitleToggle.IsChecked == true;
            if (_showLaunchAllToggle != null)
            {
                _selectedBin.ShowFlyoutLaunchAllButton = _showLaunchAllToggle.IsChecked == true;
            }
            _selectedBin.ShowFlyoutAddButton = _showAddToggle.IsChecked == true;
            _selectedBin.ShowFlyoutEditButton = _showEditToggle.IsChecked == true;
            if (_showItemLabelsToggle != null)
            {
                _selectedBin.ShowItemLabels = _showItemLabelsToggle.IsChecked == true;
            }
            SaveAndSyncSelectedBin(bumpIcon: false);
        }

        private void HideRunningAppsBin_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingUi || _selectedBin == null)
                return;

            bool hide = _hideRunningAppsBinToggle.IsChecked == true;
            _selectedBin.HideRunningAppsOnTaskbar = hide;

            var allBins = _configService.Current?.Bins;
            if (_configService.Current != null && allBins != null && allBins.Count > 0)
            {
                if (allBins.All(b => b.HideRunningAppsOnTaskbar))
                    _configService.Current.HideRunningAppsOnTaskbar = true;
                else if (allBins.All(b => !b.HideRunningAppsOnTaskbar))
                    _configService.Current.HideRunningAppsOnTaskbar = false;
            }

            _configService.Save(notify: false);
            _runningAppsManager?.SyncRunningWindows(forceReassert: hide);
            RefreshFullUi();
        }

        private void MosaicBackplate_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingUi || _selectedBin == null || _mosaicBackplateToggle == null)
                return;

            _selectedBin.ShowMosaicBackplate = _mosaicBackplateToggle.IsChecked == true;
            SaveAndSyncSelectedBin(bumpIcon: true);
        }

        private void MoveItemToAnotherBin(BinGroup sourceBin, int itemIndex, BinGroup targetBin)
        {
            if (sourceBin == null || targetBin == null || ReferenceEquals(sourceBin, targetBin))
                return;
            if (sourceBin.Items == null || itemIndex < 0 || itemIndex >= sourceBin.Items.Count)
                return;

            BinItem moving = sourceBin.Items[itemIndex];
            sourceBin.Items.RemoveAt(itemIndex);
            if (targetBin.Items == null)
                targetBin.Items = new List<BinItem>();
            targetBin.Items.Add(moving);

            sourceBin.IconRevision++;
            targetBin.IconRevision++;
            _configService.Save(notify: false);

            _taskbarManager.RefreshBin(sourceBin);
            _taskbarManager.RefreshBin(targetBin);
            _runningAppsManager?.SyncRunningWindows();
            _popupWindow.RefreshIfShowing(sourceBin);
            _popupWindow.RefreshIfShowing(targetBin);
            RefreshFullUi();
        }

        private void MoveSelectedBinItem(int fromIndex, int toIndex)
        {
            if (_selectedBin == null || fromIndex < 0 || toIndex < 0 ||
                fromIndex >= _selectedBin.Items.Count || toIndex >= _selectedBin.Items.Count)
                return;

            BinItem item = _selectedBin.Items[fromIndex];
            _selectedBin.Items.RemoveAt(fromIndex);
            _selectedBin.Items.Insert(toIndex, item);
            SaveAndSyncSelectedBin(bumpIcon: true);
        }

        private void AddFromTaskbar_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var picker = new StartMenuPickerWindow(_iconService, AppPickerMode.TaskbarRunningAndPinned) { Owner = this };
            if (picker.ShowDialog() == true && picker.SelectedApps.Count > 0)
            {
                BinItem lastAdded = AddDiscoveredAppsToSelectedBin(picker.SelectedApps);
                if (picker.EditPropertiesAfterAdd && lastAdded != null)
                {
                    OpenItemPropertiesFor(lastAdded);
                }
            }
        }

        private void AddFromStartMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var picker = new StartMenuPickerWindow(_iconService, AppPickerMode.StartMenuAndStore) { Owner = this };
            if (picker.ShowDialog() == true && picker.SelectedApps.Count > 0)
            {
                BinItem lastAdded = AddDiscoveredAppsToSelectedBin(picker.SelectedApps);
                if (picker.EditPropertiesAfterAdd && lastAdded != null)
                {
                    OpenItemPropertiesFor(lastAdded);
                }
            }
        }

        private void AddCustomCommand_Click()
        {
            if (_selectedBin == null)
                return;

            var newItem = new BinItem
            {
                Kind = BinItemKind.Application
            };

            var sections = (_selectedBin.Items ?? new List<BinItem>())
                .Select(i => i?.Section)
                .Where(s => !string.IsNullOrWhiteSpace(s));

            var dlg = new ItemPropertiesDialogWindow(newItem, sections, isAddMode: true) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _selectedBin.Items.Add(newItem);
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private void OpenItemPropertiesFor(BinItem item)
        {
            if (_selectedBin == null || item == null)
                return;

            var sections = (_selectedBin.Items ?? new List<BinItem>())
                .Select(i => i?.Section)
                .Where(s => !string.IsNullOrWhiteSpace(s));

            var dlg = new ItemPropertiesDialogWindow(item, sections) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private BinItem AddDiscoveredAppsToSelectedBin(IEnumerable<DiscoveredAppEntry> apps)
        {
            if (_selectedBin == null || apps == null)
                return null;

            BinItem lastAdded = null;
            foreach (var app in apps)
            {
                BinItem item = (app.IsPackagedApp || BinItem.IsPackagedApp(app.ShortcutPath))
                    ? BinItem.FromPackagedApp(app.ShortcutPath, app.Name)
                    : BinItem.FromPath(app.ShortcutPath);
                item.Name = app.Name;
                if (!string.IsNullOrWhiteSpace(app.Arguments))
                {
                    item.Arguments = app.Arguments;
                }
                _selectedBin.Items.Add(item);
                lastAdded = item;
            }
            SaveAndSyncSelectedBin(bumpIcon: true);
            return lastAdded;
        }

        private void AddAppOrShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var dlg = new OpenFileDialog
            {
                Title = "Select Applications, Shortcuts, or Files",
                Multiselect = true,
                DereferenceLinks = false,
                Filter = "Applications & Shortcuts (*.exe;*.lnk;*.url;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.bat;*.cmd|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true && dlg.FileNames.Length > 0)
            {
                AddPathsToSelectedBin(dlg.FileNames);
            }
        }

        private void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose a folder to add to this Bin";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    AddPathsToSelectedBin(new[] { dlg.SelectedPath });
                }
            }
        }

        private void AddUrl_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            var dlg = new AddUrlDialogWindow(_iconService)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                BinGroup targetBin = _selectedBin;
                BinItem urlItem = BinItem.FromUrl(
                    dlg.NormalizedUrl,
                    dlg.DisplayName,
                    dlg.CustomIconPath,
                    dlg.CustomIconIndex);
                targetBin.Items.Add(urlItem);
                SaveAndSyncSelectedBin(bumpIcon: true);

                if (string.IsNullOrWhiteSpace(urlItem.CustomIconPath))
                {
                    FetchFaviconAndRefresh(targetBin, urlItem);
                }
            }
        }

        private void AddPathsToSelectedBin(IEnumerable<string> paths)
        {
            if (_selectedBin == null || paths == null)
                return;

            bool any = false;
            foreach (string path in paths)
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    _selectedBin.Items.Add(BinItem.FromPath(path));
                    any = true;
                }
            }

            if (any)
            {
                SaveAndSyncSelectedBin(bumpIcon: true);
            }
        }

        private void OpenPopupPreview()
        {
            if (_selectedBin == null)
                return;

            Win32Interop.GetCursorPos(out Win32Interop.POINT pt);
            _popupWindow.ShowForBin(_selectedBin, new System.Drawing.Point(pt.X, pt.Y));
        }

        private void ExportShortcut_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBin == null)
                return;

            try
            {
                string icoPath = _iconService.EnsureBinIcoFile(_selectedBin);
                string lnkPath = ShortcutService.CreateBinShortcut(_selectedBin, icoPath, _configService.ShortcutsFolder);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{lnkPath}\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ContentDialogWindow.ShowMessage(
                    this,
                    "Export Shortcut",
                    $"Failed to create shortcut:\n{ex.Message}");
            }
        }

        private void SetAppTheme(BinThemeMode mode)
        {
            if (_configService.Current == null || _configService.Current.ThemeMode == mode)
                return;

            _configService.Current.ThemeMode = mode;
            FluentTheme.ApplyTheme(
                mode,
                _configService.Current.FlyoutBackdrop,
                _configService.Current.FlyoutOpacityPercent);
            _configService.Save(notify: false);
            RefreshFullUi();
        }

        private void ExportBinsBackup_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Bins Backup Archive",
                Filter = "Bins Backup Archive (*.bins)|*.bins|ZIP Archive (*.zip)|*.zip",
                DefaultExt = ".bins",
                FileName = $"Bins-Backup-{DateTime.Now:yyyy-MM-dd}.bins"
            };

            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
            {
                if (BackupSyncService.ExportBackupArchive(_configService, dlg.FileName, out string error))
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Backup Exported",
                        $"Saved your Bins configuration and custom icons to:\n{dlg.FileName}");
                }
                else
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Backup Failed",
                        $"Could not create backup archive:\n{error}");
                }
            }
        }

        private void ImportBinsBackup_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import Bins Backup Archive",
                Filter = "Bins Backup Archive (*.bins;*.zip)|*.bins;*.zip|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
            {
                bool confirmed = ContentDialogWindow.ShowConfirm(
                    this,
                    "Restore Bins Backup?",
                    "Importing this backup will replace your current Bins configuration with the Bins and settings from the archive.",
                    primaryText: "Import",
                    cancelText: "Cancel");

                if (!confirmed)
                    return;

                if (BackupSyncService.ImportBackupArchive(_configService, dlg.FileName, out string error))
                {
                    SyncEverythingAfterConfigReload();
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Backup Restored",
                        "Your Bins, settings, and icons have been restored.");
                }
                else
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Import Failed",
                        $"Could not import backup archive:\n{error}");
                }
            }
        }

        private void ChooseSyncFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose a cloud-synced folder (e.g. OneDrive\\Bins) to store and sync your Bins configuration & custom icons";
                dlg.ShowNewFolderButton = true;
                dlg.SelectedPath = _configService.AppDataFolder;

                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    if (_configService.SetSyncFolder(dlg.SelectedPath, copyCurrentIfTargetEmpty: true))
                    {
                        SyncEverythingAfterConfigReload();
                    }
                    else
                    {
                        ContentDialogWindow.ShowMessage(
                            this,
                            "Sync Folder",
                            "Could not use the selected folder. Please verify write permissions.");
                    }
                }
            }
        }

        private void ResetSyncFolder_Click(object sender, RoutedEventArgs e)
        {
            _configService.ResetSyncFolderToDefault();
            SyncEverythingAfterConfigReload();
        }

        private void SyncEverythingAfterConfigReload()
        {
            if (_configService.Current != null)
            {
                FluentTheme.ApplyTheme(
                    _configService.Current.ThemeMode,
                    _configService.Current.FlyoutBackdrop,
                    _configService.Current.FlyoutOpacityPercent);
            }
            _selectedBin = _configService.Current?.Bins?.FirstOrDefault();
            _taskbarManager.SyncAllBins();
            _runningAppsManager?.SyncRunningWindows();
            SyncAllHotkeys();
            RefreshFullUi();
        }

        private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null)
                btn.IsEnabled = false;

            try
            {
                UpdateCheckResult res = await BackupSyncService.CheckGitHubLatestReleaseAsync();
                if (!res.Success)
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Update Check",
                        $"Could not reach GitHub to check for updates:\n{res.ErrorMessage}");
                    return;
                }

                _updateCheckService?.RecordManualCheckResult(res);

                if (res.IsUpdateAvailable)
                {
                    SetAvailableUpdate(res);
                    ShowUpdateDialog(res, autoStart: false);
                }
                else
                {
                    ContentDialogWindow.ShowMessage(
                        this,
                        "Up to Date",
                        $"You are running the latest version of Bins (v{AppVersion.Current}).");
                }
            }
            finally
            {
                if (btn != null)
                    btn.IsEnabled = true;
            }
        }

        private void SetFlyoutBackdrop(BinBackdropStyle backdrop)
        {
            if (_configService.Current == null)
                return;

            _configService.Current.FlyoutBackdrop = backdrop;
            _configService.Current.UseAcrylicFlyout = backdrop != BinBackdropStyle.Solid;
            FluentTheme.ApplyTheme(
                _configService.Current.ThemeMode,
                backdrop,
                _configService.Current.FlyoutOpacityPercent);
            _configService.Save(notify: false);
            RefreshFullUi();
        }

        private void SetTileIconSize(int iconSize)
        {
            if (_configService.Current == null)
                return;

            _configService.Current.TileIconSize = iconSize;
            _configService.Save(notify: false);
            RefreshFullUi();
        }

        private void RebuildProfilesPanel()
        {
            if (_profilesWrapPanel == null || _configService.Current == null)
                return;

            _profilesWrapPanel.Children.Clear();
            string activeId = _configService.Current.ActiveProfileId ?? string.Empty;

            _profilesWrapPanel.Children.Add(CreateProfileChip("All Bins", string.IsNullOrWhiteSpace(activeId), () =>
            {
                _configService.ApplyProfile("all");
                _taskbarManager.SyncAllBins();
                _runningAppsManager?.SyncRunningWindows();
                RefreshFullUi();
            }, onDelete: null));

            if (_configService.Current.Profiles != null)
            {
                foreach (BinProfile profile in _configService.Current.Profiles.ToList())
                {
                    if (profile == null) continue;
                    BinProfile captured = profile;
                    bool isActive = string.Equals(activeId, captured.Id, StringComparison.OrdinalIgnoreCase);
                    _profilesWrapPanel.Children.Add(CreateProfileChip(
                        captured.Name,
                        isActive,
                        onSelect: () =>
                        {
                            _configService.ApplyProfile(captured.Id);
                            _taskbarManager.SyncAllBins();
                            _runningAppsManager?.SyncRunningWindows();
                            RefreshFullUi();
                        },
                        onDelete: () =>
                        {
                            _configService.Current.Profiles.Remove(captured);
                            if (string.Equals(_configService.Current.ActiveProfileId, captured.Id, StringComparison.OrdinalIgnoreCase))
                            {
                                _configService.Current.ActiveProfileId = string.Empty;
                            }
                            _configService.Save(notify: false);
                            RefreshFullUi();
                        }));
                }
            }
        }

        private Border CreateProfileChip(string label, bool isActive, Action onSelect, Action onDelete)
        {
            var chip = new Border
            {
                Background = isActive ? FluentTheme.AccentBrush : FluentTheme.InputBg,
                BorderBrush = isActive ? FluentTheme.AccentBrush : FluentTheme.SurfaceStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 4, onDelete != null ? 6 : 12, 4),
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isActive ? FluentTheme.AccentInkBrush : FluentTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (onDelete != null)
            {
                var delBtn = new TextBlock
                {
                    Text = "\uE711",
                    FontFamily = FluentTheme.IconFont,
                    FontSize = 9,
                    Foreground = isActive ? FluentTheme.AccentInkBrush : FluentTheme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 2, 0),
                    ToolTip = "Delete profile"
                };
                delBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    onDelete();
                };
                row.Children.Add(delBtn);
            }

            chip.Child = row;
            chip.MouseLeftButtonUp += (_, __) => onSelect?.Invoke();
            return chip;
        }

        private void SaveCurrentAsProfile_Click(object sender, RoutedEventArgs e)
        {
            if (_configService.Current == null)
                return;

            var dlg = new RenameDialogWindow(
                "Save Bin Profile",
                "Name this profile (saves which Bins are currently enabled on the taskbar):",
                "")
            {
                Owner = this
            };
            if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.ResultText))
                return;

            var enabledIds = (_configService.Current.Bins ?? new List<BinGroup>())
                .Where(b => b != null && b.IsEnabledOnTaskbar)
                .Select(b => b.Id)
                .ToList();

            var profile = new BinProfile
            {
                Name = dlg.ResultText.Trim(),
                EnabledBinIds = enabledIds
            };
            _configService.Current.Profiles.Add(profile);
            _configService.Current.ActiveProfileId = profile.Id;
            _configService.Save(notify: false);
            RefreshFullUi();
        }

        private void RestoreAutoBackup_Click(object sender, RoutedEventArgs e)
        {
            var snapshots = _configService.ListAutoBackupSnapshots();
            if (snapshots.Count == 0)
            {
                ContentDialogWindow.ShowMessage(
                    this,
                    "No Auto-Backups Yet",
                    $"Automatic snapshots are saved in:\n{_configService.BackupsFolder}\n\nThey are created automatically as you edit your Bins.");
                return;
            }

            var menu = FluentTheme.CreateDarkContextMenu();
            if (sender is FrameworkElement fe)
            {
                menu.PlacementTarget = fe;
                menu.Placement = PlacementMode.Bottom;
            }

            foreach (FileInfo fi in snapshots)
            {
                FileInfo captured = fi;
                string label = $"{captured.LastWriteTime:yyyy-MM-dd  HH:mm:ss}  ({LauncherService.FormatByteSize(captured.Length)})";
                menu.Items.Add(FluentTheme.CreateMenuItem(label, () =>
                {
                    bool ok = ContentDialogWindow.ShowConfirm(
                        this,
                        "Restore Auto-Backup",
                        $"Restore configuration snapshot from {captured.LastWriteTime:g}?\n\nYour current configuration will also be backed up automatically before restoring.",
                        primaryText: "Restore");
                    if (!ok)
                        return;

                    if (_configService.RestoreAutoBackupSnapshot(captured.FullName))
                    {
                        FluentTheme.ApplyTheme(
                            _configService.Current.ThemeMode,
                            _configService.Current.FlyoutBackdrop,
                            _configService.Current.FlyoutOpacityPercent);
                        _taskbarManager.SyncAllBins();
                        _runningAppsManager?.SyncRunningWindows();
                        SyncAllHotkeys();
                        RefreshFullUi();
                    }
                }, iconGlyph: "\uE81C"));
            }

            menu.IsOpen = true;
        }

        private void GlobalSetting_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingUi || _configService.Current == null)
                return;

            if (_explorerContextMenuToggle != null)
            {
                _configService.Current.ExplorerContextMenuEnabled = _explorerContextMenuToggle.IsChecked == true;
                ShellContextMenuService.SyncExplorerContextMenu(_configService.Current);
            }

            _configService.Current.ClosePopupOnLaunch = _closeOnLaunchToggle.IsChecked == true;
            if (_showFlyoutAnchorPillToggle != null)
            {
                _configService.Current.ShowFlyoutAnchorPill = _showFlyoutAnchorPillToggle.IsChecked == true;
            }
            _configService.Current.MinimizeToTrayOnClose = _minimizeToTrayToggle.IsChecked == true;
            _configService.Current.LaunchAtStartup = _startupToggle.IsChecked == true;
            if (_showPinGuideToggle != null)
            {
                _configService.Current.HidePinToTaskbarPrompt = _showPinGuideToggle.IsChecked != true;
            }
            if (_sendDiagnosticsToggle != null)
            {
                _configService.Current.SendDiagnosticsAndUsage = _sendDiagnosticsToggle.IsChecked == true;
            }
            if (_shelfEnabledToggle != null)
            {
                bool shelfOn = _shelfEnabledToggle.IsChecked == true;
                _configService.Current.ShelfEnabled = shelfOn;
                if (_shelfConfigContainer != null)
                {
                    _shelfConfigContainer.IsEnabled = shelfOn;
                    _shelfConfigContainer.Opacity = shelfOn ? 1.0 : 0.45;
                }
            }
            if (_shelfMouseCombo != null && _shelfMouseCombo.SelectedIndex >= 0 && _shelfMouseCombo.SelectedIndex <= 3)
            {
                _configService.Current.ShelfMouseButton = (ShelfMouseTrigger)_shelfMouseCombo.SelectedIndex;
            }
            if (_shelfCtrlCheck != null)
            {
                _configService.Current.ShelfMouseRequireCtrl = _shelfCtrlCheck.IsChecked == true;
            }
            if (_shelfAltCheck != null)
            {
                _configService.Current.ShelfMouseRequireAlt = _shelfAltCheck.IsChecked == true;
            }
            if (_shelfShiftCheck != null)
            {
                _configService.Current.ShelfMouseRequireShift = _shelfShiftCheck.IsChecked == true;
            }
            if (_shelfCloseOnLaunchToggle != null)
            {
                _configService.Current.ShelfCloseOnLaunch = _shelfCloseOnLaunchToggle.IsChecked == true;
            }
            if (_shelfCloseOnClickOutsideToggle != null)
            {
                _configService.Current.ShelfCloseOnClickOutside = _shelfCloseOnClickOutsideToggle.IsChecked == true;
            }
            if (_shelfBottomColsCombo != null && _shelfBottomColsCombo.SelectedIndex >= 0)
            {
                _configService.Current.ShelfBottomColumns = _shelfBottomColsCombo.SelectedIndex + 2;
            }
            if (_shelfBottomRowsCombo != null && _shelfBottomRowsCombo.SelectedIndex >= 0)
            {
                _configService.Current.ShelfBottomMaxRows = _shelfBottomRowsCombo.SelectedIndex + 1;
            }
            if (_shelfBottomIconSizeCombo != null && _shelfBottomIconSizeCombo.SelectedIndex >= 0)
            {
                int[] sizes = { 16, 20, 24, 32 };
                _configService.Current.ShelfBottomIconSize = sizes[Math.Min(3, _shelfBottomIconSizeCombo.SelectedIndex)];
            }
            if (_shelfBottomDensityCombo != null && _shelfBottomDensityCombo.SelectedIndex >= 0 && _shelfBottomDensityCombo.SelectedIndex <= 2)
            {
                _configService.Current.ShelfBottomDensity = (BinFlyoutDensity)_shelfBottomDensityCombo.SelectedIndex;
            }
            if (_shelfBottomLabelsToggle != null)
            {
                _configService.Current.ShelfBottomShowLabels = _shelfBottomLabelsToggle.IsChecked == true;
            }
            if (_shelfMenuMaxWidthCombo != null && _shelfMenuMaxWidthCombo.SelectedIndex >= 0)
            {
                int[] widths = { 340, 440, 560, 700 };
                _configService.Current.ShelfMenuMaxWidth = widths[Math.Min(3, _shelfMenuMaxWidthCombo.SelectedIndex)];
            }
            _onShelfConfigChanged?.Invoke();

            if (_stashEnabledToggle != null)
            {
                _configService.Current.StashEnabled = _stashEnabledToggle.IsChecked == true;
                UpdateStashDependentControlsEnabled(_configService.Current.StashEnabled);
            }
            if (_stashPlacementCombo != null && _stashPlacementCombo.SelectedIndex >= 0 && _stashPlacementCombo.SelectedIndex <= 1)
            {
                _configService.Current.StashPlacement = (StashTaskbarPlacement)_stashPlacementCombo.SelectedIndex;
            }
            if (_stashClearOnDragToggle != null)
            {
                _configService.Current.StashClearOnDragOut = _stashClearOnDragToggle.IsChecked == true;
            }
            _onStashConfigChanged?.Invoke();

            bool globalHide = _hideRunningAppsGlobalToggle?.IsChecked == true;
            if (ReferenceEquals(sender, _hideRunningAppsGlobalToggle) ||
                globalHide != _configService.Current.HideRunningAppsOnTaskbar)
            {
                _configService.Current.HideRunningAppsOnTaskbar = globalHide;
                if (_configService.Current.Bins != null)
                {
                    foreach (BinGroup bin in _configService.Current.Bins)
                    {
                        bin.HideRunningAppsOnTaskbar = globalHide;
                    }
                }
                _configService.Save(notify: false);
                _runningAppsManager?.SyncRunningWindows(forceReassert: globalHide);
                RefreshFullUi();
                return;
            }

            _configService.Save(notify: false);
        }

        private void SaveAndSyncSelectedBin(bool bumpIcon)
        {
            if (_selectedBin == null)
                return;

            if (bumpIcon)
            {
                _selectedBin.IconRevision++;
            }

            _configService.Save(notify: false);
            _taskbarManager.RefreshBin(_selectedBin);
            _runningAppsManager?.SyncRunningWindows();
            _popupWindow.RefreshIfShowing(_selectedBin);
            RefreshFullUi();
        }

        private static bool TryExtractDroppedWebUrl(IDataObject data, out string normalizedUrl)
        {
            normalizedUrl = null;
            if (data == null)
                return false;

            try
            {
                string raw = null;
                if (data.GetDataPresent(DataFormats.UnicodeText))
                    raw = data.GetData(DataFormats.UnicodeText) as string;
                else if (data.GetDataPresent(DataFormats.Text))
                    raw = data.GetData(DataFormats.Text) as string;

                if (!string.IsNullOrWhiteSpace(raw))
                {
                    string firstLine = raw.Trim().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(firstLine) && BinItem.IsWebUrl(firstLine))
                    {
                        normalizedUrl = firstLine.Trim();
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }

        private void MainWindow_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(ManagerItemDragFormat) || e.Data.GetDataPresent(ManagerBinDragFormat))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
                return;
            }

            if (_activePane == WorkspacePane.Bin &&
                _selectedBin != null &&
                (e.Data.GetDataPresent(DataFormats.FileDrop) || TryExtractDroppedWebUrl(e.Data, out _)))
            {
                e.Effects = DragDropEffects.Copy;
                _dropHighlightOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void MainWindow_Drop(object sender, DragEventArgs e)
        {
            _dropHighlightOverlay.Visibility = Visibility.Collapsed;
            if (e.Data.GetDataPresent(ManagerItemDragFormat) || e.Data.GetDataPresent(ManagerBinDragFormat))
            {
                e.Handled = true;
                return;
            }
            if (_activePane == WorkspacePane.Bin && _selectedBin != null)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                    e.Data.GetData(DataFormats.FileDrop) is string[] files &&
                    files.Length > 0)
                {
                    AddPathsToSelectedBin(files);
                }
                else if (TryExtractDroppedWebUrl(e.Data, out string droppedUrl))
                {
                    BinGroup targetBin = _selectedBin;
                    BinItem urlItem = BinItem.FromUrl(droppedUrl);
                    targetBin.Items.Add(urlItem);
                    SaveAndSyncSelectedBin(bumpIcon: true);
                    FetchFaviconAndRefresh(targetBin, urlItem);
                }
            }
            e.Handled = true;
        }

        private void ApplySavedWindowPlacement()
        {
            AppConfig cfg = _configService?.Current;
            if (cfg == null)
                return;

            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            if (cfg.ManagerWindowWidth.HasValue &&
                cfg.ManagerWindowHeight.HasValue &&
                !double.IsNaN(cfg.ManagerWindowWidth.Value) &&
                !double.IsInfinity(cfg.ManagerWindowWidth.Value) &&
                !double.IsNaN(cfg.ManagerWindowHeight.Value) &&
                !double.IsInfinity(cfg.ManagerWindowHeight.Value))
            {
                double maxW = Math.Max(MinWidth, SystemParameters.VirtualScreenWidth);
                double maxH = Math.Max(MinHeight, SystemParameters.VirtualScreenHeight);
                Width = Math.Max(MinWidth, Math.Min(maxW, cfg.ManagerWindowWidth.Value));
                Height = Math.Max(MinHeight, Math.Min(maxH, cfg.ManagerWindowHeight.Value));
            }

            if (cfg.ManagerWindowLeft.HasValue &&
                cfg.ManagerWindowTop.HasValue &&
                !double.IsNaN(cfg.ManagerWindowLeft.Value) &&
                !double.IsInfinity(cfg.ManagerWindowLeft.Value) &&
                !double.IsNaN(cfg.ManagerWindowTop.Value) &&
                !double.IsInfinity(cfg.ManagerWindowTop.Value))
            {
                double savedLeft = cfg.ManagerWindowLeft.Value;
                double savedTop = cfg.ManagerWindowTop.Value;

                // Ensure at least a 120x60 grabbable portion of the title bar is inside the current virtual screen
                double minVisibleX = vLeft - Width + 120;
                double maxVisibleX = vRight - 120;
                double minVisibleY = vTop;
                double maxVisibleY = vBottom - 60;

                if (savedLeft >= minVisibleX && savedLeft <= maxVisibleX &&
                    savedTop >= minVisibleY && savedTop <= maxVisibleY)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = savedLeft;
                    Top = savedTop;
                }
            }

            if (cfg.ManagerWindowMaximized)
            {
                _pendingRestoreMaximized = true;
                _wasMaximizedBeforeMinimize = true;
            }
        }

        private void CaptureWindowPlacementToConfig(bool persistNow)
        {
            if (!_hasAppliedSavedPlacement || _isClosed)
                return;

            AppConfig cfg = _configService?.Current;
            if (cfg == null)
                return;

            Rect bounds;
            if (WindowState == WindowState.Normal)
            {
                double w = ActualWidth >= MinWidth ? ActualWidth : Width;
                double h = ActualHeight >= MinHeight ? ActualHeight : Height;
                bounds = new Rect(Left, Top, w, h);
            }
            else
            {
                bounds = RestoreBounds;
            }

            bool changed = false;
            if (!bounds.IsEmpty &&
                !double.IsNaN(bounds.Left) && !double.IsInfinity(bounds.Left) &&
                !double.IsNaN(bounds.Top) && !double.IsInfinity(bounds.Top) &&
                bounds.Width >= MinWidth && bounds.Height >= MinHeight)
            {
                double left = Math.Round(bounds.Left);
                double top = Math.Round(bounds.Top);
                double width = Math.Round(bounds.Width);
                double height = Math.Round(bounds.Height);

                if (cfg.ManagerWindowLeft != left ||
                    cfg.ManagerWindowTop != top ||
                    cfg.ManagerWindowWidth != width ||
                    cfg.ManagerWindowHeight != height)
                {
                    cfg.ManagerWindowLeft = left;
                    cfg.ManagerWindowTop = top;
                    cfg.ManagerWindowWidth = width;
                    cfg.ManagerWindowHeight = height;
                    changed = true;
                }
            }

            bool isMaximized = WindowState == WindowState.Maximized ||
                               (WindowState == WindowState.Minimized && _wasMaximizedBeforeMinimize);
            if (cfg.ManagerWindowMaximized != isMaximized)
            {
                cfg.ManagerWindowMaximized = isMaximized;
                changed = true;
            }

            if (changed)
            {
                _windowPlacementDirty = true;
            }

            if (persistNow && _windowPlacementDirty)
            {
                _windowPlacementDirty = false;
                _configService.Save(notify: false);
            }
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            CaptureWindowPlacementToConfig(persistNow: true);

            if (_activePinGuideDialog != null)
            {
                try { _activePinGuideDialog.Close(); } catch { }
                _activePinGuideDialog = null;
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            _isClosed = true;
            FluentTheme.ThemeChanged -= _themeChangedHandler;
            LocalizationService.LanguageChanged -= _languageChangedHandler;
            _binsListPanel?.Children.Clear();
            _itemsListPanel?.Children.Clear();
            _profilesWrapPanel?.Children.Clear();
            _accentSwatchItems.Clear();
            _tileIconSizeButtons.Clear();
            if (_headerBinIcon != null)
                _headerBinIcon.Source = null;
            if (_customIconPreviewImg != null)
                _customIconPreviewImg.Source = null;
            if (_flyoutIconPreviewImg != null)
                _flyoutIconPreviewImg.Source = null;
        }
    }
}
