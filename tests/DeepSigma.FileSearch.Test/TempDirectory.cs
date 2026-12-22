using System.Text;

namespace DeepSigma.FileSearch.Test;

/// <summary>
/// A temporary directory that is deleted when disposed.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("ds-filesearch-").FullName;

    public string Write(string relative, string contents, Encoding? encoding = null)
    {
        string full = Prepare(relative);
        File.WriteAllText(full, contents, encoding ?? new UTF8Encoding(false));
        return full;
    }

    public string WriteBytes(string relative, byte[] contents)
    {
        string full = Prepare(relative);
        File.WriteAllBytes(full, contents);
        return full;
    }

    private string Prepare(string relative)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
