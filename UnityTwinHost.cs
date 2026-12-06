using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;

namespace LUNA_UYDU_TAKIMI_YENİ
{
    internal sealed class UnityTwinHost : Panel
    {
        private delegate bool EnumWindow(IntPtr window, IntPtr state);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindow callback, IntPtr state);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowData32(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowData64(IntPtr window, int index);

        private readonly Timer startup = new Timer { Interval = 150 };
        private readonly Stopwatch startupTime = new Stopwatch();
        private readonly Label status = new Label();
        private Process player;
        private IntPtr playerWindow;
        private string livePath;

        public event Action<bool> LiveStarted;
        public bool SupportsLive => livePath != null && player != null;
        public bool IsReady => playerWindow != IntPtr.Zero;

        public UnityTwinHost()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(11, 17, 28);
            status.Text = "3B model simülasyon veya COM bağlantısıyla başlar.";
            status.TextAlign = ContentAlignment.MiddleCenter;
            status.Dock = DockStyle.Fill;
            Controls.Add(status);
            startup.Tick += (sender, args) => CheckPlayer();
            Resize += (sender, args) => ResizePlayer();
            VisibleChanged += (sender, args) => ResizePlayer();
        }

        public void StartLive()
        {
            if (SupportsLive) return;
            StopPlayer();
            livePath = Path.Combine(Path.GetTempPath(), "LunaTwin-" + Guid.NewGuid().ToString("N") + ".txt");
            StartPlayer("-lunaLive \"" + livePath + "\"", true);
        }

        public void PlaySaved(string path)
        {
            StopPlayer();
            StartPlayer("-lunaReplay \"" + path + "\"", false);
        }

        public void ShowFrame(double time, double altitude, double pitch, double roll, double yaw)
        {
            if (!SupportsLive) return;
            string line = string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R},{4:R}", time, altitude, pitch, roll, yaw);
            Publish(line);
        }

        public void ClearFrame()
        {
            if (SupportsLive) Publish("");
        }

        private void Publish(string line)
        {
            try
            {
                File.WriteAllText(livePath, line);
            }
            catch (IOException)
            {
                // The player may be reading the previous frame. The next update will retry.
            }
            catch (UnauthorizedAccessException)
            {
                Fail("3B telemetri aktarımı için geçici dosyaya erişilemedi.", true);
            }
        }

        private void StartPlayer(string mode, bool live)
        {
            try
            {
                var root = Path.GetDirectoryName(typeof(UnityTwinHost).Assembly.Location);
                var installed = Path.GetFullPath(Path.Combine(root, "..", "..", "Unity3D"));
                var candidates = new[]
                {
                    Path.Combine(root, "Unity3D", "LunaTwin.exe"),
                    Path.Combine(root, "Unity3D", "UyduDuruşSimulasyonu2.exe"),
                    Path.Combine(installed, "LunaTwin.exe"),
                    Path.Combine(installed, "UyduDuruşSimulasyonu2.exe")
                };
                var executable = Array.Find(candidates, File.Exists);
                if (executable == null) throw new FileNotFoundException("Unity 3B oynatıcısı bulunamadı.");

                status.Text = "Unity 3B modeli yükleniyor…";
                status.Visible = true;
                string args = string.Format(CultureInfo.InvariantCulture,
                    "{0} -parentHWND {1} -screen-fullscreen 0 -screen-width {2} -screen-height {3}",
                    mode, Handle.ToInt64(), Math.Max(320, ClientSize.Width), Math.Max(220, ClientSize.Height));
                player = Process.Start(new ProcessStartInfo(executable, args)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(executable)
                });
                if (player == null) throw new IOException("Unity 3B oynatıcısı başlatılamadı.");
                startupTime.Restart();
                startup.Start();
            }
            catch (Exception error) when (error is IOException || error is Win32Exception || error is UnauthorizedAccessException)
            {
                Fail(error.Message, live);
            }
        }

        private void CheckPlayer()
        {
            if (player == null) return;
            bool live = SupportsLive;
            if (player.HasExited)
            {
                Fail("Unity 3B oynatıcısı kapandı. Yeniden başlatmak için 3B modeli açın.", live);
                return;
            }

            if (!IsReady)
            {
                IntPtr child = IntPtr.Zero;
                uint id = (uint)player.Id;
                EnumChildWindows(Handle, (window, state) =>
                {
                    GetWindowThreadProcessId(window, out uint owner);
                    if (owner != id) return true;
                    long flags = (IntPtr.Size == 8 ? GetWindowData64(window, -21).ToInt64() : GetWindowData32(window, -21));
                    if ((flags & 1) == 0) return true;
                    child = window;
                    return false;
                }, IntPtr.Zero);
                if (child != IntPtr.Zero && (!live || File.Exists(livePath + ".ready")))
                {
                    playerWindow = child;
                    status.Visible = false;
                    ResizePlayer();
                    if (live) LiveStarted?.Invoke(true);
                }
                else if (startupTime.Elapsed.TotalSeconds > 35)
                {
                    Fail("Unity 3B modeli açılamadı. 3B modeli yeniden açabilirsiniz.", live);
                }
            }
        }

        private void ResizePlayer()
        {
            if (IsReady && Visible && ClientSize.Width > 0 && ClientSize.Height > 0)
                MoveWindow(playerWindow, 0, 0, ClientSize.Width, ClientSize.Height, true);
        }

        private void Fail(string message, bool live)
        {
            StopPlayer();
            status.Text = message;
            status.Visible = true;
            if (live) LiveStarted?.Invoke(false);
        }

        private void StopPlayer()
        {
            startup.Stop();
            playerWindow = IntPtr.Zero;
            if (player != null)
            {
                try { if (!player.HasExited) player.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
                player.Dispose();
                player = null;
            }

            if (livePath != null)
            {
                try
                {
                    File.Delete(livePath);
                    File.Delete(livePath + ".ready");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                livePath = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopPlayer();
                startup.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
