using KWin.Core;
using Xunit;

namespace KWin.Tests
{
    public class LargeFileScannerTests
    {
        [Fact]
        public void Lists_large_files_and_direct_subfolders_largest_first()
        {
            using var temp = new TempDirectory();
            temp.File("big.bin", new string('x', 300));
            temp.File(@"sub\deep\mid.bin", new string('x', 200));
            temp.File(@"sub\small.bin", new string('x', 60));
            temp.File("tiny.bin", "x");

            var found = LargeFileScanner.Scan(temp.Path, minBytes: 100);

            Assert.Equal(new[] { "big.bin", "sub", "mid.bin" }, found.Select(f => System.IO.Path.GetFileName(f.Path)));
            Assert.Equal(260, found[1].Bytes);
            Assert.True(found[1].IsFolder);
            Assert.True(found[1].IsProtected); // folders are never deleted
            Assert.False(found[0].IsProtected);
        }

        [Fact]
        public void Keeps_only_the_largest_files()
        {
            using var temp = new TempDirectory();
            for (int i = 1; i <= 5; i++) temp.File($"f{i}", new string('x', i * 10));

            var found = LargeFileScanner.Scan(temp.Path, minBytes: 1, top: 2);

            Assert.Equal(new[] { 50L, 40L }, found.Select(f => f.Bytes));
        }

        [Fact]
        public void Does_not_follow_junctions()
        {
            using var temp = new TempDirectory();
            using var outside = new TempDirectory();
            outside.File("secret.bin", new string('x', 500));
            TempDirectory.CreateJunction(System.IO.Path.Combine(temp.Path, "link"), outside.Path);

            Assert.Empty(LargeFileScanner.Scan(temp.Path, minBytes: 1));
        }

        [Fact]
        public void Protects_windows_and_drive_root_files()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string drive = System.IO.Path.GetPathRoot(windows)!;
            Assert.True(LargeFileScanner.IsProtected(new FileInfo(System.IO.Path.Combine(windows, "explorer.exe"))));
            Assert.True(LargeFileScanner.IsProtected(new FileInfo(System.IO.Path.Combine(drive, "pagefile.sys"))));
        }
    }
}
