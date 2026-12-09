using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RunawayMPC.Installer
{
    internal static class Program
    {
        internal const string AppName = "Runaway";
        internal const string DisplayAppName = "Runaway";
        internal const string AppVersion = "1.2.3";
        internal const string Publisher = "azizbekce";
        internal const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Runaway";
        internal const string PayloadResourceName = "RunawayMPC.payload.zip";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        internal static string DefaultInstallDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Runaway");

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            bool silent = args.Any(a =>
                string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase));

            string installDir = DefaultInstallDir;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--dir", StringComparison.OrdinalIgnoreCase))
                {
                    installDir = args[i + 1];
                }
            }

            if (silent)
            {
                InstallerEngine.Install(installDir, createDesktopShortcut: true, createStartMenuShortcut: true, progress: null);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm(installDir));
        }
    }

    internal static class InstallerEngine
    {
        public static void Install(
            string installDir,
            bool createDesktopShortcut,
            bool createStartMenuShortcut,
            Action<int, string>? progress)
        {
            installDir = Path.GetFullPath(installDir.Trim());
            progress?.Invoke(2, "Closing any running Runaway instances...");

            foreach (var procName in new[] { "Runaway", "RunawayMPC" })
            foreach (var proc in Process.GetProcessesByName(procName))
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.CloseMainWindow();
                        if (!proc.WaitForExit(2000))
                        {
                            proc.Kill();
                            proc.WaitForExit(2000);
                        }
                    }
                }
                catch { }
                finally { proc.Dispose(); }
            }
            Thread.Sleep(300);

            Directory.CreateDirectory(installDir);

            // Clean stale webapp folder if upgrading from an older version (removes old camera/mediapipe files)
            string existingWebapp = Path.Combine(installDir, "webapp");
            if (Directory.Exists(existingWebapp))
            {
                try { Directory.Delete(existingWebapp, true); } catch { }
            }

            using Stream? payloadStream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(Program.PayloadResourceName);
            if (payloadStream == null)
            {
                throw new InvalidOperationException("Embedded installation payload not found.");
            }

            long totalExtractedBytes = 0;
            using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read))
            {
                var entries = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                int total = Math.Max(1, entries.Count);
                int index = 0;

                string fullInstallRoot = installDir.EndsWith(Path.DirectorySeparatorChar.ToString())
                    ? installDir
                    : installDir + Path.DirectorySeparatorChar;

                foreach (var entry in entries)
                {
                    index++;
                    string relativePath = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string destPath = Path.GetFullPath(Path.Combine(installDir, relativePath));

                    if (!destPath.StartsWith(fullInstallRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Unsafe archive entry path: {entry.FullName}");
                    }

                    string? parentDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parentDir))
                    {
                        Directory.CreateDirectory(parentDir!);
                    }

                    using (var src = entry.Open())
                    using (var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        src.CopyTo(dst);
                    }

                    totalExtractedBytes += entry.Length;
                    int pct = 5 + (int)(85.0 * index / total);
                    progress?.Invoke(pct, $"Installing Runaway ({index}/{total})...");
                }
            }

            string exePath = Path.Combine(installDir, "Runaway.exe");
            string uninstallPath = Path.Combine(installDir, "Uninstall.exe");

            if (createDesktopShortcut)
            {
                progress?.Invoke(92, "Creating Desktop shortcut...");
                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    $"{Program.AppName}.lnk");
                CreateShortcut(desktopLnk, exePath, installDir, "Runaway by azizbekce (Offline)", exePath);
            }

            if (createStartMenuShortcut)
            {
                progress?.Invoke(95, "Creating Start Menu shortcuts...");
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Program.AppName);
                Directory.CreateDirectory(startMenuDir);

                CreateShortcut(
                    Path.Combine(startMenuDir, $"{Program.AppName}.lnk"),
                    exePath,
                    installDir,
                    "Runaway by azizbekce (Offline)",
                    exePath);

                CreateShortcut(
                    Path.Combine(startMenuDir, $"Uninstall {Program.AppName}.lnk"),
                    uninstallPath,
                    installDir,
                    $"Uninstall {Program.AppName}",
                    uninstallPath);
            }

            progress?.Invoke(98, "Registering in Windows Installed Apps...");
            RegisterUninstaller(installDir, exePath, uninstallPath, (int)Math.Max(1, totalExtractedBytes / 1024));

            progress?.Invoke(100, "Installation complete!");
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description, string iconPath)
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell == null) return;

            try
            {
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                shortcut.TargetPath = targetPath;
                shortcut.WorkingDirectory = workingDir;
                shortcut.Description = description;
                shortcut.IconLocation = $"{iconPath},0";
                shortcut.Save();
                Marshal.FinalReleaseComObject(shortcut);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void RegisterUninstaller(string installDir, string exePath, string uninstallPath, int estimatedSizeKb)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Program.UninstallRegPath);
            if (key == null) return;

            key.SetValue("DisplayName", Program.DisplayAppName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", Program.AppVersion, RegistryValueKind.String);
            key.SetValue("Publisher", Program.Publisher, RegistryValueKind.String);
            key.SetValue("DisplayIcon", $"{exePath},0", RegistryValueKind.String);
            key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
            key.SetValue("UninstallString", $"\"{uninstallPath}\"", RegistryValueKind.String);
            key.SetValue("QuietUninstallString", $"\"{uninstallPath}\" --silent", RegistryValueKind.String);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
            key.SetValue("EstimatedSize", estimatedSizeKb, RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    internal static class DarkTheme
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
                }
            }
            catch { }
        }

        public static void ShowDarkAlert(IWin32Window? owner, string title, string message, bool isError = false)
        {
            using var dlg = new Form
            {
                Text = title,
                BackColor = Color.FromArgb(14, 14, 18),
                ForeColor = Color.FromArgb(240, 240, 244),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(430, 174),
                Font = new Font("Segoe UI", 9.5f)
            };
            dlg.HandleCreated += (_, _) => ApplyDarkTitleBar(dlg.Handle);

            var lbl = new Label
            {
                Text = message,
                ForeColor = isError ? Color.FromArgb(245, 115, 115) : Color.FromArgb(220, 220, 228),
                Location = new Point(22, 22),
                Size = new Size(386, 86)
            };
            var btn = new DarkButton
            {
                Text = "OK",
                PrimaryColor = isError ? Color.FromArgb(214, 62, 62) : Color.FromArgb(245, 166, 35),
                PrimaryTextColor = isError ? Color.White : Color.FromArgb(14, 14, 16),
                Size = new Size(96, 34),
                Location = new Point(312, 122),
                DialogResult = DialogResult.OK
            };
            dlg.Controls.AddRange(new Control[] { lbl, btn });
            dlg.AcceptButton = btn;
            dlg.ShowDialog(owner);
        }

        public static GraphicsPath CreateRoundedRect(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = Math.Max(2, rad * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal sealed class DarkProgressBar : Control
    {
        private int _value;
        public int Value
        {
            get => _value;
            set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        public DarkProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 12;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Color.FromArgb(12, 12, 16));

            var trackRect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var trackPath = DarkTheme.CreateRoundedRect(trackRect, Height / 2))
            using (var trackBrush = new SolidBrush(Color.FromArgb(28, 28, 36)))
            using (var trackPen = new Pen(Color.FromArgb(48, 48, 60), 1f))
            {
                g.FillPath(trackBrush, trackPath);
                g.DrawPath(trackPen, trackPath);
            }

            if (_value > 0)
            {
                int fillW = Math.Max(Height, (int)Math.Round((Width - 2) * (_value / 100.0)));
                var fillRect = new Rectangle(1, 1, Math.Min(Width - 2, fillW), Height - 2);
                using var fillPath = DarkTheme.CreateRoundedRect(fillRect, (Height - 2) / 2);
                using var fillBrush = new LinearGradientBrush(
                    new Point(0, 0),
                    new Point(Width, 0),
                    Color.FromArgb(245, 166, 35),
                    Color.FromArgb(231, 90, 60));
                g.FillPath(fillBrush, fillPath);
            }
        }
    }

    internal sealed class DarkButton : Control, IButtonControl
    {
        private bool _hover;
        private bool _down;

        public Color PrimaryColor { get; set; } = Color.FromArgb(34, 34, 42);
        public Color PrimaryTextColor { get; set; } = Color.White;
        public Color BorderColor { get; set; } = Color.FromArgb(62, 62, 74);
        public DialogResult DialogResult { get; set; } = DialogResult.None;

        public void NotifyDefault(bool value) { }
        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
                if (DialogResult != DialogResult.None)
                {
                    var f = FindForm();
                    if (f != null) f.DialogResult = DialogResult;
                }
            }
        }

        public DarkButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_down)
            {
                _down = false;
                Invalidate();
                if (ClientRectangle.Contains(e.Location) && DialogResult != DialogResult.None)
                {
                    var f = FindForm();
                    if (f != null) f.DialogResult = DialogResult;
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Color.FromArgb(12, 12, 16));

            Color fill = !Enabled
                ? Color.FromArgb(26, 26, 32)
                : _down ? ControlPaint.Dark(PrimaryColor, 0.08f)
                : _hover ? ControlPaint.Light(PrimaryColor, 0.08f)
                : PrimaryColor;

            Color textCol = !Enabled ? Color.FromArgb(100, 100, 112) : PrimaryTextColor;

            using var path = DarkTheme.CreateRoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 6);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);

            if (PrimaryColor.R < 80 && PrimaryColor.G < 80 && PrimaryColor.B < 80)
            {
                using var pen = new Pen(!Enabled ? Color.FromArgb(40, 40, 48) : BorderColor, 1f);
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class DarkCheckBox : Control
    {
        private bool _checked = true;
        private bool _hover;

        public bool Checked
        {
            get => _checked;
            set { _checked = value; Invalidate(); }
        }

        public DarkCheckBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5f);
            Height = 24;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { if (Enabled) { _checked = !_checked; Invalidate(); } base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Color.FromArgb(12, 12, 16));

            var box = new Rectangle(1, (Height - 16) / 2, 16, 16);
            Color fill = _checked
                ? (Enabled ? Color.FromArgb(245, 166, 35) : Color.FromArgb(110, 82, 34))
                : Color.FromArgb(26, 26, 32);
            Color border = _checked
                ? fill
                : (_hover ? Color.FromArgb(130, 130, 145) : Color.FromArgb(72, 72, 86));

            using (var b = new SolidBrush(fill)) g.FillRectangle(b, box);
            using (var p = new Pen(border, 1.2f)) g.DrawRectangle(p, box);

            if (_checked)
            {
                using var checkPen = new Pen(Color.FromArgb(12, 12, 16), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(checkPen, new[]
                {
                    new Point(box.X + 3, box.Y + 8),
                    new Point(box.X + 7, box.Y + 12),
                    new Point(box.X + 13, box.Y + 4)
                });
            }

            Color textCol = Enabled ? Color.FromArgb(222, 222, 230) : Color.FromArgb(115, 115, 126);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(24, 0, Width - 24, Height), textCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly TextBox _txtPath;
        private readonly DarkButton _btnBrowse;
        private readonly DarkCheckBox _chkDesktop;
        private readonly DarkCheckBox _chkStartMenu;
        private readonly DarkCheckBox _chkLaunch;
        private readonly DarkProgressBar _progressBar;
        private readonly Label _lblStatus;
        private readonly DarkButton _btnInstall;
        private readonly DarkButton _btnCancel;
        private Image? _logoImg;
        private bool _installing;
        private bool _installed;

        public SetupForm(string initialDir)
        {
            Text = "Runaway — Setup";
            BackColor = Color.FromArgb(12, 12, 16);
            ForeColor = Color.FromArgb(240, 240, 244);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(530, 372);
            Font = new Font("Segoe UI", 9.5f);

            try
            {
                var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) Icon = exeIcon;
            }
            catch { }

            try
            {
                using Stream? logoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RunawayMPC.logo.png");
                if (logoStream != null) _logoImg = Image.FromStream(logoStream);
            }
            catch { }

            if (_logoImg != null)
            {
                var pic = new PictureBox
                {
                    Image = _logoImg,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.Transparent,
                    Location = new Point(406, 22),
                    Size = new Size(94, 34)
                };
                Controls.Add(pic);
            }

            var lblTitle = new Label
            {
                Text = "RUNAWAY",
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(26, 20),
                AutoSize = true
            };

            var lblBrand = new Label
            {
                Text = "by azizbekce  •  v1.2.3 Offline Dark Edition",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(245, 166, 35),
                Location = new Point(28, 56),
                AutoSize = true
            };

            var lblSubtitle = new Label
            {
                Text = "Includes all offline Runaway samples, responsive MPC UI, and pure dark desktop mode.",
                ForeColor = Color.FromArgb(165, 165, 178),
                Location = new Point(28, 80),
                Size = new Size(472, 24)
            };

            var lblDir = new Label
            {
                Text = "Install location:",
                ForeColor = Color.FromArgb(215, 215, 224),
                Location = new Point(28, 118),
                AutoSize = true
            };

            // Pure dark bordered container around TextBox so ReadOnly stays dark in Light Mode too
            var pathBorder = new Panel
            {
                BackColor = Color.FromArgb(52, 52, 64),
                Location = new Point(28, 142),
                Size = new Size(380, 28),
                Padding = new Padding(1)
            };
            var pathInner = new Panel
            {
                BackColor = Color.FromArgb(22, 22, 28),
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 2)
            };
            _txtPath = new TextBox
            {
                Text = initialDir,
                BackColor = Color.FromArgb(22, 22, 28),
                ForeColor = Color.FromArgb(240, 240, 245),
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill
            };
            pathInner.Controls.Add(_txtPath);
            pathBorder.Controls.Add(pathInner);

            _btnBrowse = new DarkButton
            {
                Text = "Browse...",
                PrimaryColor = Color.FromArgb(34, 34, 42),
                PrimaryTextColor = Color.FromArgb(232, 232, 240),
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Location = new Point(416, 142),
                Size = new Size(86, 28)
            };
            _btnBrowse.Click += OnBrowseClick;

            _chkDesktop = new DarkCheckBox
            {
                Text = "Create Desktop shortcut",
                Checked = true,
                Location = new Point(28, 184),
                Size = new Size(440, 24)
            };

            _chkStartMenu = new DarkCheckBox
            {
                Text = "Create Start Menu shortcuts (App + Uninstaller)",
                Checked = true,
                Location = new Point(28, 212),
                Size = new Size(440, 24)
            };

            _chkLaunch = new DarkCheckBox
            {
                Text = "Launch Runaway after installation",
                Checked = true,
                Location = new Point(28, 240),
                Size = new Size(440, 24)
            };

            _lblStatus = new Label
            {
                Text = "Ready to install. You can uninstall anytime from Windows Installed Apps.",
                ForeColor = Color.FromArgb(165, 165, 178),
                Location = new Point(28, 276),
                Size = new Size(474, 20)
            };

            _progressBar = new DarkProgressBar
            {
                Location = new Point(28, 300),
                Size = new Size(474, 12),
                Value = 0
            };

            _btnInstall = new DarkButton
            {
                Text = "Install",
                PrimaryColor = Color.FromArgb(245, 166, 35),
                PrimaryTextColor = Color.FromArgb(14, 14, 16),
                Size = new Size(128, 36),
                Location = new Point(264, 322)
            };
            _btnInstall.Click += OnInstallClick;

            _btnCancel = new DarkButton
            {
                Text = "Cancel",
                PrimaryColor = Color.FromArgb(34, 34, 42),
                PrimaryTextColor = Color.FromArgb(230, 230, 236),
                Size = new Size(102, 36),
                Location = new Point(400, 322)
            };
            _btnCancel.Click += (_, _) =>
            {
                if (!_installing) Close();
            };

            Controls.AddRange(new Control[]
            {
                lblTitle, lblBrand, lblSubtitle, lblDir, pathBorder, _btnBrowse,
                _chkDesktop, _chkStartMenu, _chkLaunch,
                _lblStatus, _progressBar, _btnInstall, _btnCancel
            });

            FormClosing += (_, e) =>
            {
                if (_installing) e.Cancel = true;
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _logoImg?.Dispose();
            base.Dispose(disposing);
        }

        private void OnBrowseClick(object? sender, EventArgs e)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Select installation folder for Runaway",
                SelectedPath = Directory.Exists(_txtPath.Text) ? _txtPath.Text : Program.DefaultInstallDir
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                string chosen = dlg.SelectedPath;
                if (!chosen.EndsWith("Runaway", StringComparison.OrdinalIgnoreCase))
                {
                    chosen = Path.Combine(chosen, "Runaway");
                }
                _txtPath.Text = chosen;
            }
        }

        private async void OnInstallClick(object? sender, EventArgs e)
        {
            if (_installed)
            {
                string exePath = Path.Combine(_txtPath.Text.Trim(), "Runaway.exe");
                if (_chkLaunch.Checked && File.Exists(exePath))
                {
                    try { Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true }); } catch { }
                }
                Close();
                return;
            }

            string targetDir = _txtPath.Text.Trim();
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                DarkTheme.ShowDarkAlert(this, "Runaway Setup", "Please enter a valid installation folder.", isError: true);
                return;
            }

            _installing = true;
            _txtPath.ReadOnly = true;
            _btnBrowse.Enabled = false;
            _chkDesktop.Enabled = false;
            _chkStartMenu.Enabled = false;
            _btnInstall.Enabled = false;
            _btnCancel.Enabled = false;

            bool desktop = _chkDesktop.Checked;
            bool startMenu = _chkStartMenu.Checked;

            try
            {
                await Task.Run(() =>
                {
                    InstallerEngine.Install(targetDir, desktop, startMenu, (pct, msg) =>
                    {
                        if (IsHandleCreated)
                        {
                            BeginInvoke((Action)(() =>
                            {
                                _progressBar.Value = Math.Max(0, Math.Min(100, pct));
                                _lblStatus.Text = msg;
                            }));
                        }
                    });
                });

                _installed = true;
                _installing = false;
                _lblStatus.ForeColor = Color.FromArgb(100, 224, 130);
                _lblStatus.Text = "Runaway has been installed successfully!";
                _btnInstall.Text = "Finish";
                _btnInstall.Enabled = true;
                _btnCancel.Visible = false;
            }
            catch (Exception ex)
            {
                _installing = false;
                _txtPath.ReadOnly = false;
                _btnBrowse.Enabled = true;
                _chkDesktop.Enabled = true;
                _chkStartMenu.Enabled = true;
                _btnInstall.Enabled = true;
                _btnCancel.Enabled = true;
                _lblStatus.ForeColor = Color.FromArgb(245, 100, 100);
                _lblStatus.Text = "Installation failed.";
                DarkTheme.ShowDarkAlert(this, "Runaway Setup", $"Installation failed:\n{ex.Message}", isError: true);
            }
        }
    }
}
