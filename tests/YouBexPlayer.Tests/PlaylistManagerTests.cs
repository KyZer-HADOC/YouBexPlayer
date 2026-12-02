using Xunit;
using YouBexPlayer;
using System.Text;

namespace YouBexPlayer.Tests;

public sealed class PlaylistManagerTests
{
    [Theory]
    [InlineData("song.mp3", true)]
    [InlineData("album.FLAC", true)]
    [InlineData("track.opus", true)]
    [InlineData("clip.mp4", false)]
    [InlineData("movie.mkv", false)]
    [InlineData("", false)]
    public void AudioFilter_OnlyAcceptsSupportedAudioFiles(string path, bool expected)
    {
        Assert.Equal(expected, PlaylistManager.IsSupportedAudioFile(path));
    }

    [Fact]
    public void NextIndex_StopsAtEndWhenRepeatIsOff()
    {
        Assert.Equal(-1, PlaylistManager.GetNextIndex(2, 3, false, RepeatMode.Off));
    }

    [Fact]
    public void NextIndex_WrapsAtEndWhenPlaylistRepeatIsEnabled()
    {
        Assert.Equal(0, PlaylistManager.GetNextIndex(2, 3, false, RepeatMode.Playlist));
    }

    [Fact]
    public void NextIndex_RepeatsCurrentTrackInTrackMode()
    {
        Assert.Equal(1, PlaylistManager.GetNextIndex(1, 3, false, RepeatMode.Track));
    }

    [Fact]
    public void NextIndex_ShuffleNeverReturnsCurrentTrackWhenThereAreAlternatives()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            int next = PlaylistManager.GetNextIndex(1, 4, true, RepeatMode.Off, new Random(seed));
            Assert.InRange(next, 0, 3);
            Assert.NotEqual(1, next);
        }
    }

    [Fact]
    public void NextIndex_ReturnsNoTrackForAnEmptyQueue()
    {
        Assert.Equal(-1, PlaylistManager.GetNextIndex(-1, 0, true, RepeatMode.Playlist));
    }

    [Fact]
    public void M3u_RoundTripsRelativeAudioPathsAndTrackNames()
    {
        string root = CreateTempRoot();
        string music = Path.Combine(root, "Music");
        string playlists = Path.Combine(root, "Playlists");
        Directory.CreateDirectory(music);
        Directory.CreateDirectory(playlists);

        try
        {
            string songPath = Path.Combine(music, "song one.mp3");
            File.WriteAllBytes(songPath, [1, 2, 3]);

            var tracks = new[]
            {
                new TrackItem { Path = songPath, Title = "Song One", Detail = "Music" }
            };

            string playlistPath = Path.Combine(playlists, "favourites.m3u");
            PlaylistManager.SaveM3u(playlistPath, tracks);

            IReadOnlyList<TrackItem> loaded = PlaylistManager.LoadM3u(playlistPath);

            TrackItem item = Assert.Single(loaded);
            Assert.Equal(songPath, item.Path);
            Assert.Equal("Song One", item.Title);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void M3u8_LoadsUtf8Bom_FileUris_QuotedPaths_AndVlcMetadata()
    {
        string root = CreateTempRoot();
        Directory.CreateDirectory(root);

        try
        {
            string songPath = Path.Combine(root, "song with spaces.mp3");
            File.WriteAllBytes(songPath, [1, 2, 3]);
            string uri = new Uri(songPath).AbsoluteUri;

            string playlistPath = Path.Combine(root, "utf8-list.m3u8");
            string contents = "#EXTM3U\r\n#EXTVLCOPT:start-time=0\r\n#EXTINF:123,My Song\r\n" +
                              uri + "\r\n#EXTINF:-1,Quoted Song\r\n" +
                              "\"song%20with%20spaces.mp3\"\r\n";
            File.WriteAllText(playlistPath, contents, new UTF8Encoding(true));

            IReadOnlyList<TrackItem> loaded = PlaylistManager.LoadM3u(playlistPath);

            Assert.Equal(1, loaded.Count); // duplicate paths are intentionally ignored
            Assert.Equal(songPath, loaded[0].Path);
            Assert.Equal("My Song", loaded[0].Title);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void M3u_ResolvesRelativeSubfolderPathsAndSkipsMissingOrUnsupportedEntries()
    {
        string root = CreateTempRoot();
        string playlistFolder = Path.Combine(root, "lists");
        string musicFolder = Path.Combine(root, "audio");
        Directory.CreateDirectory(playlistFolder);
        Directory.CreateDirectory(musicFolder);

        try
        {
            string songPath = Path.Combine(musicFolder, "track.flac");
            File.WriteAllBytes(songPath, [1, 2, 3]);
            string playlistPath = Path.Combine(playlistFolder, "list.m3u");

            File.WriteAllText(playlistPath,
                "#EXTM3U\n#EXTINF:-1,Track\n../audio/track.flac\nmissing.mp3\nclip.mp4\n",
                new UTF8Encoding(false));

            IReadOnlyList<TrackItem> loaded = PlaylistManager.LoadM3u(playlistPath);

            TrackItem item = Assert.Single(loaded);
            Assert.Equal(songPath, item.Path);
            Assert.Equal("Track", item.Title);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void M3u_SkipsMissingAndNonAudioFiles()
    {
        string root = CreateTempRoot();
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, "test.m3u"),
                "#EXTM3U\n#EXTINF:-1,Missing\nmissing.mp3\nclip.mp4\n");

            Assert.Empty(PlaylistManager.LoadM3u(Path.Combine(root, "test.m3u")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void NextIndex_ShuffleWithoutCurrentTrackCanChooseFirstTrack()
    {
        int next = PlaylistManager.GetNextIndex(-1, 3, true, RepeatMode.Off, new Random(1));
        Assert.InRange(next, 0, 2);
    }

    [Fact]
    public void PreviousIndex_StopsAtStartWhenRepeatIsOff()
    {
        Assert.Equal(0, PlaylistManager.GetPreviousIndex(0, 3, RepeatMode.Off));
    }

    [Fact]
    public void PreviousIndex_WrapsToLastWhenPlaylistRepeatIsEnabled()
    {
        Assert.Equal(2, PlaylistManager.GetPreviousIndex(0, 3, RepeatMode.Playlist));
    }

    private static string CreateTempRoot()
    {
        string path = Path.Combine(Path.GetTempPath(), "YouBexPlaylistTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
