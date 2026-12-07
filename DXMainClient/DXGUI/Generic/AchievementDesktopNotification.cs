#if WINFORMS
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

using Rampastring.Tools;

namespace DTAClient.DXGUI.Generic;

/// <summary>Owns a desktop message loop independent of the minimized game client.</summary>
internal sealed class AchievementDesktopNotification : IDisposable
{
    private static readonly TimeSpan DisplayTime = TimeSpan.FromSeconds(4);
    private readonly object sync = new();
    private readonly Queue<Notice> pending = new();
    private Thread? worker;
    private int generation;
    private bool disposed;

    private sealed record Notice(string Title, string Name, float Volume, int Generation);

    public void Enqueue(string title, IReadOnlyList<string> names, float volume)
    {
        lock (sync)
        {
            if (disposed || names.Count == 0)
                return;

            foreach (string name in names)
                pending.Enqueue(new Notice(title, name, volume, generation));

            if (worker == null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "Achievement desktop notifications" };
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
        }
    }

    public void Clear()
    {
        lock (sync)
        {
            generation++;
            pending.Clear();
        }
    }

    private void Run()
    {
        try
        {
            using var popup = new ToastForm();
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            var visibleFor = new Stopwatch();
            int visibleGeneration = -1;

            timer.Tick += (_, _) =>
            {
                lock (sync)
                {
                    if (disposed)
                    {
                        Application.ExitThread();
                        return;
                    }

                    if (popup.Visible && visibleGeneration == generation && visibleFor.Elapsed < DisplayTime)
                        return;

                    if (popup.Visible)
                        popup.Hide();

                    if (pending.Count == 0)
                        return;

                    Notice next = pending.Dequeue();
                    popup.Present(next.Title, next.Name, next.Volume);
                    visibleGeneration = next.Generation;
                    visibleFor.Restart();
                }
            };

            timer.Start();
            Application.Run();
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ExternalException)
        {
            Logger.Log("Achievements: desktop notification could not be displayed (" + ex.GetType().Name + ").");
        }
        finally
        {
            lock (sync)
            {
                worker = null;
                pending.Clear();
            }
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            disposed = true;
            pending.Clear();
        }
    }

    private sealed class ToastForm : Form
    {
        private const int NoActivate = 0x08000000;
        private const int ToolWindow = 0x00000080;
        private const int MarginSize = 16;
        private static readonly Color Gold = Color.FromArgb(238, 197, 104);
        private static readonly Color Surface = Color.FromArgb(12, 24, 35);
        private readonly Label titleLabel;
        private readonly Label nameLabel;
        private readonly Bitmap trophy;
        private readonly Font nameFont;
        private SoundPlayer? sound;
        private MemoryStream? wave;
        private float volume = -1f;

        public ToastForm()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(380, 99);
            BackColor = Gold;
            Padding = new Padding(1);

            using Stream iconStream = typeof(ToastForm).Assembly.GetManifestResourceStream("DTAClient.Icons.champion-trophy.png") ??
                throw new InvalidOperationException("The achievement trophy resource is missing.");
            using var artwork = Image.FromStream(iconStream);
            trophy = new Bitmap(artwork);
            nameFont = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);

            var icon = new PictureBox
            {
                Image = trophy, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Margin = new Padding(4, 7, 12, 7)
            };
            titleLabel = new Label
            {
                Dock = DockStyle.Fill, ForeColor = Gold, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };
            nameLabel = new Label
            {
                Dock = DockStyle.Fill, ForeColor = Color.White, Font = nameFont,
                TextAlign = ContentAlignment.TopLeft, AutoEllipsis = true, Margin = new Padding(0)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Surface, ColumnCount = 2, RowCount = 2, Padding = new Padding(10, 8, 12, 8)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(icon, 0, 0);
            layout.SetRowSpan(icon, 2);
            layout.Controls.Add(titleLabel, 1, 0);
            layout.Controls.Add(nameLabel, 1, 1);
            Controls.Add(layout);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= NoActivate | ToolWindow;
                return parameters;
            }
        }

        public void Present(string title, string name, float clientVolume)
        {
            titleLabel.Text = title;
            nameLabel.Text = name;
            IntPtr foreground = GetForegroundWindow();
            Screen screen = foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.FromPoint(Cursor.Position);
            Rectangle area = screen.WorkingArea;
            Location = new Point(Math.Max(area.Left, area.Right - Width - MarginSize),
                Math.Max(area.Top, area.Bottom - Height - MarginSize));
            Show();
            PlayChime(clientVolume);
        }

        private void PlayChime(float clientVolume)
        {
            if (clientVolume <= 0f)
                return;

            try
            {
                if (clientVolume != volume || sound == null)
                {
                    sound?.Dispose();
                    wave?.Dispose();
                    wave = GenerateChime(Math.Min(clientVolume, 1f));
                    sound = new SoundPlayer(wave);
                    volume = clientVolume;
                }

                sound.Play();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException)
            {
                Logger.Log("Achievements: achievement cue could not be played (" + ex.GetType().Name + ").");
            }
        }

        private static MemoryStream GenerateChime(float volume)
        {
            const int rate = 22050;
            const int sampleCount = rate / 2;
            var stream = new MemoryStream(44 + sampleCount * 2);
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                writer.Write(new[] { 'R', 'I', 'F', 'F' });
                writer.Write(36 + sampleCount * 2);
                writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { 'd', 'a', 't', 'a' });
                writer.Write(sampleCount * 2);
                for (int n = 0; n < sampleCount; n++)
                {
                    double seconds = n / (double)rate;
                    double sample = Note(seconds, 523.25) + Note(seconds - 0.065, 659.25) + Note(seconds - 0.13, 783.99);
                    double tail = Math.Min(1, (0.5 - seconds) / 0.075);
                    writer.Write((short)(sample * tail * volume * 5400));
                }
            }

            stream.Position = 0;
            return stream;
        }

        private static double Note(double seconds, double frequency)
        {
            if (seconds < 0)
                return 0;

            double phase = 2 * Math.PI * frequency * seconds;
            return (Math.Sin(phase) + 0.2 * Math.Sin(phase * 2)) * Math.Min(1, seconds / 0.012) * Math.Exp(-8 * seconds);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                sound?.Dispose();
                wave?.Dispose();
                trophy?.Dispose();
                nameFont?.Dispose();
            }

            base.Dispose(disposing);
        }

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr GetForegroundWindow();
    }
}
#endif
