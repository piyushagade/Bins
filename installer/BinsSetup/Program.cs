using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WinBins;

namespace BinsSetup
{
    internal sealed class SetupOptions
    {
        public bool Silent;
        public bool Uninstall;
        public string InstallDir;
    }

    internal static class Program
    {
        public const string AppId = "{8A4D2E6F-3C91-4B7A-9E55-1F2D3C4B5A60}";
        public const string AppName = "Bins for Windows 11";
        public const string Publisher = "Piyush Agade";
        public const string WebsiteUrl = "https://app.piyushagade.xyz/bins";
        public const string ExeName = "Bins.exe";
        public const string UninstallerName = "Uninstall.exe";
        public const string RunValueName = "WinBins";

        [STAThread]
        public static int Main(string[] args)
        {
            var opts = ParseArgs(args);

            if (opts.Silent)
            {
                try
                {
                    if (opts.Uninstall)
                    {
                        InstallerEngine.Uninstall(opts.InstallDir, null);
                    }
                    else
                    {
                        bool existingStartup = InstallerEngine.HasStartupEntry();
                        bool existingDesktop = File.Exists(InstallerEngine.GetDesktopShortcutPath());
                        bool isUpgrade = Directory.Exists(opts.InstallDir) && File.Exists(Path.Combine(opts.InstallDir, ExeName));
                        InstallerEngine.Install(
                            opts.InstallDir,
                            createDesktopShortcut: existingDesktop,
                            enableStartup: isUpgrade ? existingStartup : true,
                            onProgress: null);
                    }
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            var app = new Application();
            var win = new SetupWindow(opts);
            app.Run(win);
            return 0;
        }

        private static SetupOptions ParseArgs(string[] args)
        {
            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "Bins");

            var opts = new SetupOptions { InstallDir = defaultDir };
            if (args == null) return opts;

            foreach (string raw in args)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string a = raw.Trim().Trim('"');
                if (a.Equals("/SILENT", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("/VERYSILENT", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--silent", StringComparison.OrdinalIgnoreCase))
                {
                    opts.Silent = true;
                }
                else if (a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) ||
                         a.Equals("/UNINSTALL", StringComparison.OrdinalIgnoreCase))
                {
                    opts.Uninstall = true;
                }
                else if (a.StartsWith("/DIR=", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = a.Substring(5).Trim().Trim('"');
                    if (!string.IsNullOrWhiteSpace(dir))
                        opts.InstallDir = dir;
                }
                else if (a.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = a.Substring(6).Trim().Trim('"');
                    if (!string.IsNullOrWhiteSpace(dir))
                        opts.InstallDir = dir;
                }
            }

            // If launched from Uninstall.exe inside the install directory, default to its own folder
            if (opts.Uninstall && string.Equals(opts.InstallDir, defaultDir, StringComparison.OrdinalIgnoreCase))
            {
                string selfDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrWhiteSpace(selfDir) && File.Exists(Path.Combine(selfDir, ExeName)))
                    opts.InstallDir = selfDir;
            }

            return opts;
        }
    }

    internal sealed class SetupWindow : Window
    {
        private readonly SetupOptions _opts;
        private readonly bool _isUpgrade;

        private CheckBox _desktopCheck;
        private CheckBox _startupCheck;
        private Button _actionBtn;
        private TextBlock _statusText;
        private Border _progressTrack;
        private Border _progressFill;
        private bool _isBusy;
        private bool _isFinished;

        private static readonly Brush BgBrush = FreezeBrush("#18181B");
        private static readonly Brush BorderBrushCol = FreezeBrush("#2C2C33");
        private static readonly Brush TextPrimary = FreezeBrush("#F4F4F5");
        private static readonly Brush TextSecondary = FreezeBrush("#A1A1AA");
        private static readonly Brush TextMuted = FreezeBrush("#71717A");
        private static readonly Brush AccentBrush = FreezeBrush("#0078D4");
        private static readonly Brush AccentHover = FreezeBrush("#1987DD");
        private static readonly Brush AccentPress = FreezeBrush("#0067B8");
        private static readonly Brush DangerBrush = FreezeBrush("#E11D48");
        private static readonly Brush DangerHover = FreezeBrush("#F43F5E");
        private static readonly Brush SuccessBrush = FreezeBrush("#10B981");

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public SetupWindow(SetupOptions opts)
        {
            _opts = opts;
            _isUpgrade = !_opts.Uninstall &&
                         File.Exists(Path.Combine(_opts.InstallDir, Program.ExeName));

            Title = _opts.Uninstall ? "Uninstall Bins" : "Install Bins";
            Width = 396;
            Height = _opts.Uninstall ? 420 : 482;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            SourceInitialized += (_, __) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    int dark = 1;
                    DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                }
                catch { }
            };

            BuildUi();
        }

        private void BuildUi()
        {
            var outer = new Border
            {
                Background = BgBrush,
                BorderBrush = BorderBrushCol,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(12),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 26,
                    ShadowDepth = 8,
                    Opacity = 0.55,
                    Color = Colors.Black
                }
            };

            outer.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && !_isBusy)
                {
                    try { DragMove(); } catch { }
                }
            };

            var root = new Grid();

            // Close button (top-right)
            var closeBtn = new Button
            {
                Content = "✕",
                Width = 32,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 12, 0),
                Background = Brushes.Transparent,
                Foreground = TextSecondary,
                BorderThickness = new Thickness(0),
                FontSize = 13,
                Cursor = Cursors.Hand,
                Focusable = false
            };
            closeBtn.Template = CreateSimpleButtonTemplate(FreezeBrush("#27272D"), FreezeBrush("#32323A"), 8);
            closeBtn.Click += (_, __) => { if (!_isBusy) Close(); };
            root.Children.Add(closeBtn);

            // Centered content stack
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(34, 38, 34, 24)
            };

            // App Icon
            var iconImg = new Image
            {
                Width = 88,
                Height = 88,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 18),
                Source = LoadEmbeddedPng("BinsSetup.app-icon.png")
            };
            RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
            stack.Children.Add(iconImg);

            // App Title
            stack.Children.Add(new TextBlock
            {
                Text = "Bins",
                FontSize = 30,
                FontWeight = FontWeights.Bold,
                Foreground = TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            // Tagline
            stack.Children.Add(new TextBlock
            {
                Text = _opts.Uninstall
                    ? "Remove Bins from your Windows 11 taskbar."
                    : "Taskbar groups, Shelf & Stash for Windows 11.",
                FontSize = 13.5,
                Foreground = TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 28)
            });

            // Options (install/upgrade mode)
            if (!_opts.Uninstall)
            {
                var optPanel = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 26)
                };

                _desktopCheck = CreateStyledCheckBox("Add a desktop shortcut",
                    isChecked: File.Exists(InstallerEngine.GetDesktopShortcutPath()));
                _desktopCheck.Margin = new Thickness(0, 0, 0, 11);
                optPanel.Children.Add(_desktopCheck);

                _startupCheck = CreateStyledCheckBox("Launch silently at Windows startup",
                    isChecked: _isUpgrade ? InstallerEngine.HasStartupEntry() : true);
                optPanel.Children.Add(_startupCheck);

                stack.Children.Add(optPanel);
            }

            // Progress bar (hidden until active)
            _progressTrack = new Border
            {
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = FreezeBrush("#27272F"),
                Margin = new Thickness(8, 0, 8, 10),
                Visibility = Visibility.Collapsed,
                ClipToBounds = true
            };
            _progressFill = new Border
            {
                Height = 5,
                Width = 0,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(2.5),
                Background = _opts.Uninstall ? DangerBrush : AccentBrush
            };
            _progressTrack.Child = _progressFill;
            stack.Children.Add(_progressTrack);

            _statusText = new TextBlock
            {
                FontSize = 12,
                Foreground = TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14),
                Visibility = Visibility.Collapsed
            };
            stack.Children.Add(_statusText);

            // Primary Pill Button
            string btnLabel = _opts.Uninstall
                ? "Uninstall"
                : (_isUpgrade ? "Update" : "Install");

            _actionBtn = new Button
            {
                Content = btnLabel,
                Height = 44,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(8, 0, 8, 16),
                Background = _opts.Uninstall ? DangerBrush : AccentBrush,
                Foreground = Brushes.White,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _actionBtn.Template = CreateSimpleButtonTemplate(
                _opts.Uninstall ? DangerHover : AccentHover,
                _opts.Uninstall ? DangerBrush : AccentPress,
                22);
            _actionBtn.Click += OnActionClick;
            stack.Children.Add(_actionBtn);

            // Footer
            stack.Children.Add(new TextBlock
            {
                Text = $"Version {AppVersion.Current}  ·  PolyForm Noncommercial 1.0.0",
                FontSize = 11.5,
                Foreground = TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            root.Children.Add(stack);
            outer.Child = root;
            Content = outer;
        }

        private async void OnActionClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            if (_isFinished)
            {
                if (!_opts.Uninstall)
                {
                    string exePath = Path.Combine(_opts.InstallDir, Program.ExeName);
                    if (File.Exists(exePath))
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo
                            {
                                FileName = exePath,
                                WorkingDirectory = _opts.InstallDir,
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                }
                Close();
                return;
            }

            _isBusy = true;
            _actionBtn.IsEnabled = false;
            _actionBtn.Opacity = 0.72;
            if (_desktopCheck != null) _desktopCheck.IsEnabled = false;
            if (_startupCheck != null) _startupCheck.IsEnabled = false;

            _progressTrack.Visibility = Visibility.Visible;
            _statusText.Visibility = Visibility.Visible;

            bool desktop = _desktopCheck?.IsChecked == true;
            bool startup = _startupCheck?.IsChecked == true;

            try
            {
                await Task.Run(() =>
                {
                    if (_opts.Uninstall)
                    {
                        InstallerEngine.Uninstall(_opts.InstallDir, ReportProgress);
                    }
                    else
                    {
                        InstallerEngine.Install(_opts.InstallDir, desktop, startup, ReportProgress);
                    }
                });

                _isFinished = true;
                _progressFill.Background = SuccessBrush;
                SetProgress(1.0, _opts.Uninstall ? "Bins has been uninstalled." : "Installed cleanly to your system.");
                _actionBtn.Content = _opts.Uninstall ? "Done" : "Launch Bins";
                _actionBtn.Background = SuccessBrush;
                _actionBtn.Template = CreateSimpleButtonTemplate(FreezeBrush("#059669"), FreezeBrush("#047857"), 22);
                _actionBtn.IsEnabled = true;
                _actionBtn.Opacity = 1.0;
            }
            catch (Exception ex)
            {
                SetProgress(0, "Error: " + ex.Message);
                _statusText.Foreground = DangerBrush;
                _actionBtn.Content = "Retry";
                _actionBtn.IsEnabled = true;
                _actionBtn.Opacity = 1.0;
                if (_desktopCheck != null) _desktopCheck.IsEnabled = true;
                if (_startupCheck != null) _startupCheck.IsEnabled = true;
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void ReportProgress(double pct, string message)
        {
            Dispatcher.BeginInvoke(new Action(() => SetProgress(pct, message)));
        }

        private void SetProgress(double pct, string message)
        {
            double trackWidth = _progressTrack.ActualWidth > 0 ? _progressTrack.ActualWidth : 286;
            _progressFill.Width = Math.Max(0, Math.Min(1, pct)) * trackWidth;
            _statusText.Text = message;
        }

        private static CheckBox CreateStyledCheckBox(string label, bool isChecked)
        {
            var cb = new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = TextPrimary,
                FontSize = 13.5,
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var tpl = new ControlTemplate(typeof(CheckBox));
            var sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            sp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var box = new FrameworkElementFactory(typeof(Border));
            box.Name = "box";
            box.SetValue(FrameworkElement.WidthProperty, 18.0);
            box.SetValue(FrameworkElement.HeightProperty, 18.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1.4));
            box.SetValue(Border.BorderBrushProperty, FreezeBrush("#52525B"));
            box.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));

            var checkMark = new FrameworkElementFactory(typeof(TextBlock));
            checkMark.Name = "mark";
            checkMark.SetValue(TextBlock.TextProperty, "✓");
            checkMark.SetValue(TextBlock.ForegroundProperty, Brushes.White);
            checkMark.SetValue(TextBlock.FontSizeProperty, 11.5);
            checkMark.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            checkMark.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            checkMark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            checkMark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(checkMark);

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            sp.AppendChild(box);
            sp.AppendChild(cp);
            tpl.VisualTree = sp;

            var checkedTrig = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrig.Setters.Add(new Setter(Border.BackgroundProperty, AccentBrush, "box"));
            checkedTrig.Setters.Add(new Setter(Border.BorderBrushProperty, AccentBrush, "box"));
            checkedTrig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "mark"));
            tpl.Triggers.Add(checkedTrig);

            cb.Template = tpl;
            return cb;
        }

        private static ControlTemplate CreateSimpleButtonTemplate(Brush hoverBg, Brush pressBg, double radius)
        {
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            tpl.Triggers.Add(hover);

            var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(Border.BackgroundProperty, pressBg, "bd"));
            tpl.Triggers.Add(press);

            return tpl;
        }

        private static BitmapImage LoadEmbeddedPng(string resourceName)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = s;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }

        private static SolidColorBrush FreezeBrush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    internal static class InstallerEngine
    {
        private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Program.AppId;
        private const string LegacyInnoUninstallRegPath = UninstallRegPath + "_is1";
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string GetStartMenuShortcutPath() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Program.AppName + ".lnk");

        public static string GetDesktopShortcutPath() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Program.AppName + ".lnk");

        public static bool HasStartupEntry()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegPath, writable: false))
                {
                    return key?.GetValue(Program.RunValueName) != null;
                }
            }
            catch { return false; }
        }

        public static void Install(string installDir, bool createDesktopShortcut, bool enableStartup, Action<double, string> onProgress)
        {
            onProgress?.Invoke(0.12, "Closing running Bins…");
            StopRunningBins(installDir);

            onProgress?.Invoke(0.32, "Extracting files…");
            Directory.CreateDirectory(installDir);

            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("BinsSetup.payload.zip"))
            {
                if (res == null)
                    throw new InvalidOperationException("Embedded payload.zip not found.");

                using (var archive = new ZipArchive(res, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string destPath = Path.Combine(installDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                        using (Stream src = entry.Open())
                        using (FileStream dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            src.CopyTo(dst);
                        }
                    }
                }
            }

            onProgress?.Invoke(0.62, "Registering uninstaller…");
            CleanupLegacyInnoInstall(installDir);
            string selfExe = Assembly.GetExecutingAssembly().Location;
            string uninstallerPath = Path.Combine(installDir, Program.UninstallerName);
            if (!string.Equals(selfExe, uninstallerPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, uninstallerPath, overwrite: true);
            }

            string targetExe = Path.Combine(installDir, Program.ExeName);
            string iconPath = Path.Combine(installDir, "app.ico");
            if (!File.Exists(iconPath)) iconPath = targetExe;

            onProgress?.Invoke(0.80, "Creating shortcuts…");
            CreateShortcut(GetStartMenuShortcutPath(), targetExe, installDir, iconPath, Program.AppName);
            if (createDesktopShortcut)
            {
                CreateShortcut(GetDesktopShortcutPath(), targetExe, installDir, iconPath, Program.AppName);
            }

            using (var runKey = Registry.CurrentUser.CreateSubKey(RunRegPath))
            {
                if (enableStartup)
                    runKey?.SetValue(Program.RunValueName, $"\"{targetExe}\" --background", RegistryValueKind.String);
                else
                    runKey?.DeleteValue(Program.RunValueName, throwOnMissingValue: false);
            }

            long sizeKb = Directory.GetFiles(installDir, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length) / 1024;

            using (var uninsKey = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
            {
                if (uninsKey != null)
                {
                    uninsKey.SetValue("DisplayName", Program.AppName);
                    uninsKey.SetValue("DisplayVersion", AppVersion.Current);
                    uninsKey.SetValue("Publisher", Program.Publisher);
                    uninsKey.SetValue("URLInfoAbout", Program.WebsiteUrl);
                    uninsKey.SetValue("DisplayIcon", targetExe);
                    uninsKey.SetValue("InstallLocation", installDir);
                    uninsKey.SetValue("UninstallString", $"\"{uninstallerPath}\" --uninstall");
                    uninsKey.SetValue("QuietUninstallString", $"\"{uninstallerPath}\" --uninstall /VERYSILENT");
                    uninsKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uninsKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    uninsKey.SetValue("EstimatedSize", (int)Math.Max(1, sizeKb), RegistryValueKind.DWord);
                }
            }

            onProgress?.Invoke(1.0, "Done");
        }

        public static void Uninstall(string installDir, Action<double, string> onProgress)
        {
            onProgress?.Invoke(0.18, "Closing running Bins…");
            StopRunningBins(installDir);

            onProgress?.Invoke(0.48, "Removing shortcuts & registry entries…");
            TryDeleteFile(GetStartMenuShortcutPath());
            TryDeleteFile(GetDesktopShortcutPath());

            try
            {
                using (var runKey = Registry.CurrentUser.OpenSubKey(RunRegPath, writable: true))
                    runKey?.DeleteValue(Program.RunValueName, throwOnMissingValue: false);
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, throwOnMissingSubKey: false);
                Registry.CurrentUser.DeleteSubKeyTree(LegacyInnoUninstallRegPath, throwOnMissingSubKey: false);
            }
            catch { }

            onProgress?.Invoke(0.78, "Removing program files…");
            if (Directory.Exists(installDir))
            {
                string selfExe = Assembly.GetExecutingAssembly().Location;
                foreach (string file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(file, selfExe, StringComparison.OrdinalIgnoreCase))
                        continue;
                    TryDeleteFile(file);
                }

                // Schedule cleanup of Uninstall.exe and installDir after this process exits
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"{installDir}\"",
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        UseShellExecute = false
                    });
                }
                catch { }
            }

            onProgress?.Invoke(1.0, "Uninstalled");
        }

        private static void StopRunningBins(string installDir)
        {
            string exePath = Path.Combine(installDir, Program.ExeName);
            var procs = Process.GetProcessesByName("Bins");
            if (procs.Length == 0) return;

            if (File.Exists(exePath))
            {
                try
                {
                    var p = Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = "--quit",
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        UseShellExecute = false
                    });
                    p?.WaitForExit(1500);
                }
                catch { }
            }

            Thread.Sleep(350);
            foreach (var proc in Process.GetProcessesByName("Bins"))
            {
                try
                {
                    proc.Kill();
                    proc.WaitForExit(1500);
                }
                catch { }
            }
            Thread.Sleep(200);
        }

        private static void CleanupLegacyInnoInstall(string installDir)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(LegacyInnoUninstallRegPath, throwOnMissingSubKey: false);
            }
            catch { }

            if (!Directory.Exists(installDir)) return;
            foreach (string pattern in new[] { "unins*.exe", "unins*.dat", "unins*.msg" })
            {
                try
                {
                    foreach (string file in Directory.GetFiles(installDir, pattern))
                    {
                        if (string.Equals(Path.GetFileName(file), Program.UninstallerName, StringComparison.OrdinalIgnoreCase))
                            continue;
                        TryDeleteFile(file);
                    }
                }
                catch { }
            }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string workDir, string iconPath, string desc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(targetPath);
            link.SetWorkingDirectory(workDir);
            link.SetIconLocation(iconPath, 0);
            link.SetDescription(desc);
            ((IPersistFile)link).Save(lnkPath, false);
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
