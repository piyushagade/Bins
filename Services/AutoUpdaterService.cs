using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WinBins.Services
{
    public sealed class UpdateDownloadProgress
    {
        public int Percent { get; set; }
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
        public string StatusText { get; set; }
    }

    public sealed class UpdateInstallResult
    {
        public bool Success { get; set; }
        public bool WasCancelled { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// Downloads, verifies, and applies a GitHub Release update in one click,
    /// supporting both Inno Setup installed copies (silent in-place upgrade + relaunch)
    /// and portable standalone Bins.exe copies (atomic swap + relaunch).
    /// </summary>
    public static class AutoUpdaterService
    {
        public static bool CanDirectUpdate(UpdateCheckResult update)
        {
            return update != null && update.IsUpdateAvailable && update.HasDirectDownload;
        }

        public static bool IsInstalledCopy()
        {
            try
            {
                string currentExe = Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(currentExe))
                    return false;

                string dir = Path.GetDirectoryName(currentExe);
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                    return false;

                if (Directory.EnumerateFiles(dir, "unins*.exe", SearchOption.TopDirectoryOnly).Any())
                    return true;

                string defaultInstallDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "Bins");
                if (string.Equals(dir.TrimEnd('\\'), defaultInstallDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch
            {
            }

            return false;
        }

        public static async Task<UpdateInstallResult> DownloadAndInstallAsync(
            UpdateCheckResult update,
            ConfigService configService,
            Action onRequestCleanExit,
            IProgress<UpdateDownloadProgress> progress,
            CancellationToken cancellationToken)
        {
            if (update == null || !update.HasDirectDownload)
            {
                return new UpdateInstallResult
                {
                    Success = false,
                    ErrorMessage = "No downloadable release package was found for this version."
                };
            }

            bool isInstalled = IsInstalledCopy();
            bool useInstaller;
            string downloadUrl;
            string assetFileName;
            long expectedSize;

            if (isInstalled && !string.IsNullOrWhiteSpace(update.InstallerDownloadUrl))
            {
                useInstaller = true;
                downloadUrl = update.InstallerDownloadUrl;
                assetFileName = SanitizeFileName(update.InstallerFileName, $"Bins-Setup-{update.LatestVersion}.exe");
                expectedSize = update.InstallerSizeBytes;
            }
            else if (!isInstalled && !string.IsNullOrWhiteSpace(update.PortableExeDownloadUrl))
            {
                useInstaller = false;
                downloadUrl = update.PortableExeDownloadUrl;
                assetFileName = SanitizeFileName(update.PortableFileName, "Bins.exe");
                expectedSize = update.PortableSizeBytes;
            }
            else if (!string.IsNullOrWhiteSpace(update.InstallerDownloadUrl))
            {
                useInstaller = true;
                downloadUrl = update.InstallerDownloadUrl;
                assetFileName = SanitizeFileName(update.InstallerFileName, $"Bins-Setup-{update.LatestVersion}.exe");
                expectedSize = update.InstallerSizeBytes;
            }
            else
            {
                useInstaller = false;
                downloadUrl = update.PortableExeDownloadUrl;
                assetFileName = SanitizeFileName(update.PortableFileName, "Bins.exe");
                expectedSize = update.PortableSizeBytes;
            }

            if (!IsTrustedHttpsDownloadUrl(downloadUrl))
            {
                return new UpdateInstallResult
                {
                    Success = false,
                    ErrorMessage = "Update download URL is not a trusted GitHub HTTPS link."
                };
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "WinBinsUpdate");
            string downloadedPath = Path.Combine(tempDir, assetFileName);

            try
            {
                Directory.CreateDirectory(tempDir);
                TryDeleteFile(downloadedPath);

                progress?.Report(new UpdateDownloadProgress
                {
                    Percent = 0,
                    BytesReceived = 0,
                    TotalBytes = expectedSize,
                    StatusText = L.T("update.status.downloading", update.LatestVersion)
                });

                await Task.Run(() => DownloadFileSync(downloadUrl, downloadedPath, expectedSize, update.LatestVersion, progress, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(new UpdateDownloadProgress
                {
                    Percent = 100,
                    BytesReceived = new FileInfo(downloadedPath).Length,
                    TotalBytes = new FileInfo(downloadedPath).Length,
                    StatusText = L.T("update.status.verifying")
                });

                string stagedPayloadPath = VerifyAndStagePayload(downloadedPath, tempDir, useInstaller, out string verifyError);
                if (string.IsNullOrWhiteSpace(stagedPayloadPath))
                {
                    TryDeleteFile(downloadedPath);
                    return new UpdateInstallResult
                    {
                        Success = false,
                        ErrorMessage = verifyError ?? "Downloaded update package failed integrity validation."
                    };
                }

                // Persist latest configuration cleanly before exiting
                try { configService?.Save(notify: false); } catch { }

                progress?.Report(new UpdateDownloadProgress
                {
                    Percent = 100,
                    BytesReceived = expectedSize,
                    TotalBytes = expectedSize,
                    StatusText = L.T("update.status.installing")
                });

                string currentExe = Process.GetCurrentProcess().MainModule?.FileName;
                int currentPid = Process.GetCurrentProcess().Id;
                string scriptPath = Path.Combine(tempDir, "apply_update.cmd");

                string scriptContent = useInstaller
                    ? BuildInstallerUpdateScript(stagedPayloadPath, currentExe, isInstalled, currentPid)
                    : BuildPortableUpdateScript(stagedPayloadPath, currentExe, currentPid);

                File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c \"\"{scriptPath}\"\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = tempDir
                };
                Process.Start(psi);

                // Request graceful app exit so the installer/swapper can replace Bins.exe immediately
                onRequestCleanExit?.Invoke();

                return new UpdateInstallResult { Success = true };
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(downloadedPath);
                return new UpdateInstallResult
                {
                    Success = false,
                    WasCancelled = true,
                    ErrorMessage = "Update download was cancelled."
                };
            }
            catch (Exception ex)
            {
                TryDeleteFile(downloadedPath);
                return new UpdateInstallResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        private static void DownloadFileSync(
            string url,
            string destinationPath,
            long expectedSize,
            string version,
            IProgress<UpdateDownloadProgress> progress,
            CancellationToken cancellationToken)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "WinBins/" + AppVersion.Current;
            req.AllowAutoRedirect = true;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;

            using (cancellationToken.Register(() => { try { req.Abort(); } catch { } }))
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (Stream netStream = resp.GetResponseStream())
            {
                if (netStream == null)
                    throw new IOException("Empty response stream from GitHub.");

                long totalBytes = resp.ContentLength > 0 ? resp.ContentLength : expectedSize;
                long received = 0;
                int lastReportedPercent = -1;
                int lastReportTick = Environment.TickCount;

                byte[] buffer = new byte[65536];
                using (var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    int read;
                    while ((read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        fs.Write(buffer, 0, read);
                        received += read;

                        int pct = totalBytes > 0
                            ? (int)Math.Max(0, Math.Min(100, (received * 100L) / totalBytes))
                            : 0;
                        int now = Environment.TickCount;
                        if (pct != lastReportedPercent || Math.Abs(now - lastReportTick) >= 120)
                        {
                            lastReportedPercent = pct;
                            lastReportTick = now;
                            progress?.Report(new UpdateDownloadProgress
                            {
                                Percent = pct,
                                BytesReceived = received,
                                TotalBytes = totalBytes,
                                StatusText = L.T("update.status.downloading", version)
                            });
                        }
                    }
                }

                if (totalBytes > 0 && received != totalBytes)
                {
                    throw new IOException($"Incomplete download ({received:N0} of {totalBytes:N0} bytes received).");
                }
            }
        }

        private static string VerifyAndStagePayload(string downloadedPath, string tempDir, bool useInstaller, out string error)
        {
            error = null;
            if (!File.Exists(downloadedPath))
            {
                error = "Downloaded update file is missing.";
                return null;
            }

            var fi = new FileInfo(downloadedPath);
            if (fi.Length < 65536)
            {
                error = "Downloaded update file is unexpectedly small or corrupted.";
                return null;
            }

            bool isZip = downloadedPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (isZip)
            {
                if (!HasFileHeader(downloadedPath, 0x50, 0x4B)) // 'P', 'K'
                {
                    error = "Downloaded archive is not a valid ZIP package.";
                    return null;
                }

                string extractedExe = Path.Combine(tempDir, "Bins.new.exe");
                TryDeleteFile(extractedExe);
                using (ZipArchive zip = ZipFile.OpenRead(downloadedPath))
                {
                    ZipArchiveEntry exeEntry = zip.Entries.FirstOrDefault(e =>
                        string.Equals(e.Name, "Bins.exe", StringComparison.OrdinalIgnoreCase));
                    if (exeEntry == null)
                    {
                        error = "Downloaded archive does not contain Bins.exe.";
                        return null;
                    }
                    exeEntry.ExtractToFile(extractedExe, overwrite: true);
                }

                if (!HasFileHeader(extractedExe, 0x4D, 0x5A)) // 'M', 'Z'
                {
                    TryDeleteFile(extractedExe);
                    error = "Extracted Bins.exe is not a valid Windows executable.";
                    return null;
                }

                TryDeleteFile(downloadedPath);
                return extractedExe;
            }

            if (!HasFileHeader(downloadedPath, 0x4D, 0x5A)) // 'M', 'Z'
            {
                error = useInstaller
                    ? "Downloaded installer is not a valid Windows executable."
                    : "Downloaded file is not a valid Windows executable.";
                return null;
            }

            return downloadedPath;
        }

        private static bool HasFileHeader(string path, byte b0, byte b1)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < 2)
                        return false;
                    return fs.ReadByte() == b0 && fs.ReadByte() == b1;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string BuildInstallerUpdateScript(string setupExePath, string currentExePath, bool isInstalled, int pid)
        {
            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "Bins");
            string targetDir = isInstalled && !string.IsNullOrWhiteSpace(currentExePath)
                ? Path.GetDirectoryName(currentExePath)
                : defaultDir;
            string targetExe = Path.Combine(targetDir, "Bins.exe");

            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine($"set \"PID={pid}\"");
            sb.AppendLine("for /L %%i in (1,1,20) do (");
            sb.AppendLine("  tasklist /FI \"PID eq %PID%\" 2>nul | find /I \"%PID%\" >nul");
            sb.AppendLine("  if errorlevel 1 goto :ready");
            sb.AppendLine("  ping -n 1 -w 500 127.0.0.1 >nul");
            sb.AppendLine(")");
            sb.AppendLine(":ready");
            sb.AppendLine($"\"{setupExePath}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS \"/DIR={targetDir}\"");
            sb.AppendLine("if exist \"" + targetExe + "\" (");
            sb.AppendLine("  start \"\" \"" + targetExe + "\"");
            sb.AppendLine(")");
            sb.AppendLine($"del /f /q \"{setupExePath}\" >nul 2>&1");
            sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");
            return sb.ToString();
        }

        private static string BuildPortableUpdateScript(string newExePath, string currentExePath, int pid)
        {
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine($"set \"PID={pid}\"");
            sb.AppendLine("for /L %%i in (1,1,20) do (");
            sb.AppendLine("  tasklist /FI \"PID eq %PID%\" 2>nul | find /I \"%PID%\" >nul");
            sb.AppendLine("  if errorlevel 1 goto :ready");
            sb.AppendLine("  ping -n 1 -w 500 127.0.0.1 >nul");
            sb.AppendLine(")");
            sb.AppendLine(":ready");
            sb.AppendLine("for /L %%r in (1,1,8) do (");
            sb.AppendLine($"  copy /Y \"{newExePath}\" \"{currentExePath}\" >nul 2>&1");
            sb.AppendLine("  if not errorlevel 1 goto :relaunch");
            sb.AppendLine("  ping -n 1 -w 500 127.0.0.1 >nul");
            sb.AppendLine(")");
            sb.AppendLine(":relaunch");
            sb.AppendLine($"start \"\" \"{currentExePath}\"");
            sb.AppendLine($"del /f /q \"{newExePath}\" >nul 2>&1");
            sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");
            return sb.ToString();
        }

        private static bool IsTrustedHttpsDownloadUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;

            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
                return false;

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;

            string host = uri.Host ?? string.Empty;
            return host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        private static string SanitizeFileName(string rawName, string fallback)
        {
            string name = string.IsNullOrWhiteSpace(rawName) ? fallback : Path.GetFileName(rawName.Trim());
            if (string.IsNullOrWhiteSpace(name))
                name = fallback;

            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }
            return name;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
