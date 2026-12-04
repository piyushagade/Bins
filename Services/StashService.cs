using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace WinBins.Services
{
    public sealed class StashEntry
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public long SizeBytes { get; set; }
        public DateTime AddedUtc { get; set; }
        public bool IsTemporaryFile { get; set; }

        public string ParentFolderName
        {
            get
            {
                try
                {
                    string dir = System.IO.Path.GetDirectoryName(Path);
                    if (string.IsNullOrEmpty(dir))
                        return string.Empty;
                    string leaf = System.IO.Path.GetFileName(dir);
                    return string.IsNullOrEmpty(leaf) ? dir : leaf;
                }
                catch
                {
                    return string.Empty;
                }
            }
        }
    }

    /// <summary>
    /// Holds ephemeral staged files and folders for the Stash taskbar drop tray.
    /// </summary>
    public sealed class StashService : IDisposable
    {
        private readonly object _lock = new object();
        private readonly List<StashEntry> _entries = new List<StashEntry>();
        private readonly string _tempDir;

        public event Action StashChanged;

        public StashService()
        {
            _tempDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinBins",
                "stash");
        }

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _entries.Count;
                }
            }
        }

        public List<StashEntry> GetEntries()
        {
            lock (_lock)
            {
                return _entries.ToList();
            }
        }

        public List<string> GetExistingPaths()
        {
            lock (_lock)
            {
                return _entries
                    .Select(e => e.Path)
                    .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                    .ToList();
            }
        }

        public int AddPaths(IEnumerable<string> paths, bool isTemporary = false)
        {
            if (paths == null)
                return 0;

            int added = 0;
            lock (_lock)
            {
                foreach (string raw in paths)
                {
                    if (string.IsNullOrWhiteSpace(raw))
                        continue;

                    string fullPath;
                    try
                    {
                        fullPath = Path.GetFullPath(raw.Trim());
                    }
                    catch
                    {
                        continue;
                    }

                    bool isDir = Directory.Exists(fullPath);
                    bool isFile = !isDir && File.Exists(fullPath);
                    if (!isDir && !isFile)
                        continue;

                    if (_entries.Any(e => string.Equals(e.Path, fullPath, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    string name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (string.IsNullOrWhiteSpace(name))
                        name = fullPath;

                    long size = 0;
                    if (isFile)
                    {
                        try { size = new FileInfo(fullPath).Length; } catch { }
                    }

                    _entries.Add(new StashEntry
                    {
                        Path = fullPath,
                        Name = name,
                        IsDirectory = isDir,
                        SizeBytes = size,
                        AddedUtc = DateTime.UtcNow,
                        IsTemporaryFile = isTemporary
                    });
                    added++;
                }
            }

            if (added > 0)
            {
                StashChanged?.Invoke();
            }

            return added;
        }

        public int TryPasteFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var list = Clipboard.GetFileDropList();
                    if (list != null && list.Count > 0)
                    {
                        var paths = new List<string>(list.Count);
                        foreach (string s in list)
                        {
                            if (!string.IsNullOrWhiteSpace(s))
                                paths.Add(s);
                        }
                        return AddPaths(paths);
                    }
                }

                if (Clipboard.ContainsImage())
                {
                    BitmapSource image = Clipboard.GetImage();
                    if (image != null)
                    {
                        Directory.CreateDirectory(_tempDir);
                        string fileName = $"Stash_Image_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
                        string outPath = Path.Combine(_tempDir, fileName);
                        using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            encoder.Save(fs);
                        }
                        return AddPaths(new[] { outPath }, isTemporary: true);
                    }
                }
            }
            catch
            {
            }

            return 0;
        }

        public bool Remove(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            StashEntry removed = null;
            lock (_lock)
            {
                int idx = _entries.FindIndex(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    removed = _entries[idx];
                    _entries.RemoveAt(idx);
                }
            }

            if (removed != null)
            {
                if (removed.IsTemporaryFile)
                    TryDeleteTempFile(removed.Path);

                StashChanged?.Invoke();
                return true;
            }

            return false;
        }

        public void RemoveMany(IEnumerable<string> paths)
        {
            if (paths == null)
                return;

            var toDelete = new List<string>();
            bool changed = false;
            var set = new HashSet<string>(paths.Where(p => !string.IsNullOrWhiteSpace(p)), StringComparer.OrdinalIgnoreCase);
            if (set.Count == 0)
                return;

            lock (_lock)
            {
                for (int i = _entries.Count - 1; i >= 0; i--)
                {
                    if (set.Contains(_entries[i].Path))
                    {
                        if (_entries[i].IsTemporaryFile)
                            toDelete.Add(_entries[i].Path);
                        _entries.RemoveAt(i);
                        changed = true;
                    }
                }
            }

            foreach (string p in toDelete)
                TryDeleteTempFile(p);

            if (changed)
                StashChanged?.Invoke();
        }

        public void Clear()
        {
            List<string> tempFiles;
            bool hadItems;
            lock (_lock)
            {
                hadItems = _entries.Count > 0;
                tempFiles = _entries.Where(e => e.IsTemporaryFile).Select(e => e.Path).ToList();
                _entries.Clear();
            }

            foreach (string p in tempFiles)
                TryDeleteTempFile(p);

            if (hadItems)
                StashChanged?.Invoke();
        }

        private static void TryDeleteTempFile(string path)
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

        public void Dispose()
        {
            Clear();
        }
    }
}
