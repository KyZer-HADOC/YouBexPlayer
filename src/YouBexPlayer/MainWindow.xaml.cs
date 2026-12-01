using LibVLCSharp.Shared;
using Microsoft.Win32;
using NAudio.Wave;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace YouBexPlayer;

public partial class MainWindow : Window
{
    private const int AudioSampleRate = 48000;
    private const int AudioChannels = 2;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus",
        ".wma", ".aiff", ".aif", ".ape", ".mpc", ".alac", ".wv"
    };

    private readonly AudioSpectrumAnalyzer _spectrum = new();
    private readonly DispatcherTimer _uiTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };

    private LibVLC? _libVlc;
    private MediaPlayer? _mediaPlayer;
    private Media? _currentMedia;
    private BufferedWaveProvider? _audioBuffer;
    private WaveOutEvent? _audioOutput;
    private int _currentTrackIndex = -1;
    private bool _isSeeking;
    private bool _playerReady;
    private bool _shuffleEnabled;
    private bool _isMuted;
    private RepeatMode _repeatMode = RepeatMode.Off;
    private Equalizer? _equalizer;

    public ObservableCollection<TrackItem> Tracks { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;

        _uiTimer.Tick += UiTimer_Tick;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            InitializePlayer();
            _playerReady = true;
            StatusText.Text = "READY WHEN YOU ARE";
            _uiTimer.Start();
        }
        catch (Exception ex)
        {
            StatusText.Text = "PLAYER INITIALIZATION FAILED";
            MessageBox.Show(
                "YouBex Player could not start the VLC audio engine.\n\n" +
                ex.Message + "\n\nTry rebuilding the project and check the VLC runtime package.",
                "YouBex Player",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void InitializePlayer()
    {
        // The Windows LibVLC NuGet package supplies the native VLC 3.0.18 engine.
        Core.Initialize();
        _libVlc = new LibVLC("--quiet");
        _mediaPlayer = new MediaPlayer(_libVlc);

        _audioBuffer = new BufferedWaveProvider(new WaveFormat(AudioSampleRate, 16, AudioChannels))
        {
            BufferDuration = TimeSpan.FromSeconds(3),
            DiscardOnBufferOverflow = true,
            ReadFully = true
        };

        _audioOutput = new WaveOutEvent
        {
            DesiredLatency = 100
        };
        _audioOutput.Init(_audioBuffer);

        // libVLC sends decoded PCM to our callback. NAudio plays that PCM,
        // while the same samples feed the real-time FFT visualizer.
        _mediaPlayer.SetAudioFormat("S16N", AudioSampleRate, AudioChannels);
        _mediaPlayer.SetAudioCallbacks(
            AudioPlay,
            AudioPause,
            AudioResume,
            AudioFlush,
            AudioDrain);

        _mediaPlayer.Volume = (int)VolumeSlider.Value;
        _mediaPlayer.EndReached += (_, _) =>
        {
            // Never call libVLC again directly from its own native event thread.
            Dispatcher.BeginInvoke(new Action(PlayNext));
        };

        _audioOutput.Play();
    }

    private void AudioPlay(IntPtr data, IntPtr samples, uint count, long pts)
    {
        if (_audioBuffer is null || samples == IntPtr.Zero)
            return;

        try
        {
            // libVLC's count is the number of samples per channel.
            int byteCount = checked((int)count * AudioChannels * sizeof(short));
            if (byteCount <= 0)
                return;

            var pcm = new byte[byteCount];
            Marshal.Copy(samples, pcm, 0, byteCount);

            _audioBuffer.AddSamples(pcm, 0, byteCount);
            _spectrum.PushPcm(pcm, byteCount, AudioChannels);
        }
        catch
        {
            // Audio callbacks must not allow managed exceptions to cross into native VLC.
        }
    }

    private void AudioPause(IntPtr data, long pts)
    {
        try { _audioOutput?.Pause(); } catch { }
    }

    private void AudioResume(IntPtr data, long pts)
    {
        try { _audioOutput?.Play(); } catch { }
    }

    private void AudioFlush(IntPtr data, long pts)
    {
        try { _audioBuffer?.ClearBuffer(); } catch { }
        _spectrum.Reset();
    }

    private void AudioDrain(IntPtr data)
    {
        // NAudio drains its buffered PCM samples naturally.
    }

    private void OpenFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add songs to YouBex Player",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "Music files|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.ogg;*.opus;*.wma;*.aiff;*.aif;*.ape;*.mpc;*.alac;*.wv|All files|*.*"
        };

        if (dialog.ShowDialog(this) == true)
            AddTracks(dialog.FileNames);
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddTracks(files);
        }
    }

    private void AddTracks(IEnumerable<string> paths)
    {
        int added = 0;

        foreach (string path in paths)
        {
            if (!File.Exists(path) ||
                !SupportedExtensions.Contains(Path.GetExtension(path)) ||
                Tracks.Any(track => string.Equals(track.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string title = Path.GetFileNameWithoutExtension(path);
            string detail = Path.GetDirectoryName(path) is string folder
                ? new DirectoryInfo(folder).Name
                : "Local music";

            Tracks.Add(new TrackItem
            {
                Path = path,
                Title = title,
                Detail = string.IsNullOrWhiteSpace(detail) ? "Local music" : detail
            });

            added++;
        }

        QueueCountText.Text = $"{Tracks.Count} TRACKS";

        if (added > 0 && _currentTrackIndex < 0 && _playerReady)
            PlayTrack(0);
        else if (added == 0 && paths.Any())
            StatusText.Text = "NO NEW SUPPORTED SONGS";
    }

    private void TrackList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TrackList.SelectedItem is TrackItem track)
        {
            int index = Tracks.IndexOf(track);
            if (index >= 0)
                PlayTrack(index);
        }
    }

    private void PlayTrack(int index)
    {
        if (!_playerReady || _mediaPlayer is null || _libVlc is null)
            return;

        if (index < 0 || index >= Tracks.Count)
            return;

        try
        {
            _mediaPlayer.Stop();
            _audioBuffer?.ClearBuffer();
            _spectrum.Reset();

            _currentMedia?.Dispose();
            _currentMedia = new Media(
                _libVlc,
                Tracks[index].Path,
                FromType.FromPath,
                ":no-video");

            if (!_mediaPlayer.Play(_currentMedia))
                throw new InvalidOperationException("VLC could not start this audio file.");

            // Ensure the output device is running when switching from a paused song.
            _audioOutput?.Play();

            _currentTrackIndex = index;
            TrackList.SelectedIndex = index;
            TrackList.ScrollIntoView(Tracks[index]);

            CurrentTitleText.Text = Tracks[index].Title;
            CurrentDetailText.Text = Tracks[index].Detail;
            MiniTitleText.Text = Tracks[index].Title;
            StatusText.Text = "PLAYING FROM YOUR LIBRARY";
            PlayPauseButton.Content = "Ⅱ";
        }
        catch (Exception ex)
        {
            StatusText.Text = "COULD NOT PLAY THIS SONG";
            MessageBox.Show(
                $"Unable to play this song.\n\n{ex.Message}",
                "YouBex Player",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (!_playerReady || _mediaPlayer is null)
            return;

        if (_currentTrackIndex < 0)
        {
            if (Tracks.Count > 0)
                PlayTrack(0);
            else
                OpenFiles_Click(sender, e);

            return;
        }

        if (_mediaPlayer.IsPlaying)
        {
            _mediaPlayer.Pause();
            StatusText.Text = "PAUSED";
            PlayPauseButton.Content = "▶";
        }
        else
        {
            _mediaPlayer.Play();
            StatusText.Text = "PLAYING FROM YOUR LIBRARY";
            PlayPauseButton.Content = "Ⅱ";
        }
    }

    private void Previous_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTrackIndex < 0 || Tracks.Count == 0)
            return;

        if (_mediaPlayer is not null && _mediaPlayer.Time > 4000)
        {
            _mediaPlayer.Time = 0;
            return;
        }

        int previous = PlaylistManager.GetPreviousIndex(_currentTrackIndex, Tracks.Count, _repeatMode);
        if (previous >= 0)
            PlayTrack(previous);
    }

    private void Next_Click(object sender, RoutedEventArgs e) => PlayNext();

    private void PlayNext()
    {
        if (Tracks.Count == 0)
            return;

        int next = PlaylistManager.GetNextIndex(
            _currentTrackIndex, Tracks.Count, _shuffleEnabled, _repeatMode);

        if (next >= 0)
        {
            PlayTrack(next);
            return;
        }

        _mediaPlayer?.Stop();
        PlayPauseButton.Content = "▶";
        StatusText.Text = "PLAYLIST FINISHED";
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_mediaPlayer is null)
            return;

        bool playing = _mediaPlayer.IsPlaying;
        Visualizer.UpdateSpectrum(_spectrum.GetLevels(), playing);

        long length = Math.Max(0, _mediaPlayer.Length);
        long position = Math.Max(0, _mediaPlayer.Time);

        if (!_isSeeking)
        {
            SeekSlider.Maximum = Math.Max(1, length);
            SeekSlider.Value = Math.Min(position, (long)SeekSlider.Maximum);
        }

        ElapsedText.Text = FormatTime(_isSeeking ? (long)SeekSlider.Value : position);
        DurationText.Text = FormatTime(length);

        if (_currentTrackIndex >= 0)
        {
            StatusText.Text = playing
                ? "PLAYING FROM YOUR LIBRARY"
                : "PAUSED";
            PlayPauseButton.Content = playing ? "Ⅱ" : "▶";
        }
    }

    private void SeekSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isSeeking = true;
    }

    private void SeekSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_mediaPlayer is not null && _mediaPlayer.Length > 0)
            _mediaPlayer.Time = (long)SeekSlider.Value;

        _isSeeking = false;
    }

    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSeeking)
            ElapsedText.Text = FormatTime((long)e.NewValue);
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int volume = (int)e.NewValue;
        VolumeValueText.Text = $"{volume}%";

        if (_mediaPlayer is not null)
            _mediaPlayer.Volume = volume;
    }

    private void OpenPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open a YouBex playlist",
            Filter = "M3U playlists|*.m3u;*.m3u8",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            IReadOnlyList<TrackItem> loaded = PlaylistManager.LoadM3u(dialog.FileName);
            _mediaPlayer?.Stop();
            _currentMedia?.Dispose();
            _currentMedia = null;
            _audioBuffer?.ClearBuffer();
            Tracks.Clear();

            foreach (TrackItem track in loaded)
                Tracks.Add(track);

            _currentTrackIndex = -1;
            QueueCountText.Text = $"{Tracks.Count} TRACKS";

            if (Tracks.Count > 0)
                PlayTrack(0);
            else
                StatusText.Text = "PLAYLIST CONTAINS NO AVAILABLE SONGS";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open the playlist.\\n\\n{ex.Message}",
                "YouBex Player", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SavePlaylist_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save your YouBex playlist",
            Filter = "M3U playlist|*.m3u",
            DefaultExt = ".m3u",
            AddExtension = true,
            FileName = "My Playlist.m3u"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            PlaylistManager.SaveM3u(dialog.FileName, Tracks);
            StatusText.Text = "PLAYLIST SAVED";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save the playlist.\\n\\n{ex.Message}",
                "YouBex Player", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ClearQueue_Click(object sender, RoutedEventArgs e)
    {
        _mediaPlayer?.Stop();
        _currentMedia?.Dispose();
        _currentMedia = null;
        _audioBuffer?.ClearBuffer();
        _spectrum.Reset();
        Tracks.Clear();
        _currentTrackIndex = -1;
        QueueCountText.Text = "0 TRACKS";
        CurrentTitleText.Text = "Choose a song to begin";
        CurrentDetailText.Text = "Your music, moving in circles";
        MiniTitleText.Text = "Nothing playing";
        PlayPauseButton.Content = "▶";
        StatusText.Text = "QUEUE CLEARED";
        Visualizer.UpdateSpectrum(new float[72], false);
    }

    private void AudioSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_mediaPlayer is null)
        {
            StatusText.Text = "AUDIO ENGINE IS NOT READY";
            return;
        }

        var settings = new AudioSettingsWindow(
            _mediaPlayer,
            _equalizer,
            equalizer =>
            {
                _equalizer = equalizer;
                _mediaPlayer.SetEqualizer(equalizer);
            },
            SetOutputDevice)
        {
            Owner = this
        };

        settings.ShowDialog();
    }

    private void SetOutputDevice(int deviceNumber)
    {
        if (_audioBuffer is null)
            return;

        try { _audioOutput?.Stop(); } catch { }
        _audioOutput?.Dispose();

        _audioOutput = new WaveOutEvent
        {
            DeviceNumber = deviceNumber,
            DesiredLatency = 100
        };
        _audioOutput.Init(_audioBuffer);
        _audioOutput.Play();
    }

    private void Shuffle_Click(object sender, RoutedEventArgs e)
    {
        _shuffleEnabled = !_shuffleEnabled;
        ShuffleButton.Foreground = _shuffleEnabled
            ? new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(239, 108, 255))
            : new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(217, 205, 231));
        ShuffleButton.ToolTip = _shuffleEnabled ? "Shuffle is on (Ctrl+H)" : "Shuffle (Ctrl+H)";
    }

    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        _repeatMode = _repeatMode switch
        {
            RepeatMode.Off => RepeatMode.Playlist,
            RepeatMode.Playlist => RepeatMode.Track,
            _ => RepeatMode.Off
        };

        RepeatModeButton.Content = _repeatMode switch
        {
            RepeatMode.Playlist => "↻¹",
            RepeatMode.Track => "↻²",
            _ => "↻"
        };
        RepeatModeButton.ToolTip = $"Repeat: {_repeatMode} (Ctrl+R)";
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        _isMuted = !_isMuted;
        if (_mediaPlayer is not null)
            _mediaPlayer.Mute = _isMuted;

        MuteButton.Content = _isMuted ? "◖̸" : "◖";
        MuteButton.ToolTip = _isMuted ? "Unmute (M)" : "Mute (M)";
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool control = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

        if (e.Key == Key.Space && !control)
            PlayPause_Click(this, new RoutedEventArgs());
        else if (e.Key == Key.M && !control)
            Mute_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.O)
            OpenFiles_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.E)
            AudioSettings_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.H)
            Shuffle_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.R)
            Repeat_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.Left)
            Previous_Click(this, new RoutedEventArgs());
        else if (control && e.Key == Key.Right)
            Next_Click(this, new RoutedEventArgs());
        else if (!control && e.Key == Key.Left)
            SeekBy(-5000);
        else if (!control && e.Key == Key.Right)
            SeekBy(5000);
        else if (!control && e.Key == Key.Up && _mediaPlayer is not null)
            VolumeSlider.Value = Math.Min(100, VolumeSlider.Value + 5);
        else if (!control && e.Key == Key.Down && _mediaPlayer is not null)
            VolumeSlider.Value = Math.Max(0, VolumeSlider.Value - 5);
        else
            return;

        e.Handled = true;
    }

    private void SeekBy(long milliseconds)
    {
        if (_mediaPlayer is null || _mediaPlayer.Length <= 0)
            return;

        _mediaPlayer.Time = Math.Clamp(_mediaPlayer.Time + milliseconds, 0, _mediaPlayer.Length);
    }

    private static string FormatTime(long milliseconds)
    {
        if (milliseconds <= 0)
            return "00:00";

        TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);
        return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
    }

    private void WindowTitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object? sender, EventArgs e)
    {
        _uiTimer.Stop();

        try { _mediaPlayer?.Stop(); } catch { }
        try { _audioOutput?.Stop(); } catch { }

        _mediaPlayer?.Dispose();
        _currentMedia?.Dispose();
        _libVlc?.Dispose();
        _audioOutput?.Dispose();
    }
}
