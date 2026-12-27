using LibVLCSharp.Shared;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace YouBexPlayer;

public partial class MainWindow : Window
{
    private const string PromoCode = "YouBex-9845";
    private const int PromoGemAmount = 300;
    private const string GemsShopUrl = "https://kyzerhadoc.netlify.app/shop.html";

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus",
        ".wma", ".aiff", ".aif", ".ape", ".mpc", ".alac", ".wv"
    };

    private readonly AudioSpectrumAnalyzer _spectrum = new();
    private int _visualizerPcmLogged;
    private readonly DispatcherTimer _uiTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };

    private LibVLC? _libVlc;
    private MediaPlayer? _mediaPlayer;
    private Media? _currentMedia;
    private MediaPlayer? _visualizerPlayer;
    private Media? _visualizerMedia;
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
            App.WriteLog("MAIN WINDOW LOADED. Initializing bundled VLC audio engine.");
            InitializePlayer();
            Visualizer.Attach(
                _spectrum,
                () => _mediaPlayer?.Time ?? 0L,
                () => _mediaPlayer?.IsPlaying == true,
                () => _mediaPlayer?.Rate ?? 1f);
            _playerReady = true;
            StatusText.Text = "READY WHEN YOU ARE";
            _uiTimer.Start();
            App.WriteLog("MAIN WINDOW READY.");
        }
        catch (Exception ex)
        {
            App.WriteLog("PLAYER INITIALIZATION FAILED", ex);
            StatusText.Text = "PLAYER INITIALIZATION FAILED";
            MessageBox.Show(
                "YouBex Player opened, but its audio engine could not initialize.\n\n" +
                ex.Message + "\n\nDiagnostic log:\n" + App.LogFilePath,
                "YouBex Player",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void InitializePlayer()
    {
        string vlcDirectory = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
        string pluginDirectory = Path.Combine(vlcDirectory, "plugins");
        string libvlcPath = Path.Combine(vlcDirectory, "libvlc.dll");
        string libvlccorePath = Path.Combine(vlcDirectory, "libvlccore.dll");
        string audioOutputDirectory = Path.Combine(pluginDirectory, "audio_output");

        if (!File.Exists(libvlcPath))
            throw new FileNotFoundException("The bundled VLC library is missing.", libvlcPath);
        if (!File.Exists(libvlccorePath))
            throw new FileNotFoundException("The bundled VLC core library is missing.", libvlccorePath);
        if (!Directory.Exists(pluginDirectory))
            throw new DirectoryNotFoundException("The bundled VLC plugins folder is missing: " + pluginDirectory);
        if (!Directory.Exists(audioOutputDirectory) ||
            !Directory.EnumerateFiles(audioOutputDirectory, "*_plugin.dll").Any())
        {
            throw new FileNotFoundException(
                "The full VLC audio-output plugins are missing. The full VLC runtime must be installed.",
                audioOutputDirectory);
        }

        Core.Initialize(vlcDirectory);
        App.WriteLog("VLC CORE INITIALIZED: " + vlcDirectory);

        // VLC owns decoding, audio output and visualization. Do not set
        // libvlc_audio_set_callbacks: that disables VLC's native audio output.
        var vlcOptions = new List<string>
        {
            $"--plugin-path={pluginDirectory}",
            "--quiet",
            "--no-video-title-show"
        };

        // CI can exercise the complete VLC decode + visualization pipeline
        // without depending on a physical sound card. Normal installs leave
        // this unset and VLC automatically selects the Windows audio output.
        if (string.Equals(
            Environment.GetEnvironmentVariable("YOUBEX_VLC_TEST_AOUT"),
            "dummy",
            StringComparison.OrdinalIgnoreCase))
        {
            vlcOptions.Add("--aout=dummy");
        }

        _libVlc = new LibVLC(vlcOptions.ToArray());

        _mediaPlayer = new MediaPlayer(_libVlc)
        {
            Volume = (int)VolumeSlider.Value
        };
        _mediaPlayer.EndReached += (_, _) =>
            Dispatcher.BeginInvoke(new Action(PlayNext));
        _mediaPlayer.Playing += (_, _) =>
        {
            App.WriteLog("VLC NATIVE AUDIO PLAYBACK STARTED.");

            // VLC may not have an audio output yet when the MediaPlayer is
            // first constructed. Re-apply the selected volume after playback
            // has actually opened its native audio output.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_mediaPlayer is null)
                    return;

                int selectedVolume = Math.Clamp((int)Math.Round(VolumeSlider.Value), 0, 200);
                _mediaPlayer.Volume = selectedVolume;
                App.WriteLog($"VLC MASTER VOLUME APPLIED AFTER START: {selectedVolume}%");
            }));
        };
        _mediaPlayer.EncounteredError += (_, _) =>
            App.WriteLog("VLC REPORTED A MEDIA PLAYBACK ERROR.");

        // Decoder-only VLC player: its callbacks feed the ring visualizer;
        // only the primary player above is allowed to output system audio.
        _visualizerPlayer = new MediaPlayer(_libVlc);
        _visualizerPlayer.SetAudioFormat("S16N", 48000, 2);
        _visualizerPlayer.SetAudioCallbacks(
            AudioPlay,
            AudioPause,
            AudioResume,
            AudioFlush,
            AudioDrain);
        _visualizerPlayer.EncounteredError += (_, _) =>
            App.WriteLog("VLC VISUALIZER DECODER REPORTED A MEDIA ERROR.");

        App.WriteLog("VLC NATIVE AUDIO OUTPUT ENABLED.");
        App.WriteLog("VLC CALLBACK-ONLY CIRCULAR VISUALIZER DECODER READY.");
        App.WriteLog("LIBVLC MEDIA PLAYER CREATED. Primary player owns system audio output.");
    }

    private void AudioPlay(IntPtr data, IntPtr samples, uint count, long pts)
    {
        if (samples == IntPtr.Zero || count == 0)
            return;

        try
        {
            int byteCount = checked((int)count * 2 * sizeof(short));
            var pcm = new byte[byteCount];
            Marshal.Copy(samples, pcm, 0, byteCount);
            _spectrum.PushPcm(pcm, byteCount, 2);

            if (Interlocked.Exchange(ref _visualizerPcmLogged, 1) == 0)
                App.WriteLog("VLC VISUALIZER PCM CALLBACK ACTIVE.");
        }
        catch (Exception ex)
        {
            App.WriteLog("VLC VISUALIZER PCM CALLBACK FAILED.", ex);
        }
    }

    private void AudioPause(IntPtr data, long pts) { }

    private void AudioResume(IntPtr data, long pts) { }

    private void AudioFlush(IntPtr data, long pts)
    {
        _spectrum.Flush();
    }

    private void AudioDrain(IntPtr data) { }

    public void OpenFilesFromShell(IEnumerable<string> filePaths)
    {
        string[] files = filePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToArray();

        if (files.Length == 0)
            return;

        // Wait until Window_Loaded has initialized the player before adding
        // a file passed by the Windows Explorer context menu.
        Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => AddTracks(files)));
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

    private void TrackList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left ||
            e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        // Resolve the row under the pointer instead of relying on
        // SelectionChanged, which also fires for programmatic selection.
        if (ItemsControl.ContainerFromElement(TrackList, source) is not ListBoxItem row ||
            row.DataContext is not TrackItem track)
        {
            return;
        }

        int index = Tracks.IndexOf(track);
        if (index < 0)
            return;

        TrackList.SelectedItem = track;

        // A double-click should not restart the same song on the second
        // mouse-up. Clicking the active row while paused resumes it instead.
        if (index == _currentTrackIndex)
        {
            if (_mediaPlayer?.IsPlaying != true)
            {
                _mediaPlayer?.Play();
                _visualizerPlayer?.Play();
                PlayPauseButton.Content = "Ⅱ";
                StatusText.Text = "PLAYING FROM YOUR LIBRARY";
            }

            e.Handled = true;
            return;
        }

        PlayTrack(index);
        e.Handled = true;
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
            _visualizerPlayer?.Stop();
            _currentMedia?.Dispose();
            _visualizerMedia?.Dispose();
            _currentMedia = null;
            _visualizerMedia = null;
            _spectrum.Reset();

            // The main player uses VLC's native Windows audio output only.
            _currentMedia = new Media(
                _libVlc,
                Tracks[index].Path,
                FromType.FromPath,
                ":no-video");

            // A second silent VLC decoder feeds PCM data to the circular UI.
            try
            {
                _visualizerMedia = new Media(
                    _libVlc,
                    Tracks[index].Path,
                    FromType.FromPath,
                    ":no-video");

                if (_visualizerPlayer is null || !_visualizerPlayer.Play(_visualizerMedia))
                    App.WriteLog("VLC CIRCULAR VISUALIZER DECODER DID NOT START.");
            }
            catch (Exception visualizerException)
            {
                App.WriteLog("VLC CIRCULAR VISUALIZER DECODER FAILED TO START.", visualizerException);
            }

            if (!_mediaPlayer.Play(_currentMedia))
            {
                _visualizerPlayer?.Stop();
                throw new InvalidOperationException("VLC could not start this audio file.");
            }

            _currentTrackIndex = index;
            TrackList.SelectedIndex = index;
            TrackList.ScrollIntoView(Tracks[index]);
            CurrentTitleText.Text = Tracks[index].Title;
            CurrentDetailText.Text = Tracks[index].Detail;
            MiniTitleText.Text = Tracks[index].Title;
            StatusText.Text = "PLAYING FROM YOUR LIBRARY";
            PlayPauseButton.Content = "Ⅱ";
            App.WriteLog("PLAY REQUESTED: " + Tracks[index].Path);
        }
        catch (Exception ex)
        {
            StatusText.Text = "COULD NOT PLAY THIS SONG";
            App.WriteLog("VLC COULD NOT PLAY: " + Tracks[index].Path, ex);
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
            _visualizerPlayer?.Pause();
            StatusText.Text = "PAUSED";
            PlayPauseButton.Content = "▶";
        }
        else
        {
            _mediaPlayer.Play();
            _visualizerPlayer?.Play();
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
            if (_visualizerPlayer is not null)
            {
                _spectrum.SeekTo(0);
                _visualizerPlayer.Time = 0;
            }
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
        _visualizerPlayer?.Stop();
        PlayPauseButton.Content = "▶";
        StatusText.Text = "PLAYLIST FINISHED";
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_mediaPlayer is null)
            return;

        bool playing = _mediaPlayer.IsPlaying;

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
        {
            _mediaPlayer.Time = (long)SeekSlider.Value;
            if (_visualizerPlayer is not null)
            {
                _spectrum.SeekTo((long)SeekSlider.Value);
                _visualizerPlayer.Time = (long)SeekSlider.Value;
            }
        }

        _isSeeking = false;
    }

    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSeeking)
            ElapsedText.Text = FormatTime((long)e.NewValue);
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int volume = Math.Clamp((int)Math.Round(e.NewValue), 0, 200);

        // WPF can raise ValueChanged during XAML initialization before the
        // value label exists, so keep the visual update null-safe.
        if (VolumeValueText is not null)
            VolumeValueText.Text = $"{volume}%";

        if (_mediaPlayer is not null)
        {
            _mediaPlayer.Volume = volume;
        }
    }

    private void VolumeSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.Slider slider)
            return;

        // One mouse-wheel notch changes volume by five percent.
        double change = e.Delta > 0 ? 5 : -5;
        slider.Value = Math.Clamp(slider.Value + change, slider.Minimum, slider.Maximum);
        e.Handled = true;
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

            // Do not destroy the current queue when the selected playlist is
            // empty, has broken paths, or contains only unsupported formats.
            if (loaded.Count == 0)
            {
                App.WriteLog("PLAYLIST OPENED BUT NO AVAILABLE SUPPORTED AUDIO TRACKS WERE FOUND: " + dialog.FileName);
                MessageBox.Show(
                    "The playlist was read, but no playable music files were found.\\n\\n" +
                    "Check that the songs still exist and that the playlist paths are correct. " +
                    "Relative paths are resolved from the playlist's folder.",
                    "YouBex Player", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _mediaPlayer?.Stop();
            _visualizerPlayer?.Stop();
            _currentMedia?.Dispose();
            _visualizerMedia?.Dispose();
            _currentMedia = null;
            _visualizerMedia = null;
            _spectrum.Reset();
            Tracks.Clear();

            foreach (TrackItem track in loaded)
                Tracks.Add(track);

            _currentTrackIndex = -1;
            QueueCountText.Text = $"{Tracks.Count} TRACKS";
            StatusText.Text = $"LOADED {Tracks.Count} TRACKS FROM PLAYLIST";
            App.WriteLog($"M3U PLAYLIST LOADED: {dialog.FileName} ({Tracks.Count} tracks)");
            PlayTrack(0);
        }
        catch (Exception ex)
        {
            App.WriteLog("PLAYLIST OPEN FAILED: " + dialog.FileName, ex);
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
        _visualizerPlayer?.Stop();
        _currentMedia?.Dispose();
        _visualizerMedia?.Dispose();
        _currentMedia = null;
        _visualizerMedia = null;
        _spectrum.Reset();
        Tracks.Clear();
        _currentTrackIndex = -1;
        QueueCountText.Text = "0 TRACKS";
        CurrentTitleText.Text = "Choose a song to begin";
        CurrentDetailText.Text = "Your music, moving in circles";
        MiniTitleText.Text = "Nothing playing";
        PlayPauseButton.Content = "▶";
        StatusText.Text = "QUEUE CLEARED";
    }

    private void Promo_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Title = "YouBex Player Gems Promo",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = false,
            SizeToContent = SizeToContent.WidthAndHeight
        };

        var statusText = new TextBlock
        {
            Text = "Sign in to your KyZer account on the Gems Shop before redeeming.",
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(151, 132, 166)),
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0)
        };

        var header = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var heading = new StackPanel();
        heading.Children.Add(new TextBlock
        {
            Text = "KYZER GEMS REWARD",
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(226, 153, 255)),
            FontSize = 9,
            FontWeight = FontWeights.Bold
        });
        heading.Children.Add(new TextBlock
        {
            Text = "YouBex Player Promo",
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(250, 242, 255)),
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 5, 0, 0)
        });
        header.Children.Add(heading);

        var closeButton = new Button
        {
            Content = "×",
            Width = 30,
            Height = 30,
            FontSize = 18,
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(194, 178, 207)),
            Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(35, 25, 45)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(69, 48, 86)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top
        };
        closeButton.Click += (_, _) => dialog.Close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);

        var codePanel = new Border
        {
            Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(28, 17, 39)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(128, 59, 164)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 15, 18, 15),
            Child = new StackPanel()
        };
        var codeStack = (StackPanel)codePanel.Child;
        codeStack.Children.Add(new TextBlock
        {
            Text = "YOUR PROMO CODE",
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(143, 125, 157)),
            FontSize = 8,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        codeStack.Children.Add(new TextBlock
        {
            Text = PromoCode,
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(255, 231, 255)),
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        });
        codeStack.Children.Add(new TextBlock
        {
            Text = $"{PromoGemAmount} GEMS",
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(228, 126, 255)),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 0)
        });

        var copyButton = CreatePromoDialogButton(
            "COPY CODE",
            System.Windows.Media.Color.FromRgb(143, 59, 195),
            System.Windows.Media.Color.FromRgb(196, 92, 255));
        copyButton.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(PromoCode);
                statusText.Text = "PROMO CODE COPIED — READY TO REDEEM";
            }
            catch (Exception ex)
            {
                App.WriteLog("PROMO CODE COPY FAILED", ex);
                statusText.Text = "Could not copy the code. Please select and copy it manually.";
            }
        };

        var redeemButton = CreatePromoDialogButton(
            "REDEEM GEMS",
            System.Windows.Media.Color.FromRgb(43, 28, 57),
            System.Windows.Media.Color.FromRgb(104, 59, 132));
        redeemButton.Margin = new Thickness(0);
        redeemButton.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(GemsShopUrl) { UseShellExecute = true });
                statusText.Text = "GEMS SHOP OPENED — SIGN IN BEFORE REDEEMING";
            }
            catch (Exception ex)
            {
                App.WriteLog("GEMS SHOP OPEN FAILED", ex);
                statusText.Text = "Could not open the Gems Shop. Please open it in your browser.";
            }
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 17, 0, 0)
        };
        actions.Children.Add(copyButton);
        actions.Children.Add(redeemButton);

        var content = new StackPanel { Width = 390 };
        content.Children.Add(header);
        content.Children.Add(codePanel);
        content.Children.Add(actions);
        content.Children.Add(statusText);

        dialog.Content = new Border
        {
            Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(16, 11, 22)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(91, 48, 117)),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(25),
            Child = content
        };

        dialog.ShowDialog();
    }

    private static Button CreatePromoDialogButton(
        string label,
        System.Windows.Media.Color background,
        System.Windows.Media.Color border)
    {
        return new Button
        {
            Content = label,
            MinWidth = 145,
            Padding = new Thickness(15, 11, 15, 11),
            Margin = new Thickness(0, 0, 9, 0),
            Background = new System.Windows.Media.SolidColorBrush(background),
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(255, 250, 255)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(border),
            BorderThickness = new Thickness(1),
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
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
            rate => _visualizerPlayer?.SetRate(rate))
        {
            Owner = this
        };

        settings.ShowDialog();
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
        else if (e.Key == Key.T && !control)
            Visualizer.CycleTheme();
        else if (e.Key == Key.OemOpenBrackets && !control)
            StatusText.Text = $"VISUAL SYNC {Visualizer.NudgeDelay(-10)} ms";
        else if (e.Key == Key.OemCloseBrackets && !control)
            StatusText.Text = $"VISUAL SYNC {Visualizer.NudgeDelay(10)} ms";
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
            VolumeSlider.Value = Math.Min(200, VolumeSlider.Value + 5);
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

        long target = Math.Clamp(_mediaPlayer.Time + milliseconds, 0, _mediaPlayer.Length);
        _mediaPlayer.Time = target;
        if (_visualizerPlayer is not null)
        {
            _spectrum.SeekTo(target);
            _visualizerPlayer.Time = target;
        }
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
        try { _visualizerPlayer?.Stop(); } catch { }

        _mediaPlayer?.Dispose();
        _visualizerPlayer?.Dispose();
        _currentMedia?.Dispose();
        _visualizerMedia?.Dispose();
        _libVlc?.Dispose();
    }
}
