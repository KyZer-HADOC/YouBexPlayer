using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YouBexPlayer;

internal sealed class PromoWindow : Window
{
    private const string PromoCode = "YouBex-9845";
    private const string GemsShopUrl = "https://kyzerhadoc.netlify.app/shop.html";
    private readonly TextBlock _statusText;

    public PromoWindow(Window owner)
    {
        Title = "YouBex Player Promo";
        Width = 430;
        Height = 315;
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = System.Windows.WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");

        var content = new StackPanel();

        var header = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headings = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        headings.Children.Add(new TextBlock
        {
            Text = "YOUBEX PLAYER  /  KYZER REWARDS",
            Foreground = ToBrush("#B99ACB"),
            FontSize = 9,
            FontWeight = FontWeights.Bold
        });
        headings.Children.Add(new TextBlock
        {
            Text = "300 Gems unlocked",
            Foreground = ToBrush("#FFF7FF"),
            FontSize = 23,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 7, 0, 0)
        });
        header.Children.Add(headings);

        var closeButton = new Button
        {
            Content = "×",
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            Background = ToBrush("#25172F"),
            Foreground = ToBrush("#E9DDF0"),
            BorderThickness = new Thickness(0),
            FontSize = 17,
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top
        };
        closeButton.Click += (_, _) => Close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        content.Children.Add(header);

        content.Children.Add(new TextBlock
        {
            Text = "Use this one-time promo code on the KyZer Gems Shop.",
            Foreground = ToBrush("#A99AB4"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 15)
        });

        var codeCard = new Border
        {
            Background = ToBrush("#0A0710"),
            BorderBrush = ToBrush("#56336C"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(15, 12, 15, 13)
        };
        var codeContent = new StackPanel();
        codeContent.Children.Add(new TextBlock
        {
            Text = "PROMO CODE",
            Foreground = ToBrush("#927FA0"),
            FontSize = 8,
            FontWeight = FontWeights.Bold
        });
        codeContent.Children.Add(new TextBlock
        {
            Text = PromoCode,
            Foreground = ToBrush("#F5C8FF"),
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 5, 0, 0)
        });
        codeCard.Child = codeContent;
        content.Children.Add(codeCard);

        _statusText = new TextBlock
        {
            Text = "Reward: 300 Gems",
            Foreground = ToBrush("#9C8AA8"),
            FontSize = 9,
            Margin = new Thickness(1, 12, 0, 13)
        };
        content.Children.Add(_statusText);

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var copyButton = MakeButton("COPY CODE", "#A33FE0", "#FFFFFF");
        copyButton.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(PromoCode);
                _statusText.Text = "Promo code copied to clipboard.";
                _statusText.Foreground = ToBrush("#B9F3D0");
            }
            catch
            {
                _statusText.Text = "Clipboard is busy. Select the code above to copy it.";
                _statusText.Foreground = ToBrush("#FFC5A8");
            }
        };

        var redeemButton = MakeButton("OPEN GEMS SHOP  ↗", "#24182D", "#F0DDF8");
        redeemButton.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(GemsShopUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Could not open the Gems Shop.\n\n" + ex.Message,
                    "YouBex Player",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        };

        actions.Children.Add(copyButton);
        actions.Children.Add(redeemButton);
        content.Children.Add(actions);

        var shell = new Border
        {
            Background = ToBrush("#100B16"),
            BorderBrush = ToBrush("#633B7D"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(19),
            Padding = new Thickness(25),
            Child = content
        };
        Content = shell;
    }

    private static Button MakeButton(string text, string background, string foreground)
    {
        return new Button
        {
            Content = text,
            Background = ToBrush(background),
            Foreground = ToBrush(foreground),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 0, 9, 0),
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Cursor = System.Windows.Input.Cursors.Hand,
            MinHeight = 39
        };
    }

    private static SolidColorBrush ToBrush(string color) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
}
