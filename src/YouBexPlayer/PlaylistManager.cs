using System.IO;

namespace YouBexPlayer;

public enum RepeatMode
{
    Off,
    Playlist,
    Track
}

/// <summary>
/// Music-only playlist helpers shared by the player UI and automated tests.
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
        return !string.IsNullOrWhiteSpace(path) &&
               AudioExtensions.Contains(Path.GetExtension(path));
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
        string baseDirectory = Path.GetDirectoryName(fullPlaylistPath)
            ?? Directory.GetCurrentDirectory();

        var result = new List<TrackItem>();
        string? pendingTitle = null;

        foreach (string rawLine in File.ReadLines(fullPlaylistPath))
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

            if (line.StartsWith('#'))
                continue;

            string resolvedPath = Path.IsPathRooted(line)
                ? Path.GetFullPath(line)
                : Path.GetFullPath(Path.Combine(baseDirectory, line));

            if (!File.Exists(resolvedPath) || !IsSupportedAudioFile(resolvedPath))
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

    public static void SaveM3u(string playlistPath, IEnumerable<TrackItem> tracks)
    {
        string fullPlaylistPath = Path.GetFullPath(playlistPath);
        string directory = Path.GetDirectoryName(fullPlaylistPath)
            ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(directory);

        var lines = new List<string> { "#EXTM3U" };

        foreach (TrackItem track in tracks)
        {
            if (!IsSupportedAudioFile(track.Path))
                continue;

            lines.Add($"#EXTINF:-1,{track.Title}");
            string fullTrackPath = Path.GetFullPath(track.Path);
            string relativePath = Path.GetRelativePath(directory, fullTrackPath);
            lines.Add(relativePath);
        }

        File.WriteAllLines(fullPlaylistPath, lines, new System.Text.UTF8Encoding(false));
    }
}
