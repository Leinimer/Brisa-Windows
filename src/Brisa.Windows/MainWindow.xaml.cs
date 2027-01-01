using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace Brisa.Windows;

public partial class MainWindow : Window
{
    private sealed record Section(string Key, string Route);

    private static readonly Section[] Sections =
    [
        new("subscriptions", "https://www.youtube.com/feed/subscriptions"),
        new("watchlater", "https://www.youtube.com/playlist?list=WL"),
        new("recommendations", "https://www.youtube.com/"),
        new("history", "https://www.youtube.com/feed/history"),
        new("playlists", "https://www.youtube.com/feed/playlists"),
        new("channels", "https://www.youtube.com/feed/channels"),
        new("music", "https://music.youtube.com/")
    ];

    private readonly Dictionary<string, WebView2> _pages = new(StringComparer.Ordinal);
    private CoreWebView2Environment? _environment;
    private WebView2? _activeBrowser;
    private string _activeSection = "subscriptions";
    private BrisaSettings _settings = BrisaSettings.Load();
    private bool _cinema;
    private bool _checkingForUpdates;
    private VelopackAsset? _pendingUpdate;
    private DispatcherTimer? _updateTimer;
    private WindowStyle _previousStyle;
    private WindowState _previousState;
    private Rect _previousBounds;

    // Estado separado do modo de tela cheia nativo do player do YouTube.
    private bool _browserFullscreen;
    private WebView2? _browserFullscreenPage;
    private WindowStyle _browserPreviousWindowStyle;
    private WindowState _browserPreviousWindowState;
    private ResizeMode _browserPreviousResizeMode;
    private bool _browserPreviousTopmost;
    private Visibility _browserPreviousToolbarVisibility;
    private Rect _browserPreviousBounds;

    private const uint MonitorDefaultToNearest = 2;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopmost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitializeBrowserAsync();
        BrowserHost.SizeChanged += (_, _) => ApplyPageLayoutToAll();
        ApplyThemeResources();
        TranslateInterface();
        UpdateTabHighlight();
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            var profilePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Brisa-Windows", "WebView2");
            Directory.CreateDirectory(profilePath);

            _environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profilePath);
            await SwitchSectionAsync("subscriptions");
            await PreloadConfiguredSectionsAsync();

            // Primeira verificação após a interface iniciar e novas verificações
            // enquanto o aplicativo permanecer aberto (a cada 30 minutos).
            _ = CheckForUpdatesAfterStartupAsync();
            _updateTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(30)
            };
            _updateTimer.Tick += async (_, _) =>
                await CheckForUpdatesAsync(showNoUpdates: false);
            _updateTimer.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"O Brisa não conseguiu iniciar o navegador integrado.\n\n{ex.Message}",
                "Brisa — erro de inicialização", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task<WebView2> CreatePageAsync(Section section)
    {
        if (_environment is null)
            throw new InvalidOperationException("O ambiente do WebView2 ainda não foi inicializado.");

        var view = new WebView2
        {
            Visibility = Visibility.Collapsed,
            DefaultBackgroundColor = _settings.LightTheme
                ? System.Drawing.Color.FromArgb(255, 245, 245, 247)
                : System.Drawing.Color.FromArgb(255, 10, 10, 13),
            ZoomFactor = _settings.Zoom
        };

        BrowserHost.Children.Add(view);
        _pages.Add(section.Key, view);

        try
        {
            await view.EnsureCoreWebView2Async(_environment);
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.Settings.IsZoomControlEnabled = true;
            core.ContainsFullScreenElementChanged += (_, _) =>
                Dispatcher.BeginInvoke(new Action(() => HandleWebViewFullscreenChanged(view)));
            core.NewWindowRequested += (_, e) => HandleNewWindow(view, e);
            core.NavigationStarting += (_, e) => HandleNavigationStarting(e);
            core.WebMessageReceived += (_, e) => HandleWebMessage(view, e);
            core.NavigationCompleted += async (_, _) =>
            {
                await ApplyPagePreferencesAsync(view);
                await ApplyPageLayoutAsync(view);
            };

            await InstallBrisaScriptsAsync(view);
            view.Source = new Uri(section.Route);
            return view;
        }
        catch
        {
            BrowserHost.Children.Remove(view);
            _pages.Remove(section.Key);
            throw;
        }
    }

    private async Task InstallBrisaScriptsAsync(WebView2 view)
    {
        var webFolder = Path.Combine(AppContext.BaseDirectory, "web");
        var cssPath = Path.Combine(webFolder, "estilo.css");
        var jsPath = Path.Combine(webFolder, "tela.js");

        if (!File.Exists(cssPath) || !File.Exists(jsPath))
            throw new FileNotFoundException("Os arquivos web/estilo.css e web/tela.js não foram encontrados.");

        var css = await File.ReadAllTextAsync(cssPath);
        var js = await File.ReadAllTextAsync(jsPath);

        // Adaptar a ponte original WKWebView para o canal de mensagens do WebView2.
        js = js.Replace(
            "window.webkit.messageHandlers.tela.postMessage(msg)",
            "window.chrome.webview.postMessage(msg)",
            StringComparison.Ordinal);

        var values = new Dictionary<string, string>
        {
            ["aSeguir"] = Text("A seguir", "Up next", "A continuación"),
            ["sair"] = Text("Sair do modo cinema (Esc)", "Exit cinema mode (Esc)", "Salir del modo cine (Esc)"),
            ["voltar"] = Text("Voltar 10 segundos (←)", "Back 10 seconds (←)", "Atrás 10 segundos (←)"),
            ["tocar"] = Text("Tocar ou pausar (espaço)", "Play or pause (space)", "Reproducir o pausar (espacio)"),
            ["avancar"] = Text("Avançar 10 segundos (→)", "Forward 10 seconds (→)", "Adelante 10 segundos (→)")
        };

        var template = """
            (() => {
              const host = location.hostname.toLowerCase();
              if (host === 'music.youtube.com') {
                const s = document.createElement('style');
                s.textContent = 'html, body, * { scrollbar-width:none !important; } ::-webkit-scrollbar { display:none !important; width:0 !important; height:0 !important; }';
                (document.head || document.documentElement).appendChild(s);
                return;
              }
              if (!/(^|\.)youtube\.com$/.test(host)) return;
              const TELA_CLARO = __BRISA_LIGHT__;
              const TELA_SEM_REC = __BRISA_HIDE_RECOMMENDATIONS__;
              const TELA_TEXTOS = __BRISA_TEXTS__;
              const TELA_CSS = __BRISA_CSS__;
              __BRISA_JS__
            })();
            """;

        var script = template
            .Replace("__BRISA_LIGHT__", _settings.LightTheme ? "true" : "false", StringComparison.Ordinal)
            .Replace("__BRISA_HIDE_RECOMMENDATIONS__", _settings.HideRecommendations ? "true" : "false", StringComparison.Ordinal)
            .Replace("__BRISA_TEXTS__", JsonSerializer.Serialize(values), StringComparison.Ordinal)
            .Replace("__BRISA_CSS__", JsonSerializer.Serialize(css), StringComparison.Ordinal)
            .Replace("__BRISA_JS__", js, StringComparison.Ordinal);

        await view.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);
    }

    private async Task SwitchSectionAsync(string key)
    {
        var section = Sections.FirstOrDefault(x => x.Key == key);
        if (section is null) return;

        if (_browserFullscreen)
        {
            if (_browserFullscreenPage?.CoreWebView2 is not null)
            {
                try { await _browserFullscreenPage.ExecuteScriptAsync("document.exitFullscreen?.();"); }
                catch { }
            }
            ExitBrowserFullscreen();
        }

        if (_cinema) ExitCinema();

        if (_activeBrowser is not null && !ReferenceEquals(_activeBrowser, _pages.GetValueOrDefault(key)))
        {
            try
            {
                await _activeBrowser.ExecuteScriptAsync(
                    "(()=>{const p=document.getElementById('movie_player');if(p&&p.pauseVideo)p.pauseVideo();document.querySelectorAll('video').forEach(v=>{if(!v.paused)v.pause();});})();");
            }
            catch { }
        }

        if (!_pages.TryGetValue(key, out var view))
            view = await CreatePageAsync(section);

        foreach (var page in _pages.Values) page.Visibility = Visibility.Collapsed;
        view.Visibility = Visibility.Visible;
        _activeBrowser = view;
        _activeSection = key;
        UpdateTabHighlight();

        await ApplyPagePreferencesAsync(view);
        await ApplyPageLayoutAsync(view);
    }

    private async Task PreloadConfiguredSectionsAsync()
    {
        if (_settings.PreloadMode == "off") return;

        var toPreload = _settings.PreloadMode == "all"
            ? Sections
            : Sections.Take(4).ToArray();

        foreach (var section in toPreload)
        {
            if (_pages.ContainsKey(section.Key)) continue;
            try { await CreatePageAsync(section); }
            catch { /* Falha em uma aba não deve interromper as demais. */ }
        }
    }

    // O WebView2 informa quando um elemento HTML (como o player do YouTube)
    // entra ou sai de tela cheia. O host precisa expandir a janela WPF para o monitor.
    private void HandleWebViewFullscreenChanged(WebView2 view)
    {
        if (!ReferenceEquals(view, _activeBrowser)) return;

        var containsFullscreenElement = view.CoreWebView2?.ContainsFullScreenElement == true;
        if (containsFullscreenElement)
            EnterBrowserFullscreen(view);
        else if (ReferenceEquals(view, _browserFullscreenPage))
            ExitBrowserFullscreen();
    }

    private void EnterBrowserFullscreen(WebView2 view)
    {
        if (_browserFullscreen) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero) return;

        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo)) return;

        _browserPreviousWindowStyle = WindowStyle;
        _browserPreviousWindowState = WindowState;
        _browserPreviousResizeMode = ResizeMode;
        _browserPreviousTopmost = Topmost;
        _browserPreviousToolbarVisibility = Toolbar.Visibility;
        _browserPreviousBounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;
        _browserFullscreenPage = view;
        _browserFullscreen = true;

        // Sem bordas, sem barra superior e acima da barra de tarefas.
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Toolbar.Visibility = Visibility.Collapsed;
        UpdateLayout();

        var bounds = monitorInfo.Monitor;
        var positioned = SetWindowPos(
            hwnd,
            HwndTopmost,
            bounds.Left,
            bounds.Top,
            bounds.Right - bounds.Left,
            bounds.Bottom - bounds.Top,
            SwpNoOwnerZOrder | SwpFrameChanged | SwpShowWindow);

        if (!positioned)
        {
            // Plano alternativo: maximiza sem bordas, caso o Windows recuse SetWindowPos.
            WindowState = WindowState.Maximized;
        }
    }

    private void ExitBrowserFullscreen()
    {
        if (!_browserFullscreen) return;

        _browserFullscreen = false;
        _browserFullscreenPage = null;

        // Restaura primeiro o estilo e o tamanho; depois, o estado maximizado/minimizado.
        WindowState = WindowState.Normal;
        Toolbar.Visibility = _browserPreviousToolbarVisibility;
        WindowStyle = _browserPreviousWindowStyle;
        ResizeMode = _browserPreviousResizeMode;
        Topmost = _browserPreviousTopmost;

        if (_browserPreviousBounds.Width > 0 && _browserPreviousBounds.Height > 0)
        {
            Left = _browserPreviousBounds.Left;
            Top = _browserPreviousBounds.Top;
            Width = _browserPreviousBounds.Width;
            Height = _browserPreviousBounds.Height;
        }

        WindowState = _browserPreviousWindowState;
        UpdateLayout();
    }

    private async Task CheckForUpdatesAfterStartupAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (!IsLoaded || !IsVisible) return;
        await CheckForUpdatesAsync(showNoUpdates: false);
    }

    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is not null)
        {
            var restart = MessageBox.Show(
                Text("A atualização já foi baixada. Reiniciar o Brisa agora para aplicá-la?", 
                     "The update is already downloaded. Restart Brisa now to apply it?",
                     "La actualización ya se descargó. ¿Reiniciar Brisa ahora para aplicarla?"),
                "Brisa", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (restart == MessageBoxResult.Yes)
                new UpdateManager(new GithubSource("https://github.com/Leinimer/Brisa-Windows", null, false))
                    .ApplyUpdatesAndRestart(_pendingUpdate);
            return;
        }

        await CheckForUpdatesAsync(showNoUpdates: true);
    }

    private async Task CheckForUpdatesAsync(bool showNoUpdates)
    {
        if (_checkingForUpdates || _pendingUpdate is not null) return;
        _checkingForUpdates = true;
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = Text("Verificando...", "Checking...", "Comprobando...");

        try
        {
            var source = new GithubSource(
                "https://github.com/Leinimer/Brisa-Windows",
                accessToken: null,
                prerelease: false);
            var manager = new UpdateManager(source);
            var pending = manager.UpdatePendingRestart;
            if (pending is not null)
            {
                _pendingUpdate = pending;
                UpdateButton.Content = Text("Reiniciar para atualizar", "Restart to update", "Reiniciar para actualizar");
                if (showNoUpdates)
                {
                    var restartPending = MessageBox.Show(
                        Text("Uma atualização já baixada está pronta. Reiniciar o Brisa agora?", 
                             "A downloaded update is ready. Restart Brisa now?",
                             "Hay una actualización descargada lista. ¿Reiniciar Brisa ahora?"),
                        "Brisa", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (restartPending == MessageBoxResult.Yes)
                        manager.ApplyUpdatesAndRestart(pending);
                }
                return;
            }

            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                if (showNoUpdates)
                    MessageBox.Show(
                        Text("Você já está usando a versão mais recente do Brisa.",
                             "You are already using the latest version of Brisa.",
                             "Ya estás usando la versión más reciente de Brisa."),
                        "Brisa", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            UpdateButton.Content = Text("Baixando atualização...", "Downloading update...", "Descargando actualización...");
            await manager.DownloadUpdatesAsync(update);
            _pendingUpdate = update.TargetFullRelease;
            UpdateButton.Content = Text("Reiniciar para atualizar", "Restart to update", "Reiniciar para actualizar");

            var version = update.TargetFullRelease.Version.ToString();
            var answer = MessageBox.Show(
                Text($"A versão {version} foi baixada e está pronta. Reiniciar o Brisa agora para aplicar? Se escolher Não, a atualização será aplicada na próxima abertura.",
                     $"Version {version} has been downloaded and is ready. Restart Brisa now to apply it? If you choose No, it will be applied the next time you open the app.",
                     $"La versión {version} se descargó y está lista. ¿Reiniciar Brisa ahora para aplicarla? Si eliges No, se aplicará la próxima vez que abras la aplicación."),
                Text("Atualização pronta", "Update ready", "Actualización lista"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
                manager.ApplyUpdatesAndRestart(_pendingUpdate);
        }
        catch (Exception ex)
        {
            // Execuções fora do instalador Velopack (por exemplo, F5 no Visual Studio)
            // não têm o metadado local necessário para aplicar atualizações.
            var notInstalled = ex.GetType().Name.Contains("NotInstalled", StringComparison.OrdinalIgnoreCase);
            if (showNoUpdates)
            {
                var message = notInstalled
                    ? Text("Esta instalação ainda não usa o atualizador automático. Instale uma vez o novo Brisa-Setup gerado pelo GitHub Actions.",
                           "This installation does not use the automatic updater yet. Install the new Brisa-Setup generated by GitHub Actions once.",
                           "Esta instalación todavía no usa el actualizador automático. Instala una vez el nuevo Brisa-Setup generado por GitHub Actions.")
                    : Text($"Não foi possível verificar/instalar atualizações. Confira sua conexão e tente novamente.\n\nDetalhes: {ex.Message}",
                           $"Could not check/install updates. Check your connection and try again.\n\nDetails: {ex.Message}",
                           $"No se pudieron comprobar/instalar actualizaciones. Comprueba tu conexión e inténtalo de nuevo.\n\nDetalles: {ex.Message}");
                MessageBox.Show(message, "Brisa", MessageBoxButton.OK,
                    notInstalled ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }
        finally
        {
            _checkingForUpdates = false;
            UpdateButton.IsEnabled = true;
            UpdateButton.Content = _pendingUpdate is null
                ? Text("Atualizar", "Update", "Actualizar")
                : Text("Reiniciar para atualizar", "Restart to update", "Reiniciar para actualizar");
        }
    }

    private void HandleNewWindow(WebView2 source, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) return;

        if (IsInternalHost(uri.Host)) source.CoreWebView2.Navigate(uri.ToString());
        else OpenExternal(uri);
    }

    private static void HandleNavigationStarting(CoreWebView2NavigationStartingEventArgs e)
    {
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
        {
            e.Cancel = true;
            return;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            e.Cancel = true;
            return;
        }

        if (!IsInternalHost(uri.Host))
        {
            e.Cancel = true;
            OpenExternal(uri);
        }
    }

    private static bool IsInternalHost(string host)
    {
        var allowed = new[]
        {
            "youtube.com", "google.com", "google.com.br", "gstatic.com",
            "googleusercontent.com", "youtube-nocookie.com", "ytimg.com",
            "googlevideo.com", "gg.google.com"
        };

        host = host.ToLowerInvariant();
        return allowed.Any(domain =>
            host == domain || host.EndsWith("." + domain, StringComparison.Ordinal));
    }

    private static void OpenExternal(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https" or "mailto")) return;

        try { Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true }); }
        catch { }
    }

    private void HandleWebMessage(WebView2 source, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!ReferenceEquals(source, _activeBrowser)) return;

        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            if (!json.RootElement.TryGetProperty("acao", out var actionElement)) return;

            switch (actionElement.GetString())
            {
                case "sairCinema":
                    ExitCinema();
                    break;
                case "telaCheia":
                    WindowState = WindowState == WindowState.Maximized
                        ? WindowState.Normal : WindowState.Maximized;
                    break;
            }
        }
        catch (JsonException) { }
    }

    private async Task ApplyPagePreferencesAsync(WebView2 view)
    {
        if (view.CoreWebView2 is null) return;
        var light = _settings.LightTheme ? "true" : "false";
        var showRecommendations = _settings.HideRecommendations ? "false" : "true";

        var values = new Dictionary<string, string>
        {
            ["aSeguir"] = Text("A seguir", "Up next", "A continuación"),
            ["sair"] = Text("Sair do modo cinema (Esc)", "Exit cinema mode (Esc)", "Salir del modo cine (Esc)"),
            ["voltar"] = Text("Voltar 10 segundos (←)", "Back 10 seconds (←)", "Atrás 10 segundos (←)"),
            ["tocar"] = Text("Tocar ou pausar (espaço)", "Play or pause (space)", "Reproducir o pausar (espacio)"),
            ["avancar"] = Text("Avançar 10 segundos (→)", "Forward 10 seconds (→)", "Adelante 10 segundos (→)")
        };

        try
        {
            await view.ExecuteScriptAsync($"window.telaTema && window.telaTema({light});");
            await view.ExecuteScriptAsync($"window.telaRecomendacoes && window.telaRecomendacoes({showRecommendations});");
            await view.ExecuteScriptAsync($"window.telaIdioma && window.telaIdioma({JsonSerializer.Serialize(values)});");
            view.ZoomFactor = _settings.Zoom;
        }
        catch { }
    }

    private async Task ApplyPageLayoutAsync(WebView2 view)
    {
        if (view.CoreWebView2 is null || BrowserHost.ActualWidth <= 0) return;

        var columns = Math.Clamp(
            (int)Math.Floor((BrowserHost.ActualWidth - 112 + 40) / 420),
            1, 6);
        var top = 0; // A barra Liquid Glass sobrepõe a página; o conteúdo passa por trás dela.
        var script = string.Format(
            CultureInfo.InvariantCulture,
            "document.documentElement.style.setProperty('--tela-colunas','{0}');" +
            "document.documentElement.style.setProperty('--tela-topo','{1}px');",
            columns, top);

        try { await view.ExecuteScriptAsync(script); }
        catch { }
    }

    private void ApplyPageLayoutToAll()
    {
        foreach (var view in _pages.Values) _ = ApplyPageLayoutAsync(view);
    }

    private async void Tab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        try { await SwitchSectionAsync(key); }
        catch (Exception ex)
        {
            MessageBox.Show($"Não foi possível abrir esta seção.\n\n{ex.Message}",
                "Brisa", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_activeBrowser?.CoreWebView2?.CanGoBack == true)
            _activeBrowser.CoreWebView2.GoBack();
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (_activeBrowser?.CoreWebView2?.CanGoForward == true)
            _activeBrowser.CoreWebView2.GoForward();
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => _activeBrowser?.CoreWebView2?.Reload();
    private void Search_Click(object sender, RoutedEventArgs e) => SearchYouTube();

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SearchYouTube();
    }

    private void SearchYouTube()
    {
        var query = SearchBox.Text.Trim();
        if (query.Length == 0 || _activeBrowser is null) return;
        _activeBrowser.CoreWebView2.Navigate(
            "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query));
    }

    private async void Cinema_Click(object sender, RoutedEventArgs e)
    {
        if (_activeBrowser?.Source is null ||
            !_activeBrowser.Source.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase) ||
            _activeBrowser.Source.AbsolutePath != "/watch")
        {
            MessageBox.Show("Abra um vídeo do YouTube antes de ativar o modo cinema.",
                "Brisa — modo cinema", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!_cinema)
        {
            try
            {
                var result = await _activeBrowser.ExecuteScriptAsync(
                    "window.telaCinema ? window.telaCinema(true) : false;");
                if (result == "true") EnterCinema();
                else MessageBox.Show("O modo cinema ainda não está disponível nesta página.",
                    "Brisa", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch { }
        }
        else
        {
            try { await _activeBrowser.ExecuteScriptAsync("window.telaCinema && window.telaCinema(false);"); }
            catch { }
            ExitCinema();
        }
    }

    private void EnterCinema()
    {
        if (_cinema) return;
        _previousStyle = WindowStyle;
        _previousState = WindowState;
        _previousBounds = RestoreBounds;
        _cinema = true;
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Maximized;
    }

    private void ExitCinema()
    {
        if (!_cinema) return;
        _cinema = false;
        WindowState = WindowState.Normal;
        WindowStyle = _previousStyle == WindowStyle.None
            ? WindowStyle.SingleBorderWindow : _previousStyle;

        if (_previousState == WindowState.Maximized)
            WindowState = WindowState.Maximized;
        else if (_previousBounds.Width > 0 && _previousBounds.Height > 0)
        {
            Left = _previousBounds.Left;
            Top = _previousBounds.Top;
            Width = _previousBounds.Width;
            Height = _previousBounds.Height;
        }

        if (_activeBrowser is not null)
            _ = _activeBrowser.ExecuteScriptAsync("window.telaCinema && window.telaCinema(false);");
    }

    private async void Theme_Click(object sender, RoutedEventArgs e)
    {
        _settings.LightTheme = !_settings.LightTheme;
        _settings.Save();
        ApplyThemeResources();

        foreach (var view in _pages.Values)
        {
            view.DefaultBackgroundColor = _settings.LightTheme
                ? System.Drawing.Color.FromArgb(255, 245, 245, 247)
                : System.Drawing.Color.FromArgb(255, 10, 10, 13);
            await ApplyPagePreferencesAsync(view);
        }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_settings) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        _settings = dialog.Result;
        _settings.Save();
        ApplyThemeResources();
        TranslateInterface();

        foreach (var view in _pages.Values)
        {
            view.ZoomFactor = _settings.Zoom;
            view.DefaultBackgroundColor = _settings.LightTheme
                ? System.Drawing.Color.FromArgb(255, 245, 245, 247)
                : System.Drawing.Color.FromArgb(255, 10, 10, 13);
            await ApplyPagePreferencesAsync(view);
        }

        await PreloadConfiguredSectionsAsync();
    }

    private void ApplyThemeResources()
    {
        var resources = Application.Current.Resources;
        resources["WindowBackground"] = Brush(_settings.LightTheme ? "#F5F5F7" : "#111216");
        resources["SurfaceBackground"] = Brush(_settings.LightTheme ? "#FFFFFF" : "#1B1C22");
        resources["DividerBrush"] = Brush(_settings.LightTheme ? "#E4E4E7" : "#30323A");
        resources["AccentBrush"] = Brush(_settings.LightTheme ? "#4777B8" : "#719DD6");
        resources["TextBrush"] = Brush(_settings.LightTheme ? "#202127" : "#F1F1F4");
        resources["ButtonBackground"] = Brush(_settings.LightTheme ? "#F0F1F3" : "#292B32");
        resources["ButtonHoverBackground"] = Brush(_settings.LightTheme ? "#E1E5EB" : "#373A44");
        ThemeButton.Content = _settings.LightTheme ? "☾" : "☼";
        BrowserHost.Background = Brush(_settings.LightTheme ? "#F5F5F7" : "#0A0A0D");
        UpdateTabHighlight();
    }

    private static SolidColorBrush Brush(string value) =>
        new((Color)ColorConverter.ConvertFromString(value));

    private void TranslateInterface()
    {
        SubscriptionsButton.Content = Text("Inscrições", "Subscriptions", "Suscripciones");
        WatchLaterButton.Content = Text("Assistir mais tarde", "Watch later", "Ver más tarde");
        RecommendationsButton.Content = Text("Indicações", "Recommended", "Recomendados");
        HistoryButton.Content = Text("Histórico", "History", "Historial");
        PlaylistsButton.Content = Text("Playlists", "Playlists", "Listas");
        ChannelsButton.Content = Text("Canais", "Channels", "Canales");
        MusicButton.Content = Text("Música", "Music", "Música");
        SearchButton.Content = Text("Buscar", "Search", "Buscar");
        SearchBox.ToolTip = Text("Buscar no YouTube", "Search YouTube", "Buscar en YouTube");
        CinemaButton.Content = Text("Cinema", "Cinema", "Cine");
        UpdateButton.Content = Text("Atualizar", "Update", "Actualizar");
        BackButton.ToolTip = Text("Voltar", "Back", "Atrás");
        ForwardButton.ToolTip = Text("Avançar", "Forward", "Adelante");
    }

    private string Text(string pt, string en, string es) => _settings.Language switch
    {
        "en" => en,
        "es" => es,
        _ => pt
    };

    private void UpdateTabHighlight()
    {
        var active = _activeSection switch
        {
            "subscriptions" => SubscriptionsButton,
            "watchlater" => WatchLaterButton,
            "recommendations" => RecommendationsButton,
            "history" => HistoryButton,
            "playlists" => PlaylistsButton,
            "channels" => ChannelsButton,
            "music" => MusicButton,
            _ => SubscriptionsButton
        };

        foreach (var button in new[]
        {
            SubscriptionsButton, WatchLaterButton, RecommendationsButton,
            HistoryButton, PlaylistsButton, ChannelsButton, MusicButton
        })
            button.Background = button == active
                ? Brush(_settings.LightTheme ? "#DCE8F7" : "#35475F")
                : Brush(_settings.LightTheme ? "#F0F1F3" : "#292B32");
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyPageLayoutToAll();

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                ChangeZoom(0.05);
                e.Handled = true;
            }
            else if (e.Key is Key.OemMinus or Key.Subtract)
            {
                ChangeZoom(-0.05);
                e.Handled = true;
            }
            else if (e.Key == Key.D0)
            {
                _settings.Zoom = 1.0;
                SaveZoom();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.F11)
        {
            if (_cinema) ExitCinema();
            else WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
            e.Handled = true;
        }
    }

    private void ChangeZoom(double delta)
    {
        _settings.Zoom = Math.Clamp(_settings.Zoom + delta, 0.8, 1.4);
        SaveZoom();
    }

    private void SaveZoom()
    {
        _settings.Save();
        foreach (var view in _pages.Values) view.ZoomFactor = _settings.Zoom;
    }
}
