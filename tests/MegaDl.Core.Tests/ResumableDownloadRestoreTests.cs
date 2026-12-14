using System.Net;
using MegaDl.Core.Api;
using MegaDl.Core.Transfers;
using Xunit;

namespace MegaDl.Core.Tests;

/// <summary>
/// Phase 5's queue persistence claims a restarted download picks up exactly where it left
/// off, integrity check included. This proves it end to end: start a download, "crash" it
/// partway through (cancel), then — in a brand new ResumableDownload instance, as a restart
/// would create — seed it from the first instance's DoneChunkIds and finish. If the MAC
/// replay in SeedCompletedChunksAsync were wrong, this would fail with a MAC mismatch
/// (returns false) rather than a clean exception, so it's worth a real assertion on content.
/// </summary>
public class ResumableDownloadRestoreTests
{
    [Fact]
    public async Task Seeding_from_a_prior_sessions_progress_still_passes_the_integrity_check()
    {
        var (plaintext, ciphertext, fileKey) = TestFiles.MakeEncrypted(2_000_000); // spans several of MEGA's ramp chunks
        var info = new RemoteFileInfo("file.bin", plaintext.Length, "http://fake/file", fileKey);

        string tempDir = Path.Combine(Path.GetTempPath(), "megadl-resume-test-" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        string destPath = Path.Combine(tempDir, "file.bin");
        try
        {
            using var cts = new CancellationTokenSource();
            var handler = new SlicingHandler(ciphertext, onSecondRequest: () => cts.Cancel());
            using var http = new HttpClient(handler);

            // Session 1: downloads one chunk, then "crashes" (cancelled) partway through the next.
            var download1 = new ResumableDownload(http, info, destPath, new DownloadOptions(Workers: 1));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download1.RunAsync(cts.Token));

            List<long> doneChunkIds = [.. download1.DoneChunkIds];
            Assert.Single(doneChunkIds); // exactly chunk 1 finished before the cancel fired
            download1.Dispose();

            // Session 2: a fresh instance — as a real restart would create — seeded from session 1.
            var download2 = new ResumableDownload(http, info, destPath, new DownloadOptions(Workers: 1));
            await download2.SeedCompletedChunksAsync(doneChunkIds);
            bool ok = await download2.RunAsync(CancellationToken.None);
            download2.Dispose();

            Assert.True(ok, "Integrity check failed — the MAC replay in SeedCompletedChunksAsync produced a wrong meta-MAC.");
            Assert.Equal(plaintext, await File.ReadAllBytesAsync(destPath));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class SlicingHandler(byte[] ciphertext, Action onSecondRequest) : HttpMessageHandler
    {
        private int _count;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _count) == 2) onSecondRequest();
            ct.ThrowIfCancellationRequested();

            byte[] slice = TestFiles.Slice(ciphertext, request.RequestUri!);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(slice) });
        }
    }
}
