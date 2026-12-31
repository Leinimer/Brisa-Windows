using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brisa.Windows;

public partial class MainWindow : Window
{
    private bool _isDark = true;
    private bool _cinema;
    private WindowStyle _previousStyle;
    private WindowState _previousState;
    private Rect _previousBounds;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitializeBrowserAsync();
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            var dataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Brisa-Windows", "WebView2");
            Directory.CreateDirectory(dataPath);

            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataPath);
            await Browser.EnsureCoreWebView2Async(environment);

            var core = Browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.IsZoomControlEnabled = true;
            core.WebMessageReceived += Browser_WebMessageReceived;
            core.NewWindowRequested += Browser_NewWindowRequested;
            core.NavigationStarting += Browser_NavigationStarting;

            await InstallBrisaScriptsAsync();
            Browser.Source = new Uri("https://www.youtube.com/feed/subscriptions");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Não foi possível iniciar o navegador integrado.\n\n{ex.Message}",
                "Brisa — erro de inicialização", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task InstallBrisaScriptsAsync()
    {
        var webFolder = Path.Combine(AppContext.BaseDirectory, "web");
        var cssPath = Path.Combine(webFolder, "estilo.css");
        var jsPath = Path.Combine(webFolder, "tela.js");

        if (!File.Exists(cssPath) || !File.Exists(jsPath))
            throw new FileNotFoundException("Os arquivos web/estilo.css e web/tela.js não foram encontrados.");

        var css = await File.ReadAllTextAsync(cssPath);
        var js = await File.ReadAllTextAsync(jsPath);
        js = js.Replace(
            "window.webkit.messageHandlers.tela.postMessage(msg)",
            "window.chrome.webview.postMessage(msg)");

        var cssJson = JsonSerializer.Serialize(css);
        var scriptTemplate = """
            (() => {
              const host = location.hostname.toLowerCase();
              if (host === 'music.youtube.com') {
                const s = document.createElement('style');
                s.textContent = 'html, body, * { scrollbar-width:none !important; } ::-webkit-scrollbar { display:none !important; width:0 !important; height:0 !important; }';
                (document.head || document.documentElement).appendChild(s);
                return;
              }
              if (!/(^|\\.)youtube\\.com$/.test(host)) return;
              const TELA_CLARO = false;
              const TELA_SEM_REC = false;
              const TELA_TEXTOS = {
                aSeguir: 'A seguir',
                sair: 'Sair do modo cinema (Esc)',
                voltar: 'Voltar 10 segundos (←)',
                tocar: 'Tocar ou pausar (espaço)',
                avancar: 'Avançar 10 segundos (→)'
              };
              const TELA_CSS = __BRISA_CSS_JSON__;
              __BRISA_PAGE_SCRIPT__
            })();
            """;
        var script = scriptTemplate
            .Replace("__BRISA_CSS_JSON__", cssJson, StringComparison.Ordinal)
            .Replace("__BRISA_PAGE_SCRIPT__", js, StringComparison.Ordinal);

        await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);
    }

    private void Browser_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) return;
        if (IsInternalHost(uri.Host)) Browser.CoreWebView2.Navigate(uri.ToString());
        else OpenExternal(uri);
    }

    private void Browser_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme is not ("http" or "https")) e.Cancel = true;
    }

    private static bool IsInternalHost(string host)
    {
        var allowed = new[] { "youtube.com", "google.com", "google.com.br", "gstatic.com",
            "googleusercontent.com", "youtube-nocookie.com", "ytimg.com", "googlevideo.com", "gg.google.com" };
        host = host.ToLowerInvariant();
        return allowed.Any(domain => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal));
    }

    private static void OpenExternal(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https" or "mailto")) return;
        try { Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true }); }
        catch { }
    }

    private void Browser_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            if (!json.RootElement.TryGetProperty("acao", out var actionElement)) return;
            switch (actionElement.GetString())
            {
                case "sairCinema": SetCinema(false); break;
                case "telaCheia":
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    break;
                case "controles": break;
            }
        }
        catch (JsonException) { }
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

    private void Cinema_Click(object sender, RoutedEventArgs e)
    {
        if (!_cinema && Browser.Source?.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase) == true)
        {
            _ = Browser.ExecuteScriptAsync("window.telaCinema && window.telaCinema(true);");
            SetCinema(true);
        }
        else
        {
            _ = Browser.ExecuteScriptAsync("window.telaCinema && window.telaCinema(false);");
            SetCinema(false);
        }
    }

    private void SetCinema(bool enabled)
    {
        if (_cinema == enabled) return;
        _cinema = enabled;
        if (enabled)
        {
            _previousStyle = WindowStyle;
            _previousState = WindowState;
            _previousBounds = RestoreBounds;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = _previousStyle == WindowStyle.None ? WindowStyle.SingleBorderWindow : _previousStyle;
            if (_previousState == WindowState.Maximized) WindowState = WindowState.Maximized;
            else if (_previousBounds.Width > 0 && _previousBounds.Height > 0)
            {
                Left = _previousBounds.Left; Top = _previousBounds.Top;
                Width = _previousBounds.Width; Height = _previousBounds.Height;
            }
        }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        _isDark = !_isDark;
        Background = new SolidColorBrush(_isDark ? Color.FromRgb(20, 22, 27) : Color.FromRgb(245, 246, 248));
        _ = Browser.ExecuteScriptAsync($"window.telaTema && window.telaTema({(_isDark ? "false" : "true")});");
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show("As configurações completas do Brisa para Windows serão implementadas nas próximas etapas.",
            "Brisa — Configurações", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
