using System.Windows;

namespace Brisa.Windows;

public partial class SettingsWindow : Window
{
    public BrisaSettings Result { get; private set; }

    public SettingsWindow(BrisaSettings settings)
    {
        InitializeComponent();
        Result = settings.Copy();

        ThemeCombo.SelectedIndex = settings.LightTheme ? 1 : 0;
        LanguageCombo.SelectedIndex = settings.Language switch
        {
            "en" => 1,
            "es" => 2,
            _ => 0
        };
        PreloadCombo.SelectedIndex = settings.PreloadMode switch
        {
            "main" => 1,
            "all" => 2,
            _ => 0
        };
        HideRecommendationsCheck.IsChecked = settings.HideRecommendations;
        ZoomSlider.Value = Math.Clamp(settings.Zoom, 0.8, 1.4);
        ZoomSlider.ValueChanged += (_, _) =>
            ZoomValue.Text = $"{Math.Round(ZoomSlider.Value * 100)}%";
        ZoomValue.Text = $"{Math.Round(ZoomSlider.Value * 100)}%";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result = new BrisaSettings
        {
            LightTheme = ThemeCombo.SelectedIndex == 1,
            Language = LanguageCombo.SelectedIndex switch
            {
                1 => "en",
                2 => "es",
                _ => "pt"
            },
            PreloadMode = PreloadCombo.SelectedIndex switch
            {
                1 => "main",
                2 => "all",
                _ => "off"
            },
            HideRecommendations = HideRecommendationsCheck.IsChecked == true,
            Zoom = ZoomSlider.Value
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
