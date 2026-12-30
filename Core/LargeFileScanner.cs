namespace KWin.Core
{
    /// <summary>One row of a large file scan: a file, or a direct subfolder of the scanned folder.</summary>
    public sealed record SizedItem(string Path, long Bytes, DateTime Modified, bool IsFolder, bool IsProtected);

    /// <summary>
    /// Finds what takes up space below a folder. Read-only, and links are never followed
    /// (see <see cref="SafeFileWalker"/>).
    /// </summary>
    public static class LargeFileScanner
    {
        private static readonly string[] ProtectedFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetEnvironmentVariable("ProgramW6432") ?? "",
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        }.Where(f => f.Length > 0).ToArray();

        /// <summary>
        /// True for files K-Win lists but never deletes: Windows and installed programs, system
        /// files, and anything directly in a drive's root (page file, hibernation file).
        /// </summary>
        public static bool IsProtected(FileInfo file)
        {
            string full = file.FullName;
            if (file.Directory?.Parent == null) return true;
            if (ProtectedFolders.Any(f => full.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
                return true;
            if (full.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) ||
                full.Contains(@"\System Volume Information\", StringComparison.OrdinalIgnoreCase))
                return true;
            // A file that does not exist reports every attribute flag, so it counts as protected.
            try { return file.Attributes.HasFlag(FileAttributes.System); }
            catch { return true; }
        }

        /// <summary>
        /// The <paramref name="top"/> largest files of at least <paramref name="minBytes"/> anywhere below
        /// <paramref name="root"/>, plus the direct subfolders of that size, largest first.
        /// </summary>
        public static List<SizedItem> Scan(string root, long minBytes, int top = 200,
            IProgress<int>? progress = null, CancellationToken ct = default)
        {
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            var largest = new PriorityQueue<FileInfo, long>(); // smallest of the kept files comes out first
            var folders = new Dictionary<string, (long Bytes, DateTime Modified)>(StringComparer.OrdinalIgnoreCase);
            int seen = 0;

            foreach (var file in SafeFileWalker.EnumerateFiles(prefix))
            {
                ct.ThrowIfCancellationRequested();
                if (++seen % 500 == 0) progress?.Report(seen);

                long length;
                DateTime modified;
                try { length = file.Length; modified = file.LastWriteTime; }
                catch { continue; } // deleted meanwhile

                int slash = file.FullName.IndexOf('\\', prefix.Length);
                if (slash >= 0)
                {
                    string folder = file.FullName[..slash];
                    folders.TryGetValue(folder, out var total);
                    folders[folder] = (total.Bytes + length, modified > total.Modified ? modified : total.Modified);
                }

                if (length < minBytes) continue;
                largest.Enqueue(file, length);
                if (largest.Count > top) largest.Dequeue();
            }

            var result = new List<SizedItem>();
            while (largest.TryDequeue(out var f, out long bytes))
                result.Add(new SizedItem(f.FullName, bytes, f.LastWriteTime, false, IsProtected(f)));
            result.AddRange(folders.Where(f => f.Value.Bytes >= minBytes)
                .Select(f => new SizedItem(f.Key, f.Value.Bytes, f.Value.Modified, true, true)));
            return result.OrderByDescending(i => i.Bytes).ToList();
        }
    }
}
