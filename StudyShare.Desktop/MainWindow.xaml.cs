using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace StudyShare.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(2)
    };

    private readonly string _backendUrl;
    private Process? _backendProcess;

    public MainWindow()
    {
        InitializeComponent();
        _backendUrl = $"http://127.0.0.1:{GetFreePort()}";

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            StartBackend();
            await WaitForBackendAsync();

            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.WebMessageReceived += Browser_WebMessageReceived;
            Browser.Source = new Uri(_backendUrl);

            LoadingOverlay.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            LoadingText.Text = $"Không thể khởi động ứng dụng: {ex.Message}";
        }
    }

    private void StartBackend()
    {
        var webProjectDirectory = FindWebProjectDirectory();

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = webProjectDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--no-launch-profile");
        startInfo.Environment["ASPNETCORE_URLS"] = _backendUrl;
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";

        _backendProcess = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Không thể chạy dotnet backend.");

        _backendProcess.BeginOutputReadLine();
        _backendProcess.BeginErrorReadLine();
    }

    private static string FindWebProjectDirectory()
    {
        var probe = new DirectoryInfo(AppContext.BaseDirectory);

        while (probe != null)
        {
            if (File.Exists(Path.Combine(probe.FullName, "PBL3demo.csproj")))
            {
                return probe.FullName;
            }

            probe = probe.Parent;
        }

        throw new DirectoryNotFoundException("Không tìm thấy PBL3demo.csproj để chạy backend.");
    }

    private async Task WaitForBackendAsync()
    {
        var loginUrl = $"{_backendUrl}/Account/Login";

        for (var attempt = 0; attempt < 90; attempt++)
        {
            if (_backendProcess?.HasExited == true)
            {
                throw new InvalidOperationException("Backend đã dừng trong lúc khởi động.");
            }

            try
            {
                using var response = await _httpClient.GetAsync(loginUrl);
                if ((int)response.StatusCode < 500)
                {
                    return;
                }
            }
            catch
            {
                // The ASP.NET process is still booting.
            }

            await Task.Delay(1000);
        }

        throw new TimeoutException("Backend khởi động quá lâu.");
    }

    private void Browser_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        if (!message.RootElement.TryGetProperty("type", out var typeElement) ||
            typeElement.GetString() != "window-control" ||
            !message.RootElement.TryGetProperty("action", out var actionElement))
        {
            return;
        }

        switch (actionElement.GetString())
        {
            case "minimize":
                WindowState = WindowState.Minimized;
                break;
            case "maximize":
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                break;
            case "close":
                Close();
                break;
            case "drag":
                if (Mouse.LeftButton == MouseButtonState.Pressed)
                {
                    DragMove();
                }
                break;
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _httpClient.Dispose();

        if (_backendProcess is { HasExited: false })
        {
            _backendProcess.Kill(entireProcessTree: true);
        }

        _backendProcess?.Dispose();
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
