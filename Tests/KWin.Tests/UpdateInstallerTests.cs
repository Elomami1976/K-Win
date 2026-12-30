using System.Net;
using System.Security.Cryptography;
using System.Text;
using KWin.Services;
using Xunit;

namespace KWin.Tests
{
    public class UpdateInstallerTests
    {
        private sealed class Serve(string body) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body)) });
        }

        private const string Url = "https://github.com/Elomami1976/K-Win/releases/download/v9.0.0/K-Win-9.0.0.exe";

        private static ReleaseInfo Release(string published, string url = Url)
        {
            string sha = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(published))).ToLowerInvariant();
            return UpdateChecker.ParseRelease($$"""
                {"tag_name":"v9.0.0","html_url":"https://github.com/Elomami1976/K-Win/releases/tag/v9.0.0",
                 "assets":[{"name":"K-Win-9.0.0.exe","size":{{published.Length}},"digest":"sha256:{{sha}}",
                            "browser_download_url":"{{url}}"}]}
                """)!;
        }

        [Fact]
        public async Task Replaces_the_exe_and_later_removes_the_old_one()
        {
            using var temp = new TempDirectory();
            string exe = temp.File("K-win.exe", "old version");

            var result = await new UpdateInstaller(new Serve("new version")).DownloadAndReplaceAsync(Release("new version"), exe);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("new version", File.ReadAllText(exe));
            Assert.Equal("old version", File.ReadAllText(exe + ".old"));
            await UpdateInstaller.RemoveOldVersionAsync(exe);
            Assert.False(File.Exists(exe + ".old"));
        }

        [Theory]
        [InlineData("tampered!!!")] // same size, different content
        [InlineData("short")]
        [InlineData("much longer than what was published")]
        public async Task Keeps_the_current_exe_when_the_download_does_not_match(string served)
        {
            using var temp = new TempDirectory();
            string exe = temp.File("K-win.exe", "old version");

            var result = await new UpdateInstaller(new Serve(served)).DownloadAndReplaceAsync(Release("new version"), exe);

            Assert.False(result.Success);
            Assert.Equal("old version", File.ReadAllText(exe));
            Assert.False(File.Exists(exe + ".download"));
        }

        [Fact]
        public void Ignores_downloads_from_anywhere_else()
        {
            Assert.Null(Release("x", "https://example.com/K-Win-9.0.0.exe").ExeUrl);
        }
    }
}
