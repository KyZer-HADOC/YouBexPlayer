using LibVLCSharp.Shared;
using VlcMediaPlayer = LibVLCSharp.Shared.MediaPlayer;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LibVLCSharp.Shared.Structures;

namespace YouBexPlayer;

/// <summary>
/// Audio controls backed entirely by libVLC: its native equalizer,
/// audio-track selection, channel modes, playback rate and output devices.
/// </summary>
public sealed class AudioSettingsWindow : Window
{
    private readonly VlcMediaPlayer _player;
    private readonly Action<Equalizer> _applyEqualizer;
    private readonly Action<float>? _applyPlaybackRate;
    private readonly StackPanel _root = new();
    private readonly List<Slider> _bandSliders = new();
    private Equalizer _equalizer;
    private Slider? _preampSlider;
    private ComboBox? _presetCombo;
    private bool _loading;

    public AudioSettingsWindow(
        VlcMediaPlayer player,
        Equalizer? currentEqualizer,
        Action<Equalizer> applyEqualizer,
        Action<float>? applyPlaybackRate = null)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _applyEqualizer = applyEqualizer;
        _applyPlaybackRate = applyPlaybackRate;
        _equalizer = currentEqualizer ?? new Equalizer();

        Title = "YouBex Player — Audio";
        Width = 620;
        Height = 760;
        MinWidth = 540;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("#090E17");
        Foreground = Brush("#EEF5FF");

        _applyEqualizer(_equalizer);
        BuildInterface();
    }

    private void BuildInterface()
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(24)
        };

        _root.Margin = new Thickness(0);
        scroll.Content = _root;

        _root.Children.Add(Heading("AUDIO CONTROL", "VLC-powered music settings"));
        AddSectionTitle("EQUALIZER");

        _presetCombo = new ComboBox
        {
            Height = 36,
            Margin = new Thickness(0, 0, 0, 12),
            Background = Brush("#172337"),
            Foreground = Brush("#EAF4FF"),
            BorderBrush = Brush("#2B405B"),
            Padding = new Thickness(8, 4, 8, 4)
        };

        uint presetCount = _equalizer.PresetCount;
        for (uint i = 0; i < presetCount; i++)
        {
            string name = _equalizer.PresetName(i) ?? $"Preset {i + 1}";
            _presetCombo.Items.Add(new ComboBoxItem { Content = name, Tag = i });
        }

        if (_presetCombo.Items.Count > 0)
            _presetCombo.SelectedIndex = 0;

        _presetCombo.SelectionChanged += PresetCombo_SelectionChanged;
        _root.Children.Add(_presetCombo);

        _preampSlider = AddSliderRow("PREAMP", -20, 20, _equalizer.Preamp,
            value =>
            {
                _equalizer.SetPreamp((float)value);
                _player.SetEqualizer(_equalizer);
            });

        uint bandCount = _equalizer.BandCount;
        for (uint i = 0; i < bandCount; i++)
        {
            uint band = i;
            float frequency = _equalizer.BandFrequency(band);
            string label = frequency >= 1000
                ? $"{frequency / 1000f:0.#} kHz"
                : $"{frequency:0} Hz";

            var slider = AddSliderRow(label, -20, 20, _equalizer.Amp(band),
                value =>
                {
                    _equalizer.SetAmp((float)value, band);
                    _player.SetEqualizer(_equalizer);
                });

            _bandSliders.Add(slider);
        }

        AddSectionTitle("PLAYBACK");

        AddComboRow("AUDIO TRACK", GetAudioTracks(), selected =>
        {
            if (selected?.Tag is int id)
                _player.SetAudioTrack(id);
        });

        var channelOptions = new[]
        {
            new Choice("Stereo", AudioOutputChannel.Stereo),
            new Choice("Reverse stereo", AudioOutputChannel.RStereo),
            new Choice("Left only", AudioOutputChannel.Left),
            new Choice("Right only", AudioOutputChannel.Right),
            new Choice("Dolby surround", AudioOutputChannel.Dolbys)
        };
        AddComboRow("CHANNEL MODE", channelOptions.Select(item =>
            new ComboBoxItem { Content = item.Name, Tag = item.Value }).ToList(), selected =>
        {
            if (selected?.Tag is AudioOutputChannel channel)
                _player.SetChannel(channel);
        }, channelOptions.First(item => item.Value == _player.Channel).Name);

        var speedOptions = new[] { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
        AddComboRow("PLAYBACK SPEED", speedOptions.Select(speed =>
            new ComboBoxItem
            {
                Content = $"{speed.ToString("0.##", CultureInfo.InvariantCulture)}×",
                Tag = speed
            }).ToList(), selected =>
        {
            if (selected?.Tag is float rate)
            {
                _player.SetRate(rate);
                _applyPlaybackRate?.Invoke(rate);
            }
        }, $"{_player.Rate.ToString("0.##", CultureInfo.InvariantCulture)}×");

        AddSectionTitle("VLC AUDIO DEVICE");

        AudioOutputDevice[] outputDevices;
        try
        {
            outputDevices = _player.AudioOutputDeviceEnum;
        }
        catch
        {
            outputDevices = Array.Empty<AudioOutputDevice>();
        }

        if (outputDevices.Length > 0)
        {
            string? currentDevice = _player.OutputDevice;
            var deviceItems = outputDevices.Select(device => new ComboBoxItem
            {
                Content = device.Description,
                Tag = device.DeviceIdentifier
            }).ToList();

            string? selectedDeviceName = outputDevices
                .Where(device => string.Equals(
                    device.DeviceIdentifier,
                    currentDevice,
                    StringComparison.OrdinalIgnoreCase))
                .Select(device => device.Description)
                .FirstOrDefault();

            AddComboRow("OUTPUT DEVICE", deviceItems, selected =>
            {
                if (selected?.Tag is string deviceId &&
                    !string.IsNullOrWhiteSpace(deviceId))
                {
                    try
                    {
                        _player.SetOutputDevice(deviceId);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            "VLC could not switch to this audio device.\n\n" + ex.Message,
                            "YouBex Player",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }
            }, selectedDeviceName);
        }
        else
        {
            _root.Children.Add(new TextBlock
            {
                Text = "VLC is managing the Windows default audio device. " +
                       "The active VLC audio backend does not expose a device list.",
                Foreground = Brush("#71839D"),
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
        }

        var notice = new TextBlock
        {
            Text = "VLC handles audio decoding, output, volume, equalizer, tracks, channels and playback speed.",
            Foreground = Brush("#71839D"),
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 20, 0, 0)
        };
        _root.Children.Add(notice);

        Content = scroll;
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _presetCombo?.SelectedItem is not ComboBoxItem selected ||
            selected.Tag is not uint presetIndex)
            return;

        var replacement = new Equalizer(presetIndex);
        _equalizer = replacement;
        _applyEqualizer(_equalizer);
        RefreshEqualizerSliders();
    }

    private void RefreshEqualizerSliders()
    {
        _loading = true;

        if (_preampSlider is not null)
            _preampSlider.Value = _equalizer.Preamp;

        uint count = Math.Min((uint)_bandSliders.Count, _equalizer.BandCount);
        for (uint i = 0; i < count; i++)
            _bandSliders[(int)i].Value = _equalizer.Amp(i);

        _loading = false;
        _player.SetEqualizer(_equalizer);
    }

    private List<ComboBoxItem> GetAudioTracks()
    {
        var items = new List<ComboBoxItem>();
        foreach (var track in _player.AudioTrackDescription)
        {
            items.Add(new ComboBoxItem
            {
                Content = track.Name,
                Tag = track.Id
            });
        }

        if (items.Count == 0)
        {
            items.Add(new ComboBoxItem
            {
                Content = "Default audio track",
                Tag = -1
            });
        }

        return items;
    }

    private void AddComboRow(
        string title,
        List<ComboBoxItem> items,
        Action<ComboBoxItem?> onChanged,
        string? selectedText = null)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 13) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        row.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Brush("#8D9DB4"),
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var combo = new ComboBox
        {
            Height = 35,
            Background = Brush("#172337"),
            Foreground = Brush("#EAF4FF"),
            BorderBrush = Brush("#2B405B"),
            Padding = new Thickness(8, 4, 8, 4)
        };

        foreach (ComboBoxItem item in items)
            combo.Items.Add(item);

        if (!string.IsNullOrWhiteSpace(selectedText))
        {
            combo.SelectedItem = items.FirstOrDefault(item =>
                string.Equals(item.Content?.ToString(), selectedText, StringComparison.OrdinalIgnoreCase));
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (!_loading)
                onChanged(combo.SelectedItem as ComboBoxItem);
        };

        Grid.SetColumn(combo, 1);
        row.Children.Add(combo);
        _root.Children.Add(row);

        if (combo.SelectedIndex < 0 && combo.Items.Count > 0)
            combo.SelectedIndex = 0;
    }

    private Slider AddSliderRow(
        string title,
        double min,
        double max,
        double value,
        Action<double> onChanged)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

        row.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Brush("#9AAAC0"),
            FontSize = 9,
            VerticalAlignment = VerticalAlignment.Center
        });

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            TickFrequency = 1,
            IsSnapToTickEnabled = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 12, 0),
            Foreground = Brush("#71DFF2")
        };

        var valueText = new TextBlock
        {
            Text = $"{value:+0.0;-0.0;0.0} dB",
            Foreground = Brush("#7EDDED"),
            FontSize = 9,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        slider.ValueChanged += (_, args) =>
        {
            valueText.Text = $"{args.NewValue:+0.0;-0.0;0.0} dB";
            if (!_loading)
                onChanged(args.NewValue);
        };

        Grid.SetColumn(slider, 1);
        Grid.SetColumn(valueText, 2);
        row.Children.Add(slider);
        row.Children.Add(valueText);
        _root.Children.Add(row);

        return slider;
    }

    private void AddSectionTitle(string text)
    {
        _root.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Brush("#70DFF2"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 20, 0, 12)
        });
    }

    private static StackPanel Heading(string title, string subtitle)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("#F1F6FF")
        });
        panel.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 10,
            Foreground = Brush("#8293AA"),
            Margin = new Thickness(0, 4, 0, 0)
        });
        return panel;
    }

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    private sealed record Choice(string Name, AudioOutputChannel Value);
}
