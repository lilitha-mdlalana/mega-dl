using System.Net;
using MegaDl.Core.Api;
using MegaDl.Core.Transfers;
using Xunit;

namespace MegaDl.Core.Tests;

/// <summary>
/// MEGA's download URLs (from the "g" command) are temporary: once one expires, every chunk
/// request against it gets 403 Forbidden. A long download has to ask for a fresh URL and
/// carry on, instead of failing until the user removes and re-adds the whole download.
/// </summary>
public class DownloadUrlRefreshTests
{
    private const int FileSize = 2_000_000; // several download chunks at ChunkMultiplier 1

    [Fact]
    public async Task Expired_url_is_refreshed_once_and_the_download_completes()
    {
        var (plaintext, ciphertext, key) = TestFiles.MakeEncrypted(FileSize);
        var info = new RemoteFileInfo("file.bin", FileSize, "http://fake/expired", key);
        using var http = new HttpClient(new FakeMega(ciphertext, liveBase: "/fresh/"));

        int refreshes = 0;
        Task<string> Refresh(CancellationToken _)
        {
            Interlocked.Increment(ref refreshes);
            return Task.FromResult("http://fake/fresh");
        }

        using var dir = new TempDir();
        string dest = Path.Combine(dir.Path, "file.bin");
        using var download = new ResumableDownload(http, info, dest, new DownloadOptions(Workers: 4, ChunkMultiplier: 1),
            refreshDownloadUrl: Refresh);

        bool ok = await download.RunAsync(CancellationToken.None);

        Assert.True(ok);
        Assert.Equal(plaintext, await File.ReadAllBytesAsync(dest));
        // Four workers all hit the dead URL at once; only one of them should ask MEGA again.
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public async Task Gives_up_with_403_when_fresh_urls_keep_being_refused()
    {
        var (_, ciphertext, key) = TestFiles.MakeEncrypted(FileSize);
        var info = new RemoteFileInfo("file.bin", FileSize, "http://fake/dead0", key);
        using var http = new HttpClient(new FakeMega(ciphertext, liveBase: "/never/"));

        int refreshes = 0;
        Task<string> Refresh(CancellationToken _) =>
            Task.FromResult($"http://fake/dead{Interlocked.Increment(ref refreshes)}");

        using var dir = new TempDir();
        using var download = new ResumableDownload(http, info, Path.Combine(dir.Path, "file.bin"),
            new DownloadOptions(Workers: 1, ChunkMultiplier: 1), refreshDownloadUrl: Refresh);

        var ex = await Assert.ThrowsAnyAsync<HttpRequestException>(() => download.RunAsync(CancellationToken.None));

        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Equal(ResumableDownload.MaxUrlRefreshesPerChunk, refreshes);
    }

    [Fact]
    public async Task Without_a_refresher_a_403_still_fails_the_download()
    {
        var (_, ciphertext, key) = TestFiles.MakeEncrypted(FileSize);
        var info = new RemoteFileInfo("file.bin", FileSize, "http://fake/expired", key);
        using var http = new HttpClient(new FakeMega(ciphertext, liveBase: "/fresh/"));

        using var dir = new TempDir();
        using var download = new ResumableDownload(http, info, Path.Combine(dir.Path, "file.bin"),
            new DownloadOptions(Workers: 1, ChunkMultiplier: 1));

        var ex = await Assert.ThrowsAnyAsync<HttpRequestException>(() => download.RunAsync(CancellationToken.None));
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
    }

    /// <summary>Serves chunks only under <paramref name="liveBase"/>; any other URL is "expired" (403).</summary>
    private sealed class FakeMega(byte[] ciphertext, string liveBase) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uri uri = request.RequestUri!;
            if (!uri.AbsolutePath.StartsWith(liveBase, StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new ByteArrayContent(TestFiles.Slice(ciphertext, uri)) });
        }
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "megadl-url-test-" + Guid.NewGuid());
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
