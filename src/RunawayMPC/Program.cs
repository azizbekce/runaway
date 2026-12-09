using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RunawayMPC
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            string? debugLogPath = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--debug-log", StringComparison.OrdinalIgnoreCase))
                {
                    debugLogPath = args[i + 1];
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(debugLogPath));
        }
    }

    internal sealed class MainForm : Form
    {
        private const string VirtualHost = "runaway.local";
        private const string StartUrl = "https://runaway.local/mpc/runaway/index.html";
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_20 = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_19 = 19;

        private readonly WebView2 _webView;
        private readonly string? _debugLogPath;
        private bool _isFullScreen;
        private FormBorderStyle _prevBorderStyle;
        private FormWindowState _prevWindowState;
        private Rectangle _prevBounds;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public MainForm(string? debugLogPath)
        {
            _debugLogPath = debugLogPath;

            Text = "Runaway";
            BackColor = Color.FromArgb(10, 10, 10);
            ForeColor = Color.FromArgb(240, 240, 240);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1240, 800);
            MinimumSize = new Size(420, 320);
            KeyPreview = true;

            try
            {
                var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null)
                {
                    Icon = exeIcon;
                }
            }
            catch { }

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(10, 10, 10)
            };
            Controls.Add(_webView);

            Load += async (_, _) => await InitializeWebViewAsync();
            KeyDown += OnFormKeyDown;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkTitleBar(Handle);
        }

        private static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_20, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_19, ref useDark, sizeof(int));
                }
            }
            catch { }
        }

        private void LogDebug(string message)
        {
            if (string.IsNullOrEmpty(_debugLogPath)) return;
            try
            {
                File.AppendAllText(_debugLogPath!, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch { }
        }

        private static string ResolveWebRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string direct = Path.Combine(baseDir, "webapp");
            if (Directory.Exists(direct)) return direct;

            DirectoryInfo? dir = new DirectoryInfo(baseDir);
            for (int i = 0; i < 6 && dir != null; i++)
            {
                string candidate = Path.Combine(dir.FullName, "webapp");
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            return direct;
        }

        private void ShowDarkError(string message)
        {
            using var dlg = new Form
            {
                Text = "Runaway",
                BackColor = Color.FromArgb(14, 14, 18),
                ForeColor = Color.FromArgb(240, 240, 240),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(440, 180),
                Font = new Font("Segoe UI", 9.5f)
            };
            dlg.HandleCreated += (_, _) => ApplyDarkTitleBar(dlg.Handle);
            var lbl = new Label
            {
                Text = message,
                ForeColor = Color.FromArgb(220, 220, 226),
                Location = new Point(22, 22),
                Size = new Size(396, 92)
            };
            var btn = new Button
            {
                Text = "OK",
                BackColor = Color.FromArgb(245, 166, 35),
                ForeColor = Color.FromArgb(14, 14, 16),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Size = new Size(96, 34),
                Location = new Point(322, 128),
                DialogResult = DialogResult.OK
            };
            btn.FlatAppearance.BorderSize = 0;
            dlg.Controls.AddRange(new Control[] { lbl, btn });
            dlg.AcceptButton = btn;
            dlg.ShowDialog(this);
        }

        private async Task InitializeWebViewAsync()
        {
            string webRoot = ResolveWebRoot();
            if (!Directory.Exists(webRoot))
            {
                ShowDarkError($"Offline assets folder not found:\n{webRoot}\n\nPlease reinstall Runaway.");
                Close();
                return;
            }

            try
            {
                string userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Runaway",
                    "WebView2Data");
                Directory.CreateDirectory(userDataFolder);

                var envOptions = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, envOptions);
                await _webView.EnsureCoreWebView2Async(env);

                var core = _webView.CoreWebView2;

                // Force pure dark mode regardless of Windows system Light/Dark theme
                try
                {
                    core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
                }
                catch { }

                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = !string.IsNullOrEmpty(_debugLogPath);
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;

                core.SetVirtualHostNameToFolderMapping(
                    VirtualHost,
                    webRoot,
                    CoreWebView2HostResourceAccessKind.Allow);

                // Always camera-free: explicitly deny camera/mic requests
                core.PermissionRequested += (_, args) =>
                {
                    if (args.PermissionKind == CoreWebView2PermissionKind.Camera ||
                        args.PermissionKind == CoreWebView2PermissionKind.Microphone)
                    {
                        args.State = CoreWebView2PermissionState.Deny;
                    }
                };

                core.NavigationStarting += (_, args) =>
                {
                    if (Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? uri))
                    {
                        bool isAppHost = string.Equals(uri.Host, VirtualHost, StringComparison.OrdinalIgnoreCase);
                        if (isAppHost)
                        {
                            if (!uri.AbsolutePath.StartsWith("/mpc/runaway", StringComparison.OrdinalIgnoreCase))
                            {
                                args.Cancel = true;
                            }
                        }
                        else if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                        {
                            args.Cancel = true;
                            TryOpenExternalUrl(args.Uri);
                        }
                    }
                };

                core.NewWindowRequested += (_, args) =>
                {
                    args.Handled = true;
                };

                core.ContainsFullScreenElementChanged += (_, _) =>
                {
                    SetFullScreen(core.ContainsFullScreenElement);
                };

                _webView.KeyDown += OnFormKeyDown;
                core.WebMessageReceived += (_, args) =>
                {
                    string msg = args.TryGetWebMessageAsString();
                    if (msg == "toggle-fullscreen")
                    {
                        SetFullScreen(!_isFullScreen);
                    }
                    else if (msg.StartsWith("debug:"))
                    {
                        LogDebug(msg);
                    }
                };

                await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                    window.addEventListener('keydown', (e) => {
                        if (e.key === 'F11') {
                            e.preventDefault();
                            window.chrome?.webview?.postMessage('toggle-fullscreen');
                        }
                    });
                ");

                if (!string.IsNullOrEmpty(_debugLogPath))
                {
                    core.WebResourceResponseReceived += (_, args) =>
                    {
                        int status = args.Response?.StatusCode ?? 0;
                        LogDebug($"HTTP {status} {args.Request.Uri}");
                    };
                    core.NavigationCompleted += async (_, args) =>
                    {
                        LogDebug($"NavigationCompleted: IsSuccess={args.IsSuccess}, Status={args.WebErrorStatus}");
                        await Task.Delay(2500);
                        string probe = await core.ExecuteScriptAsync(@"
                            JSON.stringify({
                                title: document.title,
                                hasMPC: !!document.querySelector('.mpc-container'),
                                hasBallerinas: !!document.querySelector('.ballerinas-container'),
                                hasCornerLogo: !!document.querySelector('.azizbekce-corner-logo img'),
                                hasCameraLayer: !!document.querySelector('.camera-layer'),
                                scaleTransform: document.querySelector('.mpc-scale-box')?.style.transform || '',
                                akaiText: document.querySelector('.akai-logo')?.textContent || '',
                                lcdText: document.querySelector('.lcd-azizbekce-name')?.textContent || ''
                            })
                        ");
                        LogDebug($"DOM_PROBE: {probe}");
                    };
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                        window.addEventListener('error', (e) => {
                            window.chrome?.webview?.postMessage('debug:JS_ERROR ' + (e.message || '') + ' @ ' + (e.filename || ''));
                        });
                        window.addEventListener('unhandledrejection', (e) => {
                            window.chrome?.webview?.postMessage('debug:PROMISE_ERROR ' + String(e.reason));
                        });
                    ");
                }

                core.Navigate(StartUrl);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                ShowDarkError("Microsoft Edge WebView2 Runtime is required to run Runaway.\nIt is built into Windows 11 and can be installed on Windows 10 from Microsoft.");
                Close();
            }
            catch (Exception ex)
            {
                LogDebug($"INIT_ERROR: {ex}");
                ShowDarkError($"Failed to start Runaway:\n{ex.Message}");
                Close();
            }
        }

        private static void TryOpenExternalUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }

        private void OnFormKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F11)
            {
                e.Handled = true;
                SetFullScreen(!_isFullScreen);
            }
        }

        private void SetFullScreen(bool enable)
        {
            if (_isFullScreen == enable) return;
            _isFullScreen = enable;

            if (enable)
            {
                _prevBorderStyle = FormBorderStyle;
                _prevWindowState = WindowState;
                _prevBounds = Bounds;

                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                FormBorderStyle = _prevBorderStyle;
                Bounds = _prevBounds;
                WindowState = _prevWindowState;
            }
        }
    }
}
