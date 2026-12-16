namespace MegaDl.Core.Transfers;

/// <summary>
/// Decides whether a download can be skipped because the file is already on disk.
///
/// A finished download only ever appears under its final name after the meta-MAC check
/// passed (in-progress data lives in "&lt;name&gt;.part"), so a file at the destination
/// path with exactly MEGA's reported size is treated as the same file. A file with the
/// same name but a different size is not: it gets downloaded (and overwritten) as before.
/// </summary>
public static class ExistingFile
{
    public static bool IsAlreadyDownloaded(string destinationPath, long expectedSize)
    {
        try
        {
            var info = new FileInfo(destinationPath);
            return info.Exists && info.Length == expectedSize;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
