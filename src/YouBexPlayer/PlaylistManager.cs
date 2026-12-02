using System.IO;
using System.Text;

namespace YouBexPlayer;

public enum RepeatMode
{
    Off,
    Playlist,
    Track
}

/// <summary>
/// Music-only playlist helpers shared by the player UI and automated tests.
/// Supports standard M3U/M3U8 files, relative paths and local file URIs.
/// </summary>
public static class PlaylistManager
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus",
        ".wma", ".aiff", ".aif", ".ape", ".mpc", ".alac", ".wv"
    };

    public static bool IsSupportedAudioFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        // A few playlist tools write local files as file:///C:/... URIs.
        if (Uri.TryCreate(path, UriKind.Absolute, out Uri? uri) && uri.IsFile)
            path = uri.LocalPath;

        return AudioExtensions.Contains(Path.GetExtension(path));
    }

    public static int GetNextIndex(
        int currentIndex,
        int count,
        bool shuffle,
        RepeatMode repeatMode,
        Random? random = null)
    {
        if (count <= 0)
            return -1;

        if (repeatMode == RepeatMode.Track && currentIndex >= 0 && currentIndex < count)
            return currentIndex;

        if (currentIndex < 0 || currentIndex >= count)
        {
            if (shuffle && count > 1)
                return (random ?? Random.Shared).Next(count);

            return 0;
        }

        if (shuffle && count > 1)
        {
            random ??= Random.Shared;
            int next = random.Next(count - 1);
            if (next >= currentIndex)
                next++;
            return next;
        }

        int candidate = currentIndex + 1;
        if (candidate < count)
            return candidate;

        return repeatMode == RepeatMode.Playlist ? 0 : -1;
    }

    public static int GetPreviousIndex(int currentIndex, int count, RepeatMode repeatMode)
    {
        if (count <= 0)
            return -1;

        if (currentIndex <= 0)
            return repeatMode == RepeatMode.Playlist ? count - 1 : 0;

        return Math.Min(currentIndex - 1, count - 1);
    }

    public static IReadOnlyList<TrackItem> LoadM3u(string playlistPath)
    {
        string fullPlaylistPath = Path.GetFullPath(playlistPath);
        if (!File.Exists(fullPlaylistPath))
            throw new FileNotFoundException("The playlist file was not found.", fullPlaylistPath);

        string baseDirectory = Path.GetDirectoryName(fullPlaylistPath)
            ?? Directory.GetCurrentDirectory();

        string playlistText = ReadPlaylistText(fullPlaylistPath);
        var result = new List<TrackItem>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? pendingTitle = null;

        using var reader = new StringReader(playlistText);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            string line = rawLine.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = line.IndexOf(',');
                pendingTitle = comma >= 0 && comma < line.Length - 1
                    ? line[(comma + 1)..].Trim()
                    : null;
                continue;
            }

            // Ignore M3U headers, VLC options and other metadata.
            if (line.StartsWith('#'))
                continue;

            if (!TryResolveLocalAudioPath(line, baseDirectory, out string resolvedPath))
            {
                pendingTitle = null;
                continue;
            }

            if (!seenPaths.Add(resolvedPath))
            {
                pendingTitle = null;
                continue;
            }

            string title = string.IsNullOrWhiteSpace(pendingTitle)
                ? Path.GetFileNameWithoutExtension(resolvedPath)
                : pendingTitle;

            string detail = Path.GetDirectoryName(resolvedPath) is string folder
                ? new DirectoryInfo(folder).Name
                : "Local music";

            result.Add(new TrackItem
            {
                Path = resolvedPath,
                Title = title,
                Detail = string.IsNullOrWhiteSpace(detail) ? "Local music" : detail
            });

            pendingTitle = null;
        }

        return result;
    }

    private static string ReadPlaylistText(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);

        // Let StreamReader recognise UTF-8, UTF-16 and UTF-32 BOMs. For older
        // no-BOM M3U files, try strict UTF-8 and fall back to Latin-1 so an
        // ANSI-encoded Windows filename does not become a replacement char.
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
            detectEncodingFromByteOrderMarks: true);

        try
        {
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static bool TryResolveLocalAudioPath(
        string entry,
        string baseDirectory,
        out string resolvedPath)
    {
        resolvedPath = string.Empty;
        string value = entry.Trim();

        // Some playlist exporters wrap paths in quotes.
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') ||
             (value[0] == '\'' && value[^1] == '\'')))
        {
            value = value[1..^1].Trim();
        }

        if (value.Length == 0)
            return false;

        try
        {
            if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? fileUri) || !fileUri.IsFile)
                    return false;

                resolvedPath = Path.GetFullPath(fileUri.LocalPath);
            }
            else
            {
                // M3U exporters commonly URL-escape spaces and non-ASCII
                // characters even when the entry is a local relative path.
                value = Uri.UnescapeDataString(value);

                // Check rooted paths before Uri parsing: "C:\..." can look
                // like a URI with a one-letter scheme on Windows.
                resolvedPath = Path.IsPathRooted(value)
                    ? Path.GetFullPath(value)
                    : Path.GetFullPath(Path.Combine(baseDirectory, value));
            }

            return File.Exists(resolvedPath) && IsSupportedAudioFile(resolvedPath);
        }
        catch (Exception ex) when (
            ex is ArgumentException ||
            ex is NotSupportedException ||
            ex is PathTooLongException ||
            ex is UriFormatException ||
            ex is IOException)
        {
            resolvedPath = string.Empty;
            return false;
        }
    }

    public static void SaveM3u(string playlistPath, IEnumerable<TrackItem> tracks)
    {
        string fullPlaylistPath = Path.GetFullPath(playlistPath);
        string directory = Path.GetDirectoryName(fullPlaylistPath)
            ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(directory);

        var lines = new List<string> { "#EXTM3U" };

        foreach (TrackItem track in tracks)
        {
            if (!IsSupportedAudioFile(track.Path) || !File.Exists(track.Path))
                continue;

            lines.Add($"#EXTINF:-1,{track.Title}");
            string fullTrackPath = Path.GetFullPath(track.Path);
            string relativePath = Path.GetRelativePath(directory, fullTrackPath);
            lines.Add(relativePath);
        }

        File.WriteAllLines(fullPlaylistPath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
