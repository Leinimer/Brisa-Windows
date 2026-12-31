using Microsoft.Web.WebView2.Core;
using System.Windows;
using System.Windows.Controls;

namespace Brisa.Windows;

public partial class MainWindow : Window
{
    private bool _isDark = true;
    private bool _cinema;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitializeBrowserAsync();
    }

    private async Task InitializeBrowserAsync()
    {
        var dataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Brisa-Windows", "WebView2");
        Directory.CreateDirectory(dataPath);

        var environment = await CoreWebView2Environment.CreateAsync(
            userDataFolder: dataPath);
        await Browser.EnsureCoreWebView2Async(environment);

        Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
        Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
        Browser.CoreWebView2.Settings.AreDevToolsEnabled = true;
        Browser.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                Browser.CoreWebView2.Navigate(uri.ToString());
        };

        Browser.Source = new Uri("https://www.youtube.com/feed/subscriptions");
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2?.CanGoBack == true) Browser.CoreWebView2.GoBack();
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2?.CanGoForward == true) Browser.CoreWebView2.GoForward();
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => Browser.CoreWebView2?.Reload();

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string address } && Uri.TryCreate(address, UriKind.Absolute, out var uri))
            Browser.Source = uri;
    }

    private async void Cinema_Click(object sender, RoutedEventArgs e)
    {
        _cinema = !_cinema;
        if (_cinema)
        {
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = WindowState.Normal;
        }
        await Browser.ExecuteScriptAsync(
            "document.querySelector('button.ytp-size-button')?.click();");
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _isDark = !_isDark;
        Background = _isDark
            ? new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(20, 22, 27))
            : new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(245, 246, 248));
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "As configurações completas serão implementadas na próxima etapa.",
            "Brisa — Configurações", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
