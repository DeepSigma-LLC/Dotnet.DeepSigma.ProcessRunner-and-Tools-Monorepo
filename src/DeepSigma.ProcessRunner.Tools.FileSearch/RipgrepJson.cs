using System.Text;
using System.Text.Json;

namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// Parses the JSON lines 'rg --json' writes. Only "match" lines carry results; "begin", "end",
/// "context" and "summary" lines are ignored.
/// </summary>
internal static class RipgrepJson
{
    /// <summary>
    /// Parses one output line. Returns false for lines that are not matches.
    /// </summary>
    /// <exception cref="JsonException">The line is not valid JSON.</exception>
    public static bool TryParseMatch(string line, out SearchMatch match)
    {
        match = null!;
        if (string.IsNullOrWhiteSpace(line))
            return false;

        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var type) || type.GetString() != "match")
            return false;

        var data = root.GetProperty("data");
        string path = Encoding.UTF8.GetString(ReadData(data.GetProperty("path")));
        byte[] lineBytes = ReadData(data.GetProperty("lines"));
        int lineNumber = data.TryGetProperty("line_number", out var number) && number.ValueKind == JsonValueKind.Number
            ? number.GetInt32()
            : 0;

        // Offsets are UTF-8 byte offsets into the line; convert them to character indices.
        string lineText = Encoding.UTF8.GetString(lineBytes).TrimEnd('\n', '\r');
        List<Submatch> submatches = [];
        foreach (var submatch in data.GetProperty("submatches").EnumerateArray())
        {
            int startByte = Math.Clamp(submatch.GetProperty("start").GetInt32(), 0, lineBytes.Length);
            int endByte = Math.Clamp(submatch.GetProperty("end").GetInt32(), startByte, lineBytes.Length);
            int start = Math.Min(Encoding.UTF8.GetCharCount(lineBytes, 0, startByte), lineText.Length);
            int end = Math.Min(Encoding.UTF8.GetCharCount(lineBytes, 0, endByte), lineText.Length);
            string text = Encoding.UTF8.GetString(ReadData(submatch.GetProperty("match")));
            submatches.Add(new Submatch(text, start, end));
        }

        match = new SearchMatch(path, lineNumber, lineText, submatches);
        return true;
    }

    // ripgrep writes {"text": "..."} for valid UTF-8, and {"bytes": "<base64>"} otherwise.
    private static byte[] ReadData(JsonElement element) =>
        element.TryGetProperty("text", out var text)
            ? Encoding.UTF8.GetBytes(text.GetString() ?? string.Empty)
            : Convert.FromBase64String(element.GetProperty("bytes").GetString() ?? string.Empty);
}
