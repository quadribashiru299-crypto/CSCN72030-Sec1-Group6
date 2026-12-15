using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SmartShop.Desktop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var instance = new Mutex(true, @"Local\SmartShopGroup6Desktop", out bool first);
        if (!first)
        {
            MessageBox.Show("SmartShop is already running. Check your taskbar.", "SmartShop");
            return;
        }
        ApplicationConfiguration.Initialize();
        using var window = new ShopWindow();
        Application.Run(window);
    }
}

internal sealed class ShopWindow : Form
{
    readonly Process server = new();
    readonly WebView2 browser = new() { Dock = DockStyle.Fill, Visible = false };
    readonly Label loading = new() { Dock = DockStyle.Fill, Text = "Starting SmartShop…",
        TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Teal };
    readonly TaskCompletionSource<Uri> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    bool started, closing;
    string lastError = "";

    public ShopWindow()
    {
        Text = "SmartShop";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(800, 560);
        BackColor = Color.White;
        Controls.Add(browser);
        Controls.Add(loading);
        Shown += OpenShop;
        FormClosing += (_, _) => StopServer();
    }

    async void OpenShop(object? sender, EventArgs args)
    {
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "SmartShop.Web");
            var info = new ProcessStartInfo(Path.Combine(folder, "SmartShop.Web.exe"),
                "--urls http://127.0.0.1:0")
            {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
            info.Environment["Logging__Console__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
            info.Environment["Logging__Console__FormatterName"] = "simple";
            server.StartInfo = info;
            server.OutputDataReceived += (_, e) =>
            {
                var match = Regex.Match(e.Data ?? "", @"Now listening on:\s*(http://127\.0\.0\.1:\d+)");
                if (match.Success) ready.TrySetResult(new Uri(match.Groups[1].Value));
            };
            server.ErrorDataReceived += (_, e) => { if (e.Data != null) lastError = e.Data; };
            server.EnableRaisingEvents = true;
            server.Exited += (_, _) =>
            {
                if (closing) return;
                if (ready.TrySetException(new Exception("Server stopped. " + lastError))) return;
                if (IsHandleCreated) BeginInvoke((Action)(() => Fail("The local server stopped. Please reopen SmartShop.")));
            };
            started = server.Start();
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
            var origin = await ready.Task.WaitAsync(TimeSpan.FromSeconds(35));
            if (closing) return;
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SmartShopGroup6", "Browser");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            if (closing) return;
            await browser.EnsureCoreWebView2Async(env);
            if (closing) return;
            var web = browser.CoreWebView2;
            web.NavigationStarting += (_, e) =>
            {
                e.Cancel = !Uri.TryCreate(e.Uri, UriKind.Absolute, out var target)
                    || target.Scheme != origin.Scheme || target.Authority != origin.Authority;
            };
            web.NewWindowRequested += (_, e) => e.Handled = true;
            browser.Visible = true;
            loading.Visible = false;
            web.Navigate(new Uri(origin, "/login.html").AbsoluteUri);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Fail("Install Microsoft Edge WebView2 Runtime, then reopen SmartShop. See README.txt.");
        }
        catch (Exception ex) { Fail(ex.Message); }
    }

    void Fail(string message)
    {
        if (closing) return;
        MessageBox.Show(this, message, "SmartShop", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Close();
    }

    void StopServer()
    {
        closing = true;
        if (started && !server.HasExited)
        {
            try { server.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        }
        server.Dispose();
    }
}
