using MegaDl.Core.Transfers;
using Xunit;

namespace MegaDl.Core.Tests;

/// <summary>
/// Re-queuing a file (or a whole folder) that's already on disk shouldn't download it again:
/// a file at the destination path with MEGA's reported size counts as already downloaded.
/// </summary>
public class ExistingFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "megadl-existing-test-" + Guid.NewGuid());

    public ExistingFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void File_with_matching_size_is_already_downloaded()
    {
        string path = Path.Combine(_dir, "a.bin");
        File.WriteAllBytes(path, new byte[1234]);

        Assert.True(ExistingFile.IsAlreadyDownloaded(path, 1234));
    }

    [Fact]
    public void Missing_file_is_not_downloaded()
    {
        Assert.False(ExistingFile.IsAlreadyDownloaded(Path.Combine(_dir, "nope.bin"), 1234));
    }

    [Fact]
    public void File_with_different_size_is_not_downloaded()
    {
        string path = Path.Combine(_dir, "a.bin");
        File.WriteAllBytes(path, new byte[100]);

        Assert.False(ExistingFile.IsAlreadyDownloaded(path, 1234));
    }

    [Fact]
    public void Empty_remote_file_matches_empty_local_file()
    {
        string path = Path.Combine(_dir, "empty.txt");
        File.WriteAllBytes(path, []);

        Assert.True(ExistingFile.IsAlreadyDownloaded(path, 0));
    }

    [Fact]
    public void Only_a_part_file_on_disk_is_not_downloaded()
    {
        string path = Path.Combine(_dir, "a.bin");
        File.WriteAllBytes(path + ".part", new byte[1234]);

        Assert.False(ExistingFile.IsAlreadyDownloaded(path, 1234));
    }
}
