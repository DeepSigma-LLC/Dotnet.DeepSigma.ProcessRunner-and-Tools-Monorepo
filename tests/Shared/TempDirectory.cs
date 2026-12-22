using System.Text;

namespace DeepSigma.TestSupport;

/// <summary>
/// A temporary directory, deleted with everything in it when disposed. Deletion also handles
/// read-only files, such as git's object files, which a plain recursive delete refuses on Windows.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    /// <summary>Creates a new, empty directory under the system temp folder.</summary>
    /// <param name="prefix">Start of the directory name, to make leftovers easy to identify.</param>
    public TempDirectory(string prefix = "ds-test-") => Path = Directory.CreateTempSubdirectory(prefix).FullName;

    /// <summary>The directory's full path.</summary>
    public string Path { get; }

    /// <summary>A path inside the directory. Nothing is created.</summary>
    public string Child(string relative) => System.IO.Path.Combine(Path, relative);

    /// <summary>Writes a text file (UTF-8 without a byte-order mark by default), creating folders as needed.</summary>
    public string Write(string relative, string contents, Encoding? encoding = null)
    {
        string full = Prepare(relative);
        File.WriteAllText(full, contents, encoding ?? new UTF8Encoding(false));
        return full;
    }

    /// <summary>Writes a binary file, creating folders as needed.</summary>
    public string WriteBytes(string relative, byte[] contents)
    {
        string full = Prepare(relative);
        File.WriteAllBytes(full, contents);
        return full;
    }

    private string Prepare(string relative)
    {
        string full = Child(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        return full;
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a process still holding a file must not fail the test.
        }
    }
}
