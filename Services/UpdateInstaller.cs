using System.Net.Http.Headers;
using System.Security.Cryptography;
using KWin.Models;
using KWin.Utils;

namespace KWin.Services
{
    /// <summary>
    /// Replaces the running portable exe with the one from the official release. Runs only when the
    /// user asks for it. The download is used only if its size and SHA-256 match what GitHub reports.
    /// (This detects a damaged or altered download; the exe itself is not code-signed.)
    /// </summary>
    public sealed class UpdateInstaller
    {
        private const string DownloadSuffix = ".download";
        private const string OldSuffix = ".old";

        private readonly HttpMessageHandler? _handler;

        /// <param name="handler">Injected in tests; null = real network.</param>
        public UpdateInstaller(HttpMessageHandler? handler = null) => _handler = handler;

        /// <summary>
        /// Downloads the new exe next to <paramref name="exePath"/> and swaps them. The path stays the
        /// same, so shortcuts keep working. On any failure the current exe is left as it was.
        /// </summary>
        public async Task<Result<bool>> DownloadAndReplaceAsync(ReleaseInfo release, string exePath,
            IProgress<int>? percent = null, CancellationToken ct = default)
        {
            string download = exePath + DownloadSuffix;
            string old = exePath + OldSuffix;
            try
            {
                if (release.ExeUrl == null || release.ExeSha256 == null)
                    return Result<bool>.Fail("This release has no verifiable K-Win download.");

                using var http = _handler == null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
                http.Timeout = TimeSpan.FromMinutes(15);
                http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("K-win", release.Version.ToString()));

                if (!await DownloadAsync(http, release, download, percent, ct))
                    return Fail(download, "The downloaded file does not match the published checksum.");

                // Windows lets a running exe be renamed, but not overwritten.
                File.Move(exePath, old, overwrite: true);
                try { File.Move(download, exePath); }
                catch
                {
                    File.Move(old, exePath);
                    throw;
                }
                return Result<bool>.Ok(true);
            }
            catch (Exception ex)
            {
                Logger.Instance.Error("InstallUpdate", exePath, ex);
                return Fail(download, ex.Message);
            }
        }

        /// <summary>Saves the release exe to <paramref name="path"/>; false when it is not the published file.</summary>
        private static async Task<bool> DownloadAsync(HttpClient http, ReleaseInfo release, string path,
            IProgress<int>? percent, CancellationToken ct)
        {
            using var response = await http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var target = File.Create(path);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long total = 0;
            int shown = -1, read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                total += read;
                if (total > release.ExeSize) return false; // larger than published
                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                int p = (int)(total * 100 / release.ExeSize);
                if (p != shown) percent?.Report(shown = p);
            }
            return total == release.ExeSize &&
                Convert.ToHexString(hash.GetHashAndReset()).Equals(release.ExeSha256, StringComparison.OrdinalIgnoreCase);
        }

        private static Result<bool> Fail(string download, string reason)
        {
            try { File.Delete(download); } catch { /* left behind; overwritten next time */ }
            return Result<bool>.Fail(reason);
        }

        /// <summary>Deletes the previous version left by an update. It may still be closing, so retry.</summary>
        public static async Task RemoveOldVersionAsync(string exePath)
        {
            string old = exePath + OldSuffix;
            for (int i = 0; i < 10 && File.Exists(old); i++)
            {
                try { File.Delete(old); }
                catch { await Task.Delay(1000); }
            }
        }
    }
}
