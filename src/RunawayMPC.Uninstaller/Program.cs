using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RunawayMPC.Uninstaller
{
    internal static class Program
    {
        private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Runaway";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            bool silent = args.Any(a =>
                string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase));

            if (silent)
            {
                PerformUninstall(removeCache: true, out _);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new UninstallForm());
        }

        internal static string GetInstallDir()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(UninstallRegPath);
                if (key?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
                {
                    return loc.TrimEnd('\\', '/');
                }
            }
            catch { }

            return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
        }

        internal static bool PerformUninstall(bool removeCache, out string? error)
        {
            error = null;
            try
            {
                string installDir = GetInstallDir();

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

                Thread.Sleep(500);

                // Remove Desktop shortcuts
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                foreach (string name in new[] { "Runaway.lnk", "Runaway MPC.lnk", "Runaway MPC - azizbekce.lnk" })
                {
                    try
                    {
                        string lnk = Path.Combine(desktopDir, name);
                        if (File.Exists(lnk)) File.Delete(lnk);
                    }
                    catch { }
                }

                // Remove Start Menu folder
                foreach (string folder in new[] { "Runaway", "Runaway MPC" })
                try
                {
                    string startMenuDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        folder);
                    if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);
                }
                catch { }

                // Remove Uninstall registry key
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, throwOnMissingSubKey: false);
                }
                catch { }

                string cacheDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Runaway",
                    "WebView2Data");
                if (removeCache && Directory.Exists(cacheDir))
                {
                    TryDeleteDirectory(cacheDir);
                }

                string currentExe = Path.GetFullPath(Application.ExecutablePath);
                if (Directory.Exists(installDir))
                {
                    foreach (string subDir in Directory.GetDirectories(installDir))
                    {
                        if (!removeCache && string.Equals(Path.GetFullPath(subDir), Path.GetFullPath(cacheDir), StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        TryDeleteDirectory(subDir);
                    }

                    foreach (string file in Directory.GetFiles(installDir))
                    {
                        if (string.Equals(Path.GetFullPath(file), currentExe, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        try { File.Delete(file); } catch { }
                    }

                    ScheduleSelfCleanup(currentExe, installDir, removeCache);
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    if (!Directory.Exists(path)) return;
                    Directory.Delete(path, true);
                    return;
                }
                catch
                {
                    Thread.Sleep(400);
                }
            }
        }

        private static void ScheduleSelfCleanup(string exePath, string installDir, bool removeDir)
        {
            try
            {
                string escapedExe = exePath.Replace("\"", "\"\"");
                string escapedDir = installDir.Replace("\"", "\"\"");
                string cmdArgs = removeDir
                    ? $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{escapedExe}\" & rmdir /s /q \"{escapedDir}\""
                    : $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{escapedExe}\" & rmdir \"{escapedDir}\" 2>nul";

                var psi = new ProcessStartInfo("cmd.exe", cmdArgs)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath()
                };
                Process.Start(psi);
            }
            catch { }
        }
    }

    internal static class DarkUiHelper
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
                ClientSize = new Size(420, 168),
                Font = new Font("Segoe UI", 9.5f)
            };
            dlg.HandleCreated += (_, _) => ApplyDarkTitleBar(dlg.Handle);

            var lbl = new Label
            {
                Text = message,
                ForeColor = isError ? Color.FromArgb(245, 115, 115) : Color.FromArgb(220, 220, 228),
                Location = new Point(22, 22),
                Size = new Size(376, 80)
            };
            var btn = new DarkButton
            {
                Text = "OK",
                PrimaryColor = isError ? Color.FromArgb(214, 62, 62) : Color.FromArgb(245, 166, 35),
                PrimaryTextColor = isError ? Color.White : Color.FromArgb(14, 14, 16),
                Size = new Size(96, 34),
                Location = new Point(302, 116),
                DialogResult = DialogResult.OK
            };
            dlg.Controls.AddRange(new Control[] { lbl, btn });
            dlg.AcceptButton = btn;
            dlg.ShowDialog(owner);
        }
    }

    internal sealed class DarkButton : Control, IButtonControl
    {
        private bool _hover;
        private bool _down;

        public Color PrimaryColor { get; set; } = Color.FromArgb(36, 36, 44);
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
            g.Clear(Parent?.BackColor ?? Color.FromArgb(14, 14, 18));

            Color fill = !Enabled
                ? Color.FromArgb(26, 26, 32)
                : _down ? ControlPaint.Dark(PrimaryColor, 0.08f)
                : _hover ? ControlPaint.Light(PrimaryColor, 0.08f)
                : PrimaryColor;

            Color textCol = !Enabled ? Color.FromArgb(100, 100, 112) : PrimaryTextColor;

            using var path = CreateRoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 6);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);

            if (PrimaryColor.R < 80 && PrimaryColor.G < 80 && PrimaryColor.B < 80)
            {
                using var pen = new Pen(!Enabled ? Color.FromArgb(40, 40, 48) : BorderColor, 1f);
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static GraphicsPath CreateRoundedRect(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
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
            g.Clear(Parent?.BackColor ?? Color.FromArgb(14, 14, 18));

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
                using var checkPen = new Pen(Color.FromArgb(14, 14, 16), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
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

    internal sealed class UninstallForm : Form
    {
        private readonly DarkCheckBox _chkRemoveCache;
        private readonly DarkButton _btnUninstall;
        private readonly DarkButton _btnCancel;
        private readonly Label _lblStatus;
        private Image? _logoImg;

        public UninstallForm()
        {
            Text = "Uninstall Runaway";
            BackColor = Color.FromArgb(12, 12, 16);
            ForeColor = Color.FromArgb(240, 240, 244);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(470, 250);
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
                    Location = new Point(372, 20),
                    Size = new Size(72, 28)
                };
                Controls.Add(pic);
            }

            var lblTitle = new Label
            {
                Text = "Uninstall Runaway",
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(24, 20),
                AutoSize = true
            };

            string installDir = Program.GetInstallDir();
            var lblDesc = new Label
            {
                Text = $"This will completely remove Runaway (by azizbekce) and its shortcuts from:\n{installDir}",
                ForeColor = Color.FromArgb(175, 175, 188),
                Location = new Point(24, 58),
                Size = new Size(422, 48)
            };

            _chkRemoveCache = new DarkCheckBox
            {
                Text = "Also remove local WebView2 app cache data",
                Checked = true,
                Location = new Point(24, 114),
                Size = new Size(420, 26)
            };

            _lblStatus = new Label
            {
                Text = "",
                ForeColor = Color.FromArgb(245, 166, 35),
                Location = new Point(24, 150),
                Size = new Size(422, 22)
            };

            _btnUninstall = new DarkButton
            {
                Text = "Uninstall",
                PrimaryColor = Color.FromArgb(214, 58, 58),
                PrimaryTextColor = Color.White,
                Size = new Size(124, 36),
                Location = new Point(214, 192)
            };
            _btnUninstall.Click += OnUninstallClick;

            _btnCancel = new DarkButton
            {
                Text = "Cancel",
                PrimaryColor = Color.FromArgb(34, 34, 42),
                PrimaryTextColor = Color.FromArgb(230, 230, 236),
                Size = new Size(100, 36),
                Location = new Point(346, 192)
            };
            _btnCancel.Click += (_, _) => Close();

            Controls.AddRange(new Control[] { lblTitle, lblDesc, _chkRemoveCache, _lblStatus, _btnUninstall, _btnCancel });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkUiHelper.ApplyDarkTitleBar(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _logoImg?.Dispose();
            base.Dispose(disposing);
        }

        private void OnUninstallClick(object? sender, EventArgs e)
        {
            _btnUninstall.Enabled = false;
            _btnCancel.Enabled = false;
            _chkRemoveCache.Enabled = false;
            _lblStatus.Text = "Removing Runaway...";
            Application.DoEvents();

            bool ok = Program.PerformUninstall(_chkRemoveCache.Checked, out string? error);
            if (ok)
            {
                DarkUiHelper.ShowDarkAlert(this, "Uninstall Complete", "Runaway has been completely uninstalled.");
                Close();
            }
            else
            {
                DarkUiHelper.ShowDarkAlert(this, "Uninstall Error", $"Uninstall encountered an error:\n{error}", isError: true);
                _btnUninstall.Enabled = true;
                _btnCancel.Enabled = true;
                _chkRemoveCache.Enabled = true;
                _lblStatus.Text = "";
            }
        }
    }
}
