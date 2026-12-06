using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace LUNA_UYDU_TAKIMI_YENİ
{
    internal sealed class MissionForm : Form
    {
        private static readonly Color Canvas = Color.FromArgb(11, 17, 28);
        private static readonly Color Surface = Color.FromArgb(21, 31, 47);
        private static readonly Color Border = Color.FromArgb(43, 57, 76);
        private static readonly Color Ink = Color.FromArgb(235, 242, 250);
        private static readonly Color Muted = Color.FromArgb(163, 181, 201);
        private static readonly Color Accent = Color.FromArgb(92, 230, 196);
        private static readonly string[] Scenarios =
            { "Normal", "Paket kaybı", "Gecikme", "Bozuk paket", "Sıra hatası", "Sensör arızası" };

        private readonly ComboBox scenario = new ComboBox();
        private readonly ComboBox portPicker = new ComboBox();
        private readonly ComboBox baudPicker = new ComboBox();
        private readonly Label connectionStatus = new Label();
        private readonly Timer serialTimer = new Timer { Interval = 100 };
        private readonly Stopwatch serialClock = new Stopwatch();
        private readonly StringBuilder pendingLine = new StringBuilder();
        private readonly List<Sample> liveRecording = new List<Sample>();
        private const string ReplayHeader = "time_s,altitude_m,pitch_deg,roll_deg,yaw_deg";
        private SerialPort livePort;
        private bool oversizedLine;
        private int liveReceived;
        private int liveInvalid;
        private readonly TrackBar timeline = new TrackBar();
        private readonly Label altitude = new Label();
        private readonly Label velocity = new Label();
        private readonly Label temperature = new Label();
        private readonly Label packetStatus = new Label();
        private readonly Label missionTime = new Label();
        private readonly Label playback = new Label();
        private readonly Chart telemetry = new Chart();
        private readonly Chart flight = new Chart();
        private readonly UnityTwinHost twin = new UnityTwinHost();
        private readonly Action<int> selectScreen;
        private bool startWhenTwinReady;
        private readonly DataGridView packets = CreateGrid("Paket", "Zaman (s)", "İrtifa (m)", "Hız (m/s)", "Sıcaklık (°C)", "Sonuç");
        private readonly DataGridView tests = CreateGrid("Gereksinim", "Test", "Beklenen", "Gözlenen", "Sonuç");
        private readonly Timer timer = new Timer { Interval = 180 };
        private Sample[] samples;
        private string missionScenario;

        public MissionForm()
        {
            Text = "Space Mission Ground Station | SOFTWARE DEVELOPMENT WITH STANDARDS";
            Size = new Size(1120, 780);
            MinimumSize = new Size(850, 640);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Canvas;
            ForeColor = Ink;

            var header = new Panel { Dock = DockStyle.Top, Height = 93, BackColor = Surface };
            header.Controls.Add(new Label
            {
                Text = "Space Mission Ground Station", AutoSize = true, Location = new Point(22, 32),
                Font = new Font("Segoe UI Semibold", 24), ForeColor = Ink
            });
            header.Controls.Add(new Label
            {
                Text = "S O F T W A R E   D E V E L O P M E N T   W I T H   S T A N D A R D S",
                AutoSize = true, Location = new Point(25, 15), ForeColor = Accent,
                Font = new Font("Segoe UI Semibold", 9)
            });
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 60, Padding = new Padding(18, 10, 0, 0), WrapContents = false };
            scenario.DropDownStyle = ComboBoxStyle.DropDownList;
            scenario.Width = 156;
            scenario.FlatStyle = FlatStyle.Flat;
            scenario.BackColor = Surface;
            scenario.ForeColor = Ink;
            scenario.DrawMode = DrawMode.OwnerDrawFixed;
            scenario.DrawItem += (sender, args) =>
            {
                if (args.Index < 0) return;
                var selected = (args.State & DrawItemState.Selected) != 0;
                using (var background = new SolidBrush(selected ? Border : Surface))
                    args.Graphics.FillRectangle(background, args.Bounds);
                TextRenderer.DrawText(args.Graphics, Scenarios[args.Index], Font,
                    Rectangle.Inflate(args.Bounds, -5, 0), Ink, TextFormatFlags.VerticalCenter);
                args.DrawFocusRectangle();
            };
            scenario.Margin = new Padding(0, 7, 12, 0);
            scenario.AccessibleName = "Görev senaryosu";
            scenario.Items.AddRange(Scenarios);
            scenario.SelectedIndex = 0;
            toolbar.Controls.Add(new Label { Text = "Senaryo", AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 10, 10, 0) });
            toolbar.Controls.Add(scenario);
            AddButton(toolbar, "Simülasyonu başlat", () => LoadMission(scenario.SelectedIndex, true), true);
            AddButton(toolbar, "Duraklat / devam et", TogglePlayback);
            AddButton(toolbar, "Baştan oynat", () =>
            {
                if (livePort != null) return;
                timeline.Value = 0;
                StartSimulationPlayback();
            });

            var connectionBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(18, 0, 0, 0), WrapContents = false };
            portPicker.Width = 90;
            portPicker.AccessibleName = "COM port";
            baudPicker.Width = 95;
            baudPicker.AccessibleName = "Baud hızı";
            foreach (var picker in new[] { portPicker, baudPicker })
            {
                picker.DropDownStyle = ComboBoxStyle.DropDownList;
                picker.Margin = new Padding(0, 6, 6, 0);
            }
            baudPicker.Items.AddRange(new object[] { 9600, 19200, 38400, 57600, 115200, 230400 });
            baudPicker.SelectedItem = 115200;
            connectionBar.Controls.Add(portPicker);
            connectionBar.Controls.Add(baudPicker);
            AddButton(connectionBar, "Portları yenile", RefreshPorts);
            AddButton(connectionBar, "COM bağlan", ConnectSerial);
            AddButton(connectionBar, "Bağlantıyı kes", () => DisconnectSerial("COM kapalı"));
            connectionStatus.AutoSize = true;
            connectionStatus.ForeColor = Muted;
            connectionStatus.Margin = new Padding(8, 10, 0, 0);
            connectionStatus.Text = "COM kapalı";
            connectionBar.Controls.Add(connectionStatus);
            RefreshPorts();
            serialTimer.Tick += (sender, args) => ReadSerial();

            var dashboard = new Panel { Dock = DockStyle.Fill };
            var replay = new Panel { Dock = DockStyle.Fill };
            var assurance = new Panel { Dock = DockStyle.Fill };

            ConfigureChart(telemetry, "İrtifa (m)", "Zaman (s)");
            ConfigureChart(flight, "İrtifa (m)", "Zaman (s)");
            flight.Series.Add(new Series("Konum") { ChartType = SeriesChartType.Point, MarkerSize = 14, Color = Color.White, MarkerBorderColor = Accent, MarkerBorderWidth = 3 });

            var display = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            display.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            display.RowStyles.Add(new RowStyle(SizeType.Percent, 53));
            display.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
            var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            for (var column = 0; column < 4; column++)
                metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            metrics.Controls.Add(Metric("İRTİFA", altitude), 0, 0);
            metrics.Controls.Add(Metric("DİKEY HIZ", velocity), 1, 0);
            metrics.Controls.Add(Metric("SICAKLIK", temperature), 2, 0);
            metrics.Controls.Add(Metric("PAKET DURUMU", packetStatus), 3, 0);
            packetStatus.Font = new Font("Segoe UI Semibold", 13);
            display.Controls.Add(metrics, 0, 0);
            display.Controls.Add(Section("İrtifa profili", telemetry), 0, 1);
            display.Controls.Add(Section("Telemetri paketleri", packets), 0, 2);
            dashboard.Controls.Add(display);

            playback.Dock = DockStyle.Top;
            playback.Height = 42;
            playback.Padding = new Padding(12, 8, 0, 0);
            playback.ForeColor = Muted;
            var replayActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, WrapContents = false };
            AddButton(replayActions, "3B modeli aç", OpenTwin, true);
            AddButton(replayActions, "Görevi kaydet", SaveReplay);
            AddButton(replayActions, "Görev kaydını aç", OpenSavedReplay);
            var twinLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            twinLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            twinLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            twinLayout.Controls.Add(Section("3B dijital ikiz", twin), 0, 0);
            twinLayout.Controls.Add(Section("Uçuş profili", flight), 1, 0);
            replay.Controls.Add(twinLayout);
            replay.Controls.Add(playback);
            replay.Controls.Add(replayActions);

            var testActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(0, 4, 0, 0) };
            AddButton(testActions, "Doğrulama testlerini çalıştır", RunTests, true);
            AddButton(testActions, "Görev raporunu kaydet", SaveReport);
            assurance.Controls.Add(Section("Gereksinim ve test matrisi", tests));
            assurance.Controls.Add(testActions);

            var transport = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(18, 8, 18, 0), BackColor = Surface };
            missionTime.Dock = DockStyle.Left;
            missionTime.Width = 170;
            missionTime.TextAlign = ContentAlignment.TopLeft;
            missionTime.ForeColor = Ink;
            timeline.Dock = DockStyle.Fill;
            timeline.BackColor = Surface;
            timeline.TickStyle = TickStyle.None;
            timeline.AccessibleName = "Görev zamanı";
            timeline.ValueChanged += (sender, args) => DisplayFrame();
            transport.Controls.Add(timeline);
            transport.Controls.Add(missionTime);
            var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 0, 18, 10) };
            var pages = new Panel { Dock = DockStyle.Fill };
            var navigation = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 47, WrapContents = false };
            content.Controls.Add(pages);
            content.Controls.Add(navigation);
            var screens = new[] { dashboard, replay, assurance };
            var navigationButtons = new Button[screens.Length];
            var titles = new[] { "Telemetri", "Dijital ikiz", "Test ve izlenebilirlik" };
            selectScreen = selected =>
            {
                for (var index = 0; index < navigationButtons.Length; index++)
                {
                    screens[index].Visible = index == selected;
                    navigationButtons[index].ForeColor = index == selected ? Accent : Muted;
                    navigationButtons[index].FlatAppearance.BorderColor = index == selected ? Accent : Border;
                }
            };
            for (var index = 0; index < screens.Length; index++)
            {
                var screen = index;
                pages.Controls.Add(screens[index]);
                navigationButtons[index] = AddButton(navigation, titles[index], () => selectScreen(screen));
            }
            selectScreen(0);
            twin.LiveStarted += ready =>
            {
                if (!startWhenTwinReady) return;
                startWhenTwinReady = false;
                timer.Start();
            };
            Controls.Add(content);
            Controls.Add(transport);
            Controls.Add(connectionBar);
            Controls.Add(toolbar);
            Controls.Add(header);

            timer.Tick += (sender, args) =>
            {
                if (timeline.Value == timeline.Maximum)
                    timer.Stop();
                else
                    timeline.Value++;
            };
            FormClosed += (sender, args) =>
            {
                DisconnectSerial("COM kapalı");
                serialTimer.Dispose();
                timer.Dispose();
            };

            LoadMission(0, false);
        }

        private static Panel Section(string title, Control body)
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(10, 0, 10, 8), Margin = new Padding(3, 4, 3, 0) };
            var label = new Label
            {
                Text = title, Dock = DockStyle.Top, Height = 30, ForeColor = Ink,
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 10)
            };
            panel.Controls.Add(body);
            panel.Controls.Add(label);
            return panel;
        }

        private static Panel Metric(string title, Label value)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(12, 8, 8, 4) };
            var caption = new Label { Text = title, Dock = DockStyle.Top, Height = 21, ForeColor = Muted };
            value.Dock = DockStyle.Fill;
            value.TextAlign = ContentAlignment.MiddleLeft;
            value.AutoEllipsis = true;
            value.ForeColor = Ink;
            value.Font = new Font("Segoe UI Semibold", 17);
            card.Controls.Add(value);
            card.Controls.Add(caption);
            return card;
        }

        private static Button AddButton(Control panel, string title, Action action, bool primary = false)
        {
            var button = new Button
            {
                Text = title, AutoSize = true, Height = 34, Padding = new Padding(10, 0, 10, 0),
                FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Surface, ForeColor = primary ? Canvas : Ink,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            button.Click += (sender, args) => action();
            panel.Controls.Add(button);
            return button;
        }

        private static DataGridView CreateGrid(params string[] columns)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Surface, RowHeadersVisible = false, GridColor = Border,
                BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, EnableHeadersVisualStyles = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                ColumnHeadersHeight = 34, RowTemplate = { Height = 29 },
                DefaultCellStyle = new DataGridViewCellStyle { BackColor = Surface, ForeColor = Ink, SelectionBackColor = Color.FromArgb(39, 77, 85), SelectionForeColor = Color.White },
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Border, ForeColor = Ink, SelectionBackColor = Border, SelectionForeColor = Ink }
            };
            foreach (var column in columns)
                grid.Columns.Add(column, column);
            return grid;
        }

        private static void ConfigureChart(Chart chart, string yTitle, string xTitle)
        {
            chart.MinimumSize = new Size(2, 2);
            chart.Dock = DockStyle.Fill;
            chart.BackColor = Surface;
            var area = new ChartArea { BackColor = Surface };
            area.AxisX.Title = xTitle;
            area.AxisY.Title = yTitle;
            area.AxisX.Minimum = 0;
            area.AxisX.Maximum = 60;
            area.AxisY.Minimum = 0;
            area.AxisY.Maximum = 300;
            foreach (var axis in new[] { area.AxisX, area.AxisY })
            {
                axis.LabelStyle.ForeColor = Muted;
                axis.TitleForeColor = Muted;
                axis.LineColor = Border;
                axis.MajorGrid.LineColor = Border;
                axis.MajorTickMark.LineColor = Border;
            }
            chart.ChartAreas.Add(area);
            chart.Series.Add(new Series("İrtifa") { ChartType = SeriesChartType.Line, BorderWidth = 3, Color = Accent });
        }

        private sealed class Sample
        {
            public int Sequence;
            public int Time;
            public int Delay;
            public bool Valid = true;
            public double Altitude;
            public double Velocity;
            public double Temperature;
            public double ReplayTime;
            public double Pitch;
            public double Roll;
            public double Yaw;
        }

        private static Sample[] Simulate(int mode)
        {
            var frames = Enumerable.Range(0, 61).Select(second => new Sample
            {
                Sequence = second + 1, Time = second,
                ReplayTime = second,
                Altitude = 250 * Math.Sin(Math.PI * second / 60),
                Velocity = 250 * Math.PI / 60 * Math.Cos(Math.PI * second / 60),
                Temperature = 20 - 2 * Math.Sin(Math.PI * second / 60),
                Delay = 80,
                Pitch = 24 * Math.Sin(second / 8.0),
                Roll = 12 * Math.Sin(second / 6.0),
                Yaw = second * 4
            }).ToArray();

            switch (mode)
            {
                case 1: return frames.Where(frame => frame.Sequence != 21).ToArray();
                case 2: frames[20].Delay = 850; break;
                case 3: frames[20].Valid = false; break;
                case 4:
                    var late = frames[20];
                    frames[20] = frames[21];
                    frames[21] = late;
                    break;
                case 5: frames[20].Temperature = 200; break;
            }
            return frames;
        }

        private static string[] Validate(Sample[] frames)
        {
            var received = new System.Collections.Generic.HashSet<int>(frames.Select(frame => frame.Sequence));
            var result = new string[frames.Length];
            var highestSequence = frames.Length == 0 ? 0 : frames[0].Sequence - 1;
            for (var i = 0; i < frames.Length; i++)
            {
                var frame = frames[i];
                var issues = new System.Collections.Generic.List<string>();
                var gap = (long)frame.Sequence - highestSequence - 1;
                if (gap > 100)
                {
                    var missing = gap - received.Count(sequence => sequence > highestSequence && sequence < frame.Sequence);
                    if (missing > 0) issues.Add("Paket kaybı (" + missing + ")");
                }
                else
                {
                    for (var sequence = (long)highestSequence + 1; sequence < frame.Sequence; sequence++)
                        if (!received.Contains((int)sequence)) issues.Add("Paket kaybı #" + sequence);
                }
                if (frame.Sequence <= highestSequence) issues.Add("Sıra hatası");
                if (frame.Delay > 500) issues.Add("Gecikme");
                if (!frame.Valid) issues.Add("Bozuk paket");
                if (frame.Valid && (frame.Temperature < -40 || frame.Temperature > 85)) issues.Add("Sensör arızası");
                result[i] = issues.Count == 0 ? "Normal" : string.Join(", ", issues);
                highestSequence = Math.Max(highestSequence, frame.Sequence);
            }
            return result;
        }

        private void RefreshPorts()
        {
            var selected = portPicker.SelectedItem;
            portPicker.Items.Clear();
            portPicker.Items.AddRange(SerialPort.GetPortNames().OrderBy(name => name).ToArray());
            if (selected != null && portPicker.Items.Contains(selected))
                portPicker.SelectedItem = selected;
            else if (portPicker.Items.Count > 0)
                portPicker.SelectedIndex = 0;
        }

        private void ConnectSerial()
        {
            var name = portPicker.SelectedItem as string;
            if (livePort != null || name == null)
            {
                if (name == null) connectionStatus.Text = "COM port seçin";
                return;
            }

            var port = new SerialPort(name, (int)baudPicker.SelectedItem, Parity.None, 8, StopBits.One);
            try
            {
                port.Open();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)
            {
                port.Dispose();
                connectionStatus.Text = name + " açılamadı";
                MessageBox.Show(this, error.Message, "COM bağlantısı");
                return;
            }

            livePort = port;
            timer.Stop();
            samples = new Sample[0];
            liveRecording.Clear();
            liveReceived = liveInvalid = 0;
            pendingLine.Clear();
            oversizedLine = false;
            missionScenario = "Canlı telemetri";
            portPicker.Enabled = baudPicker.Enabled = false;
            connectionStatus.Text = name + " açık · veri bekleniyor";
            RenderMission(0);
            startWhenTwinReady = false;
            OpenTwin();
            serialClock.Restart();
            serialTimer.Start();
        }

        private void DisconnectSerial(string message)
        {
            serialTimer.Stop();
            serialClock.Stop();
            var port = livePort;
            livePort = null;
            try
            {
                if (port != null) port.Dispose();
            }
            catch (IOException)
            {
                // The USB device may already have been removed.
            }
            portPicker.Enabled = baudPicker.Enabled = true;
            connectionStatus.Text = message;
        }

        private void ReadSerial()
        {
            string chunk;
            try
            {
                chunk = livePort.ReadExisting();
            }
            catch (Exception error) when (error is IOException || error is InvalidOperationException || error is UnauthorizedAccessException)
            {
                DisconnectSerial("COM bağlantısı kesildi");
                return;
            }

            var frames = new System.Collections.Generic.List<Sample>();
            var seconds = (int)serialClock.Elapsed.TotalSeconds;
            foreach (var character in chunk)
            {
                if (character == '\n')
                {
                    var line = pendingLine.ToString().Trim();
                    if (oversizedLine || (line.Length > 0 && !line.StartsWith("S2D_ACK:", StringComparison.Ordinal)
                        && line != "SEP_ACK:1" && line != "APAM_ACK:1"))
                    {
                        liveReceived++;
                        if (oversizedLine || !TryParseSerialPacket(line, seconds, out var frame))
                            liveInvalid++;
                        else
                        {
                            frame.ReplayTime = serialClock.Elapsed.TotalSeconds;
                            frames.Add(frame);
                        }
                    }
                    pendingLine.Clear();
                    oversizedLine = false;
                }
                else if (pendingLine.Length < 4096)
                    pendingLine.Append(character);
                else
                    oversizedLine = true;
            }

            if (frames.Count > 0)
            {
                liveRecording.AddRange(frames);
                var recent = samples.Concat(frames).ToArray();
                samples = recent.Skip(Math.Max(0, recent.Length - 200)).ToArray();
                RenderMission(samples.Length - 1);
            }
            if (liveReceived > 0)
                connectionStatus.Text = string.Format("{0} · {1} satır · {2} bozuk", livePort.PortName, liveReceived, liveInvalid);
        }

        private static bool TryParseSerialPacket(string line, int seconds, out Sample frame)
        {
            frame = null;
            var fields = line.Split(',');
            if (fields.Length != 17
                || !int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence)
                || sequence < 0
                || !TryReadNumber(fields[5], out var height)
                || !TryReadNumber(fields[6], out var speed)
                || !TryReadNumber(fields[7], out var heat)
                || !TryReadNumber(fields[12], out var pitch)
                || !TryReadNumber(fields[13], out var roll)
                || !TryReadNumber(fields[14], out var yaw))
                return false;

            frame = new Sample
            {
                Sequence = sequence, Time = seconds, ReplayTime = seconds,
                Altitude = height, Velocity = speed, Temperature = heat,
                Pitch = pitch, Roll = roll, Yaw = yaw
            };
            return true;
        }

        private static bool TryReadNumber(string value, out double number)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && !double.IsNaN(number) && !double.IsInfinity(number);
        }

        private void LoadMission(int mode, bool play)
        {
            DisconnectSerial("COM kapalı");
            timer.Stop();
            startWhenTwinReady = false;
            samples = Simulate(mode);
            missionScenario = Scenarios[mode];
            RenderMission(0);
            if (play) StartSimulationPlayback();
        }

        private void StartSimulationPlayback()
        {
            if (samples.Length == 0) return;
            if (twin.SupportsLive && twin.IsReady)
            {
                OpenTwin();
                timer.Start();
                return;
            }
            startWhenTwinReady = true;
            OpenTwin();
        }

        private void RenderMission(int frameIndex)
        {
            var findings = Validate(samples);
            packets.Rows.Clear();
            flight.Series[0].Points.Clear();
            for (var i = 0; i < samples.Length; i++)
            {
                var frame = samples[i];
                packets.Rows.Add(frame.Sequence, frame.Time,
                    frame.Valid ? frame.Altitude.ToString("F1") : "—",
                    frame.Valid ? frame.Velocity.ToString("F1") : "—",
                    frame.Valid ? frame.Temperature.ToString("F1") : "—", findings[i]);
                if (findings[i] != "Normal")
                {
                    packets.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(69, 38, 48);
                    packets.Rows[i].DefaultCellStyle.ForeColor = Color.FromArgb(255, 188, 192);
                }
            }

            var start = samples.Length == 0 ? 0 : Math.Max(0, samples.Min(frame => frame.Time) - 1);
            var end = samples.Length == 0 ? 60 : Math.Max(start + 1, samples.Max(frame => frame.Time) + 1);
            foreach (var chart in new[] { telemetry, flight })
            {
                var area = chart.ChartAreas[0];
                area.AxisX.Minimum = missionScenario == "Canlı telemetri" ? start : 0;
                area.AxisX.Maximum = missionScenario == "Canlı telemetri" ? end : 60;
                area.AxisY.Minimum = missionScenario == "Canlı telemetri" ? double.NaN : 0;
                area.AxisY.Maximum = missionScenario == "Canlı telemetri" ? double.NaN : 300;
            }
            foreach (var frame in samples.Where(frame => frame.Valid).OrderBy(frame => frame.Time))
                flight.Series[0].Points.AddXY(frame.Time, frame.Altitude);

            timeline.Maximum = Math.Max(0, samples.Length - 1);
            timeline.Value = frameIndex;
            DisplayFrame();
        }

        private void TogglePlayback()
        {
            if (livePort != null || samples.Length == 0) return;
            if (startWhenTwinReady)
            {
                startWhenTwinReady = false;
                return;
            }
            if (timer.Enabled)
            {
                timer.Stop();
                return;
            }

            if (timeline.Value == timeline.Maximum) timeline.Value = 0;
            StartSimulationPlayback();
        }

        private void DisplayFrame()
        {
            if (samples.Length == 0)
            {
                twin.ClearFrame();
                altitude.Text = velocity.Text = temperature.Text = "—";
                packetStatus.Text = "Veri bekleniyor";
                packetStatus.ForeColor = Muted;
                playback.Text = "COM portundan telemetri bekleniyor";
                missionTime.Text = "Görev zamanı    —";
                telemetry.Series[0].Points.Clear();
                flight.Series[1].Points.Clear();
                return;
            }
            var frame = samples[timeline.Value];
            if (frame.Valid)
                twin.ShowFrame(frame.ReplayTime, frame.Altitude, frame.Pitch, frame.Roll, frame.Yaw);
            altitude.Text = frame.Valid ? string.Format("{0:F1} m", frame.Altitude) : "—";
            velocity.Text = frame.Valid ? string.Format("{0:F1} m/s", frame.Velocity) : "—";
            temperature.Text = frame.Valid ? string.Format("{0:F1} °C", frame.Temperature) : "—";
            packetStatus.Text = Convert.ToString(packets.Rows[timeline.Value].Cells[5].Value);
            packetStatus.ForeColor = packetStatus.Text == "Normal" ? Accent : Color.FromArgb(255, 188, 192);
            missionTime.Text = string.Format("Görev zamanı    {0:00} sn", frame.Time);
            playback.Text = string.Format("Görev zamanı {0} s  |  Paket {1}  |  {2}", frame.Time, frame.Sequence,
                packets.Rows[timeline.Value].Cells[5].Value);
            packets.ClearSelection();
            packets.Rows[timeline.Value].Selected = true;
            if (packets.DisplayedRowCount(false) > 0)
                packets.FirstDisplayedScrollingRowIndex = Math.Max(0, timeline.Value - packets.DisplayedRowCount(false) + 1);

            telemetry.Series[0].Points.Clear();
            foreach (var received in samples.Take(timeline.Value + 1).Where(item => item.Valid).OrderBy(item => item.Time))
                telemetry.Series[0].Points.AddXY(received.Time, received.Altitude);

            flight.Series[1].Points.Clear();
            if (frame.Valid) flight.Series[1].Points.AddXY(frame.Time, frame.Altitude);
        }

        private void RunTests()
        {
            tests.Rows.Clear();
            for (var mode = 0; mode < Scenarios.Length; mode++)
            {
                var expected = mode == 1 ? "Paket kaybı #21" : Scenarios[mode];
                var findings = Validate(Simulate(mode)).Where(finding => finding != "Normal").ToArray();
                var actual = findings.Length == 0 ? "Normal" : string.Join(" / ", findings);
                tests.Rows.Add("TEL-" + (mode + 1).ToString("00"), "TEST-" + (mode + 1).ToString("00"),
                    expected, actual, expected == actual ? "Geçti" : "Başarısız");
            }
        }

        private Sample[] ReplayFrames()
        {
            IEnumerable<Sample> mission = missionScenario == "Canlı telemetri" ? (IEnumerable<Sample>)liveRecording : samples;
            return mission.Where(frame => frame.Valid).OrderBy(frame => frame.ReplayTime).ToArray();
        }

        private static void WriteReplay(string path, Sample[] frames)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.WriteLine(ReplayHeader);
                foreach (var frame in frames)
                    writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R},{4:R}",
                        frame.ReplayTime, frame.Altitude, frame.Pitch, frame.Roll, frame.Yaw));
            }
        }

        private void SaveReplay()
        {
            var frames = ReplayFrames();
            if (frames.Length == 0)
            {
                MessageBox.Show(this, "Kaydetmek için önce telemetri verisi alın.", Text);
                return;
            }

            using (var dialog = new SaveFileDialog { Filter = "Görev kaydı (*.csv)|*.csv", FileName = "gorev-kaydi.csv" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WriteReplay(dialog.FileName, frames);
                    MessageBox.Show(this, "Görev kaydı kaydedildi.", Text);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, error.Message, "Görev kaydı yazılamadı");
                }
            }
        }

        private void OpenTwin()
        {
            selectScreen(1);
            twin.StartLive();
            DisplayFrame();
        }

        private void OpenSavedReplay()
        {
            using (var dialog = new OpenFileDialog { Filter = "Görev kaydı (*.csv)|*.csv" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var reader = new StreamReader(dialog.FileName))
                        if (reader.ReadLine() != ReplayHeader)
                            throw new InvalidDataException("Görevi kaydet düğmesiyle oluşturulan geçerli bir CSV dosyası seçin.");
                    timer.Stop();
                    startWhenTwinReady = false;
                    selectScreen(1);
                    twin.PlaySaved(dialog.FileName);
                }
                catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, error.Message, "Unity 3B oynatma");
                }
            }
        }

        private void SaveReport()
        {
            if (samples.Length == 0)
            {
                MessageBox.Show(this, "Rapor için önce telemetri verisi alın.", Text);
                return;
            }
            using (var dialog = new SaveFileDialog { Filter = "Metin raporu (*.txt)|*.txt", FileName = "gorev-raporu.txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                RunTests();
                var findings = Validate(samples);
                var report = new StringBuilder("Space Mission Ground Station | Görev ve doğrulama raporu").AppendLine();
                report.AppendLine("Senaryo: " + missionScenario);
                report.AppendLine("Raporlanan paket: " + samples.Length.ToString(CultureInfo.InvariantCulture));
                if (missionScenario == "Canlı telemetri")
                    report.AppendLine(string.Format("Oturum toplamı: {0} satır, {1} bozuk. Aşağıdaki ölçümler son {2} paketi kapsar.", liveReceived, liveInvalid, samples.Length));
                var valid = samples.Where(frame => frame.Valid).ToArray();
                if (valid.Length > 0)
                {
                    report.AppendLine(string.Format("En yüksek geçerli irtifa: {0:F1} m", valid.Max(frame => frame.Altitude)));
                    report.AppendLine(string.Format("En yüksek mutlak hız: {0:F1} m/s", valid.Max(frame => Math.Abs(frame.Velocity))));
                }
                report.AppendLine().AppendLine("Tespit edilen olaylar");
                if (findings.All(finding => finding == "Normal")) report.AppendLine("Olay yok.");
                for (var i = 0; i < samples.Length; i++)
                    if (findings[i] != "Normal")
                        report.AppendLine(string.Format("Paket {0} ({1} s): {2}", samples[i].Sequence, samples[i].Time, findings[i]));

                report.AppendLine().AppendLine("Gereksinim | Test | Beklenen | Gözlenen | Sonuç");
                foreach (DataGridViewRow row in tests.Rows)
                    report.AppendLine(string.Join(" | ", row.Cells.Cast<DataGridViewCell>().Select(cell => Convert.ToString(cell.Value))));

                try
                {
                    File.WriteAllText(dialog.FileName, report.ToString(), Encoding.UTF8);
                    MessageBox.Show(this, "Görev raporu kaydedildi.", Text);
                }
                catch (IOException error)
                {
                    MessageBox.Show(this, error.Message, "Rapor kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch (UnauthorizedAccessException error)
                {
                    MessageBox.Show(this, error.Message, "Rapor kaydedilemedi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
