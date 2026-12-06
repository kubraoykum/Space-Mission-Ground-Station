using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.IO;
using System.IO.Ports;
using System.Globalization;
using System.Reflection.Emit;
using System.Windows.Forms.DataVisualization.Charting;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsForms;
using GMap.NET.WindowsForms.Markers;
using AForge.Video;
using AForge.Video.DirectShow;
using Accord.Video.FFMPEG;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Runtime.InteropServices;





namespace LUNA_UYDU_TAKIMI_YENİ
{
    public struct GorevYukuVerileri
    {
        public int PaketNo;
        public int UyduStatus;
        public string HataKodu;
        public string Saat;

        public float Basinc;
        public float Yukseklik;
        public float InisHizi;
        public float Sicaklik;
        public float PilGerilimi;

        public double GPS_Lat;
        public double GPS_Lon;
        public double GPS_Alt;

        public float Pitch;
        public float Roll;
        public float Yaw;

        public string RHRHRH;   // BONUS-2
        public int TakimNo;
    }
    public partial class Form1 : Form
    {
        private Process unityProcess;

        [DllImport("user32.dll")]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        private static extern bool MoveWindow(
            IntPtr hWnd,
            int x,
            int y,
            int width,
            int height,
            bool repaint
        );

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private UdpClient unityUdp = new UdpClient();

        private IPEndPoint unityAdres =
            new IPEndPoint(IPAddress.Loopback, 5005);
        private DateTime sonVeri = DateTime.MinValue;
        private Timer baglantiTimer;

        private double t0 = -1;         // grafik için başlangıç zamanı (ilk veri)
        private const int MaxPoints = 200;   // grafikte tutulacak nokta sayısı
        private const double WindowSec = 30; // ekranda gösterilecek son X saniye
        private GMapOverlay overlay;
        private GMarkerGoogle marker;
        private bool mapInit = false;
        private bool autoZoom = true;
        private bool firstFix = false;
        private PointLatLng? lastPos = null;
        private string[] oncekiPortlar = new string[0];
        private string sonGonderilenRHRHRH = "";
        private bool acilParasutAktif = false;
        private bool alarmAktif = false;
        private string oncekiHataKodu = "0000";
        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private VideoFileWriter videoWriter;
        private bool kameraKaydiAktif = false;
        private readonly object videoKayitKilidi = new object();
        private DateTime kayitBaslangicZamani;
        private string aktifVideoDosyasi;
        private string dosyaYolu = "telemetri.csv";
        private bool baslikYazildi = false;
        private int toplamGelenPaket = 0;
        private int saglamPaketSayisi = 0;
        private int bozukPaketSayisi = 0;
        private int kayipPaketSayisi = 0;
        private int sonPaketNo = -1;

        private readonly List<int> bozukPaketNumaralari =
            new List<int>();

        private readonly List<int> kayipPaketNumaralari =
            new List<int>();




        private GorevYukuVerileri gorevYuku;
        public Form1()
        {
            this.Text = "İKÜ LUNA";
            InitializeComponent();
           
            pictureBoxKamera.Left = 60;
            pictureBoxKamera.Width = ClientSize.Width - 120;
            pictureBoxKamera.Anchor =
                AnchorStyles.Top |
                AnchorStyles.Left |
                AnchorStyles.Right;

            pictureBoxKamera.SizeMode = PictureBoxSizeMode.Zoom;
            this.FormClosing += Form1_FormClosing;

            btnKayitBaslat.Enabled = true;
            btnKayitDurdur.Enabled = false;
            pictureBoxKamera.SizeMode =
      PictureBoxSizeMode.Zoom;

            pictureBoxKamera.Anchor = AnchorStyles.Top |
                          AnchorStyles.Left |
                          AnchorStyles.Right;

            pictureBoxKamera.Left = 50;
            pictureBoxKamera.Top = 90;

            pictureBoxKamera.Width =
                pictureBoxKamera.Parent.ClientSize.Width - 100;

            pictureBoxKamera.Height = 290;

            pictureBoxKamera.SizeMode = PictureBoxSizeMode.Zoom;
        }
        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            KamerayiDurdur();

            try
            {
                unityUdp?.Close();

                if (unityProcess != null && !unityProcess.HasExited)
                {
                    unityProcess.Kill();
                    unityProcess.Dispose();
                }
            }
            catch
            {
            }
        }
        private void serialPort1_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string line = serialPort1.ReadLine();

                BeginInvoke((MethodInvoker)delegate
                {
                    label36.Text = line; // Telemetri akış satırı göstermek için (istersen başka label)
                    sonVeri = DateTime.Now;
                    BaglantiDurum(true);
                    if (line.StartsWith("S2D_ACK:"))
                    {
                        LogHata("STM komutu aldı: " + line);
                        return;
                    }
                    string temizSatir = line.Trim();

                    if (temizSatir == "SEP_ACK:1")
                    {
                        LogHata("STM ayrılma komutunu aldı.");
                        return;
                    }

                    if (temizSatir == "APAM_ACK:1")
                    {
                        LogHata("STM APAM komutunu aldı.");
                        return;
                    }
                    string[] a = line.Split(',');

                    if (a.Length == 17)
                    {
                        try
                        {
                            gorevYuku = new GorevYukuVerileri
                            {
                                PaketNo = int.Parse(a[0], CultureInfo.InvariantCulture),
                                UyduStatus = int.Parse(a[1], CultureInfo.InvariantCulture),
                                HataKodu = a[2].Trim(),
                                Saat = a[3].Trim(),

                                Basinc = float.Parse(a[4], CultureInfo.InvariantCulture),
                                Yukseklik = float.Parse(a[5], CultureInfo.InvariantCulture),
                                InisHizi = float.Parse(a[6], CultureInfo.InvariantCulture),
                                Sicaklik = float.Parse(a[7], CultureInfo.InvariantCulture),
                                PilGerilimi = float.Parse(a[8], CultureInfo.InvariantCulture),

                                GPS_Lat = double.Parse(a[9], CultureInfo.InvariantCulture),
                                GPS_Lon = double.Parse(a[10], CultureInfo.InvariantCulture),
                                GPS_Alt = double.Parse(a[11], CultureInfo.InvariantCulture),

                                Pitch = float.Parse(a[12], CultureInfo.InvariantCulture),
                                Roll = float.Parse(a[13], CultureInfo.InvariantCulture),
                                Yaw = float.Parse(a[14], CultureInfo.InvariantCulture),

                                RHRHRH = a[15].Trim(),
                                TakimNo = int.Parse(a[16], CultureInfo.InvariantCulture)
                            };

                            GuncelleGorevYukuLabels();
                            TelemetriKaydet();
                            TelemetriGrafikGuncelle();
                            UnityyeDuruşGonder();
                            HaritaGuncelle(gorevYuku.GPS_Lat, gorevYuku.GPS_Lon);
                            PaketDurumunuKaydet(gorevYuku.PaketNo, true);

                        }
                        catch (Exception ex)
                        {


                            int bozukPaketNo;

                            bool paketNoOkundu = int.TryParse(
                                a[0].Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out bozukPaketNo
                            );

                            PaketDurumunuKaydet(
                                paketNoOkundu
                                    ? (int?)bozukPaketNo
                                    : null,
                                false
                            );

                            LogHata("Parse hatası: " + ex.Message);


                        }
                    }
                    else
                    {
                        int bozukPaketNo = 0;

                        bool paketNoOkundu =
                            a.Length > 0 &&
                            int.TryParse(
                                a[0].Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out bozukPaketNo
                            );

                        PaketDurumunuKaydet(
                            paketNoOkundu
                                ? (int?)bozukPaketNo
                                : null,
                            false
                        );

                        LogHata(
                            "Bozuk paket: 17 alan bekleniyordu, " +
                            a.Length +
                            " alan geldi."
                        );
                    }
                });
            }
            catch { }
        }
        private void GuncelleGorevYukuLabels()
        {
            // --- Normal telemetri alanları ---
            label6.Text = gorevYuku.PaketNo.ToString();
            label7.Text = gorevYuku.UyduStatus.ToString();

            string saat = gorevYuku.Saat.Trim();

            if (saat.Length > 10)
            {
                if (saat[10] == ' ')
                {
                    saat = saat.Remove(10, 1).Insert(10, ", ");
                }
                else if (saat[10] != ',')
                {
                    saat = saat.Insert(10, ", ");
                }
            }

            label9.Text = saat;


            label10.Text = gorevYuku.Basinc.ToString("0.00");
            label16.Text = gorevYuku.Yukseklik.ToString("0.00");
            label17.Text = gorevYuku.InisHizi.ToString("0.00");
            label18.Text = gorevYuku.Sicaklik.ToString("0.00");
            label19.Text = gorevYuku.PilGerilimi.ToString("0.00");

            label20.Text = gorevYuku.GPS_Lat.ToString("0.000000");
            label26.Text = gorevYuku.GPS_Lon.ToString("0.000000");
            label27.Text = gorevYuku.GPS_Alt.ToString("0.00");

            label28.Text = gorevYuku.Pitch.ToString("0.00");
            label29.Text = gorevYuku.Roll.ToString("0.00");
            label30.Text = gorevYuku.Yaw.ToString("0.00");

            label33.Text = gorevYuku.RHRHRH;
            label34.Text = gorevYuku.TakimNo.ToString();


            // ============================================================
            // ARAS'TAN GELEN HATA KODUNU OKU
            // ============================================================

            string hata = gorevYuku.HataKodu?.Trim() ?? "";

            // Gelen hata kodunu ekranda göster.
            label8.Text = hata;
            label39.Text = "<" + hata + ">";

            // Sesli ikazı kontrol et.
            // Hata kodunda yeni bir 1 oluştuğunda sesli uyarı verir.
            SesliAlarmKontrol(hata);

            // Kodun tam olarak 4 karakterden ve sadece 0-1 değerlerinden
            // oluşup oluşmadığını kontrol et.
            bool hataKoduGecerli =
                hata.Length == 4 &&
                hata.All(karakter => karakter == '0' || karakter == '1');

            if (hataKoduGecerli)
            {
                // ARAS hata kodu:
                // 0 = normal, yeşil
                // 1 = hata, kırmızı

                pARAS1.BackColor =
                    hata[0] == '1'
                        ? Color.Red
                        : Color.Green;

                pARAS2.BackColor =
                    hata[1] == '1'
                        ? Color.Red
                        : Color.Green;

                pARAS3.BackColor =
                    hata[2] == '1'
                        ? Color.Red
                        : Color.Green;

                pARAS4.BackColor =
                    hata[3] == '1'
                        ? Color.Red
                        : Color.Green;

                // ============================================================
                // 3. BİT: TAŞIYICIDAN AYRILMA DURUMU
                // 0 = Ayrılma gerçekleşti, yeşil
                // 1 = Ayrılma gerçekleşmedi, kırmızı
                // ============================================================

                bool ayrilmaHatasi = hata[2] == '1';

                btnAyrilma.Text = ayrilmaHatasi
                    ? "AYRILMA BAŞARISIZ"
                    : "AYRILMA GERÇEKLEŞTİ";

                btnAyrilma.BackColor = ayrilmaHatasi
                    ? Color.Red
                    : Color.Green;

                btnAyrilma.ForeColor = Color.White;
                btnAyrilma.Enabled = true;


                // ============================================================
                // 4. BİT: ACİL PARAŞÜT/APAM DURUMU
                // 0 = APAM aktif değil, yeşil
                // 1 = APAM aktif, kırmızı
                // ============================================================

                acilParasutAktif = hata[3] == '1';

                btnAcilParasut.Text = acilParasutAktif
                    ? "APAM AKTİF"
                    : "ACİL PARAŞÜTÜ AÇ";

                btnAcilParasut.BackColor = acilParasutAktif
                    ? Color.Red
                    : Color.Green;

                btnAcilParasut.ForeColor = Color.White;
                btnAcilParasut.Enabled = true;
            }
        }


        private void UnityyeDuruşGonder()
        {
            try
            {
                string veri =
                    gorevYuku.Pitch.ToString(CultureInfo.InvariantCulture) + "," +
                    gorevYuku.Roll.ToString(CultureInfo.InvariantCulture) + "," +
                    gorevYuku.Yaw.ToString(CultureInfo.InvariantCulture);

                byte[] veriBytes = Encoding.UTF8.GetBytes(veri);

                _ = unityUdp.SendAsync(
                    veriBytes,
                    veriBytes.Length,
                    unityAdres
                );
            }
            catch (Exception ex)
            {
                LogHata("Unity veri gönderme hatası: " + ex.Message);
            }
        }
        private void TelemetriKaydet()
        {
            try
            {
                CultureInfo tr = new CultureInfo("tr-TR");

                string csvSaat = gorevYuku.Saat.Trim();

                // Tarihten sonraki boşluk veya virgülü temizleyerek
                // CSV'de tarih ile saat arasına ", " ekler.
                if (csvSaat.Length > 10)
                {
                    string tarih = csvSaat.Substring(0, 10);
                    string saatKismi = csvSaat.Substring(10).TrimStart(' ', ',');

                    csvSaat = tarih + ", " + saatKismi;
                }

                using (StreamWriter sw = new StreamWriter(dosyaYolu, true, Encoding.UTF8))
                {
                    if (!baslikYazildi)
                    {
                        sw.WriteLine(
                            "PaketNo;UyduStatus;HataKodu;Saat;Basinc;Yukseklik;" +
                            "InisHizi;Sicaklik;PilGerilimi;GPS_Lat;GPS_Lon;" +
                            "GPS_Alt;Pitch;Roll;Yaw;RHRHRH;TakimNo"
                        );

                        baslikYazildi = true;
                    }

                    sw.WriteLine(
     gorevYuku.PaketNo.ToString(tr) + ";" +
     gorevYuku.UyduStatus.ToString(tr) + ";" +
     "=\"" + gorevYuku.HataKodu + "\";" +
     csvSaat + ";" +
     gorevYuku.Basinc.ToString("0.00", tr) + ";" +
     gorevYuku.Yukseklik.ToString("0.00", tr) + ";" +
     gorevYuku.InisHizi.ToString("0.00", tr) + ";" +
     gorevYuku.Sicaklik.ToString("0.00", tr) + ";" +
     gorevYuku.PilGerilimi.ToString("0.00", tr) + ";" +
     gorevYuku.GPS_Lat.ToString("0.000000", tr) + ";" +
     gorevYuku.GPS_Lon.ToString("0.000000", tr) + ";" +
     gorevYuku.GPS_Alt.ToString("0.00", tr) + ";" +
     gorevYuku.Pitch.ToString("0.00", tr) + ";" +
     gorevYuku.Roll.ToString("0.00", tr) + ";" +
     gorevYuku.Yaw.ToString("0.00", tr) + ";" +
     gorevYuku.RHRHRH + ";" +
     gorevYuku.TakimNo.ToString(tr)
                     );
                }
            }
            catch (Exception ex)
            {
                LogHata("Telemetri kayıt hatası: " + ex.Message);
            }
        }
        private void TelemetriGrafikGuncelle()
        {
            double t =
                (DateTime.Now - DateTime.Today).TotalSeconds;

            if (t0 < 0)
            {
                t0 = t;
            }

            double x = t - t0;

            // Basınç Pa olarak gelirse hPa değerine dönüştür.
            float basincHpa = gorevYuku.Basinc;

            if (basincHpa > 2000f)
            {
                basincHpa = basincHpa / 100f;
            }

            EkleNoktaVeKaydir(
                chartYukseklik,
                x,
                gorevYuku.Yukseklik
            );

            EkleNoktaVeKaydir(
                chartInısHızı,
                x,
                gorevYuku.InisHizi
            );

            EkleNoktaVeKaydir(
                chartBasınc,
                x,
                basincHpa
            );

            // Pil gerilimi grafiği
            EkleNoktaVeKaydir(
                chartPilGerilimi,
                x,
                gorevYuku.PilGerilimi
            );

            // Sıcaklık grafiği
            EkleNoktaVeKaydir(
                chartSicaklik,
                x,
                gorevYuku.Sicaklik
            );

            // Pitch, roll ve yaw grafiği
            Ekle3EksenNoktaVeKaydir(
                chartEksen,
                x,
                gorevYuku.Pitch,
                gorevYuku.Roll,
                gorevYuku.Yaw
            );
        }
        private void Ekle3EksenNoktaVeKaydir(Chart chart, double x, double pitch, double roll, double yaw)
        {
            if (chart.Series.Count < 3) return; // güvenlik

            chart.Series["Pitch"].Points.AddXY(x, pitch);
            chart.Series["Roll"].Points.AddXY(x, roll);
            chart.Series["Yaw"].Points.AddXY(x, yaw);

            // 3 seride de MaxPoints koru (aynı anda)
            foreach (var s in chart.Series)
            {
                while (s.Points.Count > MaxPoints)
                    s.Points.RemoveAt(0);
            }

            var area = chart.ChartAreas[0];

            if (x > WindowSec)
            {
                area.AxisX.Minimum = x - WindowSec;
                area.AxisX.Maximum = x;
            }
            else
            {
                area.AxisX.Minimum = 0;
                area.AxisX.Maximum = WindowSec;
            }

            chart.Invalidate();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            /* timer1.Interval = 1000;
             timer1.Tick += timer1_Tick;
             timer1.Start(); */

            acilParasutAktif = false;

            btnAcilParasut.Text = "BAĞLANTI BEKLENİYOR";
            btnAcilParasut.BackColor = Color.LightGray;
            btnAcilParasut.ForeColor = Color.Black;
            btnAcilParasut.Enabled = false;
            btnAyrilma.Text = "BAĞLANTI BEKLENİYOR";
            btnAyrilma.BackColor = Color.LightGray;
            btnAyrilma.ForeColor = Color.Black;
            btnAyrilma.Enabled = false;

            pARAS1.BackColor = Color.LightGray;
            pARAS2.BackColor = Color.LightGray;
            pARAS3.BackColor = Color.LightGray;
            pARAS4.BackColor = Color.LightGray;


            ChartlariHazirla();

            KayipPaketGrafiginiHazirla();

            ComlariGuncelle(secimiKoru: false);
            KameraListele();
            baglantiTimer = new Timer();
            baglantiTimer.Interval = 1500; // 1Hz için 1.5sn
            baglantiTimer.Tick += (s, ev) =>
            {
                if (serialPort1.IsOpen)
                {
                    if (sonVeri != DateTime.MinValue &&
                        (DateTime.Now - sonVeri).TotalMilliseconds > 1500)
                    {
                        BaglantiDurum(false);
                    }
                }
            };
            baglantiTimer.Start();
            MapInit();
            UnityyiPaneleGom();

        }
        private void PaketDurumunuKaydet(int? paketNo, bool paketSaglam)
        {
            toplamGelenPaket++;

            if (paketSaglam)
            {
                saglamPaketSayisi++;
            }
            else
            {
                bozukPaketSayisi++;

                if (paketNo.HasValue &&
                    !bozukPaketNumaralari.Contains(paketNo.Value))
                {
                    bozukPaketNumaralari.Add(paketNo.Value);
                }
            }

            if (paketNo.HasValue)
            {
                int gelenPaketNo = paketNo.Value;

                if (sonPaketNo != -1 && gelenPaketNo > sonPaketNo + 1)
                {
                    for (int eksikNo = sonPaketNo + 1;
                         eksikNo < gelenPaketNo;
                         eksikNo++)
                    {
                        if (!kayipPaketNumaralari.Contains(eksikNo))
                        {
                            kayipPaketNumaralari.Add(eksikNo);
                            kayipPaketSayisi++;
                        }
                    }
                }

                if (gelenPaketNo > sonPaketNo)
                {
                    sonPaketNo = gelenPaketNo;
                }
            }

            PaketIstatistikleriniGuncelle(paketNo);
        }
        private void PaketIstatistikleriniGuncelle(int? paketNo)
        {
            lblToplamGelenPaket.Text =
                toplamGelenPaket.ToString();

            lblSaglamPaket.Text =
                saglamPaketSayisi.ToString();

            lblBozukPaket.Text =
                bozukPaketSayisi.ToString();

            lblKayipPaket.Text =
                kayipPaketSayisi.ToString();

            lblBozukPaketNumaralari.Text =
                bozukPaketNumaralari.Count == 0
                    ? "--"
                    : string.Join(", ", bozukPaketNumaralari);

            lblKayipPaketNumaralari.Text =
                kayipPaketNumaralari.Count == 0
                    ? "--"
                    : string.Join(", ", kayipPaketNumaralari);

            int beklenenToplamPaket =
                toplamGelenPaket + kayipPaketSayisi;

            double kayipOrani = 0;

            if (beklenenToplamPaket > 0)
            {
                kayipOrani =
                    (double)kayipPaketSayisi /
                    beklenenToplamPaket * 100.0;
            }

            int grafikXDegeri =
                paketNo ?? beklenenToplamPaket;

            Series seri =
                chartKayipPaketOrani.Series["Kayıp Paket Oranı"];

            seri.Points.AddXY(grafikXDegeri, kayipOrani);

            while (seri.Points.Count > MaxPoints)
            {
                seri.Points.RemoveAt(0);
            }

            chartKayipPaketOrani.Invalidate();
        }

        private void KayipPaketGrafiginiHazirla()
        {
            chartKayipPaketOrani.Series.Clear();
            chartKayipPaketOrani.ChartAreas.Clear();
            chartKayipPaketOrani.Legends.Clear();

            ChartArea alan = new ChartArea("KayipPaketAlani");

            alan.AxisX.Title = "Paket Numarası";
            alan.AxisY.Title = "Kayıp Paket Oranı (%)";

            alan.AxisY.Minimum = 0;
            alan.AxisY.Maximum = 100;

            alan.AxisX.MajorGrid.LineDashStyle =
                ChartDashStyle.Dot;

            alan.AxisY.MajorGrid.LineDashStyle =
                ChartDashStyle.Dot;

            chartKayipPaketOrani.ChartAreas.Add(alan);

            Series seri = new Series("Kayıp Paket Oranı");

            seri.ChartType = SeriesChartType.FastLine;
            seri.XValueType = ChartValueType.Int32;
            seri.YValueType = ChartValueType.Double;
            seri.BorderWidth = 2;

            chartKayipPaketOrani.Series.Add(seri);
        }

        private void btn_Gorevyuku_Baglan_Click(object sender, EventArgs e)
        {
            if (comboBox1.SelectedItem == null)
            {
                LogHata("Lütfen bir COM port seçin!");
                return;
            }

            try
            {
                if (serialPort1.IsOpen)
                    serialPort1.Close();

                serialPort1.PortName = comboBox1.SelectedItem.ToString();
                serialPort1.BaudRate = 115200;

                serialPort1.ReadTimeout = 500;
                serialPort1.WriteTimeout = 500;

                // Çift event çalışmasın diye
                serialPort1.DataReceived -= serialPort1_DataReceived;
                serialPort1.DataReceived += serialPort1_DataReceived;

                serialPort1.Open();
                btnAcilParasut.Text = "APAM KOMUTU";
                btnAcilParasut.BackColor = Color.LightGray;
                btnAcilParasut.ForeColor = Color.Black;
                btnAcilParasut.Enabled = true;
                btnAyrilma.Text = "AYRILMA KOMUTU";
                btnAyrilma.BackColor = Color.LightGray;
                btnAyrilma.ForeColor = Color.Black;
                btnAyrilma.Enabled = true;


                BaglantiDurum(true);
                btn_Gorevyuku_Baglan.Enabled = false;
                btn_Gorevyuku_Kapat.Enabled = true;
                comboBox1.Enabled = false;
                LogHata("Görev yükü portu açıldı: " + serialPort1.PortName);
            }
            catch (Exception ex)
            {
                BaglantiDurum(false);
                LogHata("Port açma hatası: " + ex.Message);
            }
        }

        private void btn_Gorevyuku_Kapat_Click(object sender, EventArgs e)
        {
            try
            {
                if (serialPort1.IsOpen)
                {
                    serialPort1.DataReceived -= serialPort1_DataReceived; // Güvenlik için
                    serialPort1.Close();
                }
                BaglantiDurum(false);
                btn_Gorevyuku_Baglan.Enabled = true;
                btn_Gorevyuku_Kapat.Enabled = false;
                comboBox1.Enabled = true;
                LogHata("Görev yükü portu kapatıldı.");
            }
            catch (Exception ex)
            {
                LogHata("Port kapatma hatası: " + ex.Message);
            }
        }

        private void LogHata(string mesaj)
        {
            if (txtHataLog.InvokeRequired)
            {
                txtHataLog.BeginInvoke(new Action(() => LogHata(mesaj)));
                return;
            }

            txtHataLog.AppendText(
                $"[{DateTime.Now:HH:mm:ss}] {mesaj}{Environment.NewLine}"
            );
        }
        private void SesliAlarmKontrol(string hataKodu)
        {
            if (string.IsNullOrWhiteSpace(hataKodu) ||
                hataKodu.Length < 4)
            {
                oncekiHataKodu = "0000";
                return;
            }

            bool hataVar = hataKodu.Contains("1");

            // Hata varsa ve hata kodu değişmişse ses çal.
            if (hataVar && hataKodu != oncekiHataKodu)
            {
                System.Media.SystemSounds.Exclamation.Play();

                LogHata("SESLİ ALARM: ARAS hata kodu = " + hataKodu);
            }

            oncekiHataKodu = hataKodu;
        }
        private void BaglantiDurum(bool bagli)
        {
            if (bagli)
            {
                label37.BackColor = Color.Green;   // bağlı (yeşil)
                label38.BackColor = Color.LightGray; // kesik değil (sönük)

            }
            else
            {
                label37.BackColor = Color.LightGray;
                label38.BackColor = Color.Red;



            }
        }

        private bool TryParseGondermeSaati(string s, out DateTime dt)
        {
            dt = default;

            if (string.IsNullOrWhiteSpace(s))
                return false;

            s = s.Trim();
            s = s.Replace(",", " ");

            while (s.Contains("  "))
                s = s.Replace("  ", " ");

            if (DateTime.TryParseExact(
                s,
                "dd/MM/yyyy HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out dt))
            {
                return true;
            }

            if (DateTime.TryParseExact(
                s,
                "HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime onlyTime))
            {
                dt = DateTime.Today.Add(onlyTime.TimeOfDay);
                return true;
            }

            return false;
        }
        private void ChartlariHazirla()
        {
            HazirlaChart(
                chartYukseklik,
                "Yükseklik (m)"
            );

            HazirlaChart(
                chartInısHızı,
                "İniş Hızı (m/s)"
            );

            HazirlaChart(
                chartBasınc,
                "Basınç (hPa)"
            );

            HazirlaChart(
                chartPilGerilimi,
                "Pil Gerilimi (V)"
            );

            HazirlaChart(
                chartSicaklik,
                "Sıcaklık (°C)"
            );

            HazirlaChartEksen(chartEksen);
        }

        private void HazirlaChart(Chart chart, string yTitle)
        {
            chart.Series.Clear();
            chart.ChartAreas.Clear();

            var area = new ChartArea("A");
            area.AxisX.Title = "Zaman (s)";
            area.AxisY.Title = yTitle;
            area.AxisX.LabelStyle.Format = "0";   // <<< BÜTÜN OLAY BU
            area.AxisX.Interval = 5;
            area.AxisX.MajorTickMark.Interval = 5;
            area.AxisX.MajorGrid.LineDashStyle = ChartDashStyle.Dot;
            area.AxisY.MajorGrid.LineDashStyle = ChartDashStyle.Dot;

            chart.ChartAreas.Add(area);

            var s = new Series("S1");
            s.ChartType = SeriesChartType.FastLine; // hızlı
            s.XValueType = ChartValueType.Double;   // saniye
            s.BorderWidth = 2;
            chart.Series.Add(s);

            chart.Legends.Clear();
        }


        private void EkleNoktaVeKaydir(Chart chart, double x, double y)
        {
            var seri = chart.Series[0];
            seri.Points.AddXY(x, y);

            while (seri.Points.Count > MaxPoints)
            {
                seri.Points.RemoveAt(0);
            }

            var alan = chart.ChartAreas[0];

            if (x > WindowSec)
            {
                alan.AxisX.Minimum = x - WindowSec;
                alan.AxisX.Maximum = x;
            }
            else
            {
                alan.AxisX.Minimum = 0;
                alan.AxisX.Maximum = WindowSec;
            }

            chart.Invalidate();
        }

        private void HazirlaChartEksen(Chart chart)
        {
            chart.Series.Clear();
            chart.ChartAreas.Clear();
            chart.Legends.Clear();

            var area = new ChartArea("A");
            area.AxisX.Title = "Zaman (s)";
            area.AxisY.Title = "Açı (deg)";

            // Diğerleri gibi olsun:
            area.AxisX.LabelStyle.Format = "0";
            area.AxisX.Interval = 5;
            area.AxisX.MajorTickMark.Interval = 5;
            area.AxisX.MajorGrid.Interval = 5;

            // Çok uzun/karmaşık label basmasın:
            area.AxisX.IsLabelAutoFit = false;
            area.AxisX.LabelAutoFitStyle = LabelAutoFitStyles.None;
            area.AxisX.LabelStyle.Angle = 0;
            area.AxisX.LabelStyle.IsStaggered = false;

            area.AxisX.MajorGrid.LineDashStyle = ChartDashStyle.Dot;
            area.AxisY.MajorGrid.LineDashStyle = ChartDashStyle.Dot;

            // Başlangıç aralığı
            area.AxisX.Minimum = 0;
            area.AxisX.Maximum = WindowSec;

            chart.ChartAreas.Add(area);

            chart.Legends.Add(new Legend("L"));

            chart.Series.Add(SeriOlustur("Pitch", "L"));
            chart.Series.Add(SeriOlustur("Roll", "L"));
            chart.Series.Add(SeriOlustur("Yaw", "L"));
        }

        private Series SeriOlustur(string name, string legendName)
        {
            var s = new Series(name);
            s.ChartType = SeriesChartType.FastLine;
            s.XValueType = ChartValueType.Double;
            s.BorderWidth = 2;
            s.IsVisibleInLegend = true;
            s.Legend = legendName;
            return s;
        }

        private void MapInit()
        {
            GMaps.Instance.Mode = AccessMode.ServerAndCache;

            gMapControl.MapProvider = GMapProviders.GoogleMap;
            gMapControl.MinZoom = 1;
            gMapControl.MaxZoom = 20;
            gMapControl.Zoom = 12;

            gMapControl.DragButton = MouseButtons.Left;
            gMapControl.CanDragMap = true;
            gMapControl.MouseWheelZoomType = MouseWheelZoomType.MousePositionAndCenter;
            gMapControl.IgnoreMarkerOnMouseWheel = true;
            gMapControl.ShowCenter = false;

            overlay = new GMapOverlay("gps");
            marker = new GMarkerGoogle(new PointLatLng(0, 0), GMarkerGoogleType.red_dot);
            overlay.Markers.Add(marker);
            gMapControl.Overlays.Add(overlay);

            gMapControl.OnMapZoomChanged += () => autoZoom = false;

            mapInit = true;
        }


        private void HaritaGuncelle(double lat, double lon)
        {
            if (!mapInit) return;

            // lat/lon geçerli mi?
            if (double.IsNaN(lat) || double.IsNaN(lon)) return;
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180) return;  // <<< ÇOK ÖNEMLİ

            var p = new PointLatLng(lat, lon);

            // aynı noktayı sürekli set etmesin (gereksiz)
            if (lastPos.HasValue &&
                Math.Abs(lastPos.Value.Lat - p.Lat) < 0.000001 &&
                Math.Abs(lastPos.Value.Lng - p.Lng) < 0.000001)
                return;

            lastPos = p;

            // marker güncelle
            marker.Position = p;

            // HARİTAYI MERKEZLE
            gMapControl.Position = p;

            // ilk fix
            if (!firstFix)
            {
                gMapControl.Zoom = 15;
                firstFix = true;

                // bazı durumlarda ilk açılışta map çizilmiyor, reload işe yarıyor
                gMapControl.ReloadMap();  // <<< ekle
            }

            // marker lokasyonunu harita üzerinde hesaplat
            gMapControl.UpdateMarkerLocalPosition(marker);

            // Force redraw (en kritik satır)
            gMapControl.Zoom = gMapControl.Zoom;   // <<< “force refresh trick”
            gMapControl.Refresh();
            gMapControl.Invalidate();
        }
        private void ComlariGuncelle(bool secimiKoru = true)
        {
            string secili = secimiKoru ? comboBox1.SelectedItem?.ToString() : null;

            string[] portlar = SerialPort.GetPortNames()
                                         .OrderBy(p => p)
                                         .ToArray();

            if (oncekiPortlar.SequenceEqual(portlar))
                return;

            comboBox1.BeginUpdate();
            comboBox1.Items.Clear();
            comboBox1.Items.AddRange(portlar);
            comboBox1.EndUpdate();

            if (secimiKoru && secili != null && portlar.Contains(secili))
                comboBox1.SelectedItem = secili;
            else if (portlar.Length > 0)
                comboBox1.SelectedIndex = 0;

            oncekiPortlar = portlar;

            // Bağlı port USB'den çekildiyse güvenli kapat
            if (serialPort1.IsOpen && !portlar.Contains(serialPort1.PortName))
            {
                try
                {
                    serialPort1.DataReceived -= serialPort1_DataReceived;
                    serialPort1.Close();
                }
                catch { }

                BaglantiDurum(false);
                btn_Gorevyuku_Baglan.Enabled = true;
                btn_Gorevyuku_Kapat.Enabled = false;
                comboBox1.Enabled = true;

                LogHata("USB bağlantısı koptu: " + serialPort1.PortName);
            }
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            ComlariGuncelle(secimiKoru: false);

        }

        private void btnAcilParasut_Click(object sender, EventArgs e)
        {
            try
            {
                if (!serialPort1.IsOpen)
                {
                    LogHata("Port açık değil. APAM komutu gönderilemedi.");
                    return;
                }

                serialPort1.WriteLine("$CMD,885855,APAM,1");

                LogHata("APAM aktifleştirme komutu STM'ye gönderildi.");
            }
            catch (Exception ex)
            {
                LogHata(
                    "APAM komutu gönderme hatası: " +
                    ex.Message
                );
            }
        }
        private void btnS2DGonder_Click(object sender, EventArgs e)
        {
            try
            {
                if (!serialPort1.IsOpen)
                {
                    LogHata("Port açık değil. RHRHRH komutu gönderilemedi.");
                    return;
                }

                if (gorevYuku.UyduStatus < 3)
                {
                    LogHata("RHRHRH komutu için önce ayrılma gerçekleşmelidir.");
                    return;
                }

                string kod = txtRHRHRH.Text
                    .Trim()
                    .ToUpperInvariant();

                if (!RHRHRHKontrol(kod))
                {
                    LogHata(
                        "Geçersiz RHRHRH kodu. " +
                        "Örnek: 2R0G1B"
                    );
                    return;
                }

                string komut =
                    "$CMD,885855,RHRHRH," + kod;

                serialPort1.WriteLine(komut);
                sonGonderilenRHRHRH = kod;

                LogHata(
                    "RHRHRH komutu STM'ye gönderildi: " +
                    komut
                );
            }
            catch (Exception ex)
            {
                LogHata(
                    "RHRHRH komutu gönderme hatası: " +
                    ex.Message
                );
            }
        }
        private bool RHRHRHKontrol(string kod)
        {
            if (string.IsNullOrWhiteSpace(kod) || kod.Length != 6)
            {
                return false;
            }

            // Değişken rakamlar yalnızca 0, 1 veya 2 olabilir.
            if (kod[0] != '0' &&
                kod[0] != '1' &&
                kod[0] != '2')
            {
                return false;
            }

            if (kod[2] != '0' &&
                kod[2] != '1' &&
                kod[2] != '2')
            {
                return false;
            }

            if (kod[4] != '0' &&
                kod[4] != '1' &&
                kod[4] != '2')
            {
                return false;
            }

            // Harfler sabit olarak R, G ve B olmalıdır.
            if (kod[1] != 'R')
            {
                return false;
            }

            if (kod[3] != 'G')
            {
                return false;
            }

            if (kod[5] != 'B')
            {
                return false;
            }

            return true;
        }
       
        private void KameraListele()
        {
            comboBoxKamera.Items.Clear();

            videoDevices = new FilterInfoCollection(
                FilterCategory.VideoInputDevice
            );

            if (videoDevices.Count == 0)
            {
                MessageBox.Show("Kamera bulunamadı.");
                return;
            }

            foreach (FilterInfo device in videoDevices)
            {
                comboBoxKamera.Items.Add(device.Name);
            }

            comboBoxKamera.SelectedIndex = 0;
        }

        private void btnKameraBaslat_Click(object sender, EventArgs e)
        {
            try
            {
                if (comboBoxKamera.SelectedIndex < 0)
                {
                    MessageBox.Show("Lütfen bir kamera seçin.");
                    return;
                }

                if (videoSource != null && videoSource.IsRunning)
                {
                    MessageBox.Show("Kamera zaten çalışıyor.");
                    return;
                }

                videoSource = new VideoCaptureDevice(
    videoDevices[comboBoxKamera.SelectedIndex].MonikerString
);

                VideoCapabilities enYuksekCozunurluk =
                    videoSource.VideoCapabilities
                        .OrderByDescending(x => x.FrameSize.Width * x.FrameSize.Height)
                        .FirstOrDefault();

                if (enYuksekCozunurluk != null)
                {
                    videoSource.VideoResolution = enYuksekCozunurluk;
                }

                videoSource.NewFrame += VideoSource_NewFrame;
                videoSource.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kamera başlatma hatası: " + ex.Message);
            }
        }
       private void VideoSource_NewFrame(
     object sender,
    NewFrameEventArgs eventArgs)
        {
            Bitmap kayitKaresi = null;
            Bitmap ekranKaresi = null;

            try
            {
                kayitKaresi = (Bitmap)eventArgs.Frame.Clone();
                kayitKaresi.RotateFlip(
     RotateFlipType.RotateNoneFlipY
  );
                lock (videoKayitKilidi)
                {
                    if (kameraKaydiAktif &&
                        videoWriter != null &&
                        videoWriter.IsOpen)
                    {
                        videoWriter.WriteVideoFrame(
                            kayitKaresi,
                            DateTime.Now - kayitBaslangicZamani
                        );
                    }
                }

                ekranKaresi = (Bitmap)eventArgs.Frame.Clone();
                ekranKaresi.RotateFlip(
      RotateFlipType.RotateNoneFlipY
  );
                if (!IsDisposed && IsHandleCreated)
                {
                    Bitmap gosterilecekKare = ekranKaresi;
                    ekranKaresi = null;

                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed)
                        {
                            gosterilecekKare.Dispose();
                            return;
                        }

                        Image eskiGoruntu =
                            pictureBoxKamera.Image;

                        pictureBoxKamera.Image =
                            gosterilecekKare;

                        eskiGoruntu?.Dispose();
                    }));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    "Kamera karesi işlenemedi: " +
                    ex.Message
                );
            }
            finally
            {
                kayitKaresi?.Dispose();
                ekranKaresi?.Dispose();
            }
        }
        private void KaydiDurdur()
        {
            lock (videoKayitKilidi)
            {
                kameraKaydiAktif = false;

                if (videoWriter != null)
                {
                    if (videoWriter.IsOpen)
                    {
                        videoWriter.Close();
                    }

                    videoWriter.Dispose();
                    videoWriter = null;
                }
            }

            if (!IsDisposed)
            {
                btnKayitBaslat.Enabled = true;
                btnKayitDurdur.Enabled = false;
            }
        }
        private void KamerayiDurdur()
        {
            try
            {
                // Önce video dosyasını düzgün kapatır.
                KaydiDurdur();

                if (videoSource != null &&
                    videoSource.IsRunning)
                {
                    videoSource.SignalToStop();
                    videoSource.WaitForStop();
                    videoSource.NewFrame -= VideoSource_NewFrame;
                    videoSource = null;
                }

                if (pictureBoxKamera.Image != null)
                {
                    pictureBoxKamera.Image.Dispose();
                    pictureBoxKamera.Image = null;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Kamera durdurma hatası: " +
                    ex.Message
                );
            }
        }
        private void btnKameraDurdur_Click(object sender, EventArgs e)
        {
            KamerayiDurdur();
        }  


        private async void UnityyiPaneleGom()
        {
            try
            {
                string unityExeYolu =
     @"C:\UnityProjects\UyduDuruşSimulasyonu2\BuildTest\UyduDuruşSimulasyonu2.exe";
                if (!File.Exists(unityExeYolu))
                {
                    MessageBox.Show("Unity uygulaması bulunamadı:\n" + unityExeYolu);
                    return;
                }

                unityProcess = Process.Start(new ProcessStartInfo
                {
                    FileName = unityExeYolu,

                    Arguments =
        "-screen-fullscreen 0 " +
        "-screen-width " + panelUnity.ClientSize.Width + " " +
        "-screen-height " + panelUnity.ClientSize.Height,

                    UseShellExecute = true
                });

                if (unityProcess == null)
                {
                    MessageBox.Show("Unity uygulaması başlatılamadı.");
                    return;
                }

                for (int i = 0; i < 50; i++)
                {
                    await Task.Delay(200);
                    unityProcess.Refresh();

                    if (unityProcess.MainWindowHandle != IntPtr.Zero)
                        break;
                }

                IntPtr unityPencere = unityProcess.MainWindowHandle;

                if (unityPencere == IntPtr.Zero)
                {
                    MessageBox.Show("Unity penceresi bulunamadı.");
                    return;
                }

                SetParent(unityPencere, panelUnity.Handle);

                int style = GetWindowLong(unityPencere, GWL_STYLE);
                style &= ~WS_CAPTION;
                style &= ~WS_THICKFRAME;
                SetWindowLong(unityPencere, GWL_STYLE, style);

                MoveWindow(
                    unityPencere,
                    0,
                    0,
                    panelUnity.ClientSize.Width,
                    panelUnity.ClientSize.Height,
                    true
                );
            }
            catch (Exception ex)
            {
                MessageBox.Show("Unity gömme hatası: " + ex.Message);
            }
        }

        private void btnAyrilma_Click(object sender, EventArgs e)
        {
            try
            {
                if (!serialPort1.IsOpen)
                {
                    LogHata("Port açık değil. Ayrılma komutu gönderilemedi.");
                    return;
                }

                serialPort1.WriteLine("$CMD,885855,SEP,1");

                LogHata("Ayrılma komutu STM'ye gönderildi.");
            }
            catch (Exception ex)
            {
                LogHata(
                    "Ayrılma komutu gönderme hatası: " +
                    ex.Message
                );
            }
        }

        private void btnKayitBaslat_Click(object sender, EventArgs e)
        {
            if (videoSource == null || !videoSource.IsRunning)
            {
                MessageBox.Show("Önce kamerayı başlatın.");
                return;
            }

            if (kameraKaydiAktif)
            {
                MessageBox.Show("Kamera kaydı zaten devam ediyor.");
                return;
            }

            try
            {
                string videolarKlasoru =
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.MyVideos
                    );

                string kayitKlasoru = Path.Combine(
                    videolarKlasoru,
                    "LUNA Kamera Kayitlari"
                );

                Directory.CreateDirectory(kayitKlasoru);

                aktifVideoDosyasi = Path.Combine(
                    kayitKlasoru,
                    $"Kamera_{DateTime.Now:yyyyMMdd_HHmmss}.avi"
                );

                VideoCapabilities seciliCozunurluk =
                    videoSource.VideoResolution;

                int genislik = 640;
                int yukseklik = 480;
                int fps = 25;

                if (seciliCozunurluk != null)
                {
                    genislik = seciliCozunurluk.FrameSize.Width;
                    yukseklik = seciliCozunurluk.FrameSize.Height;

                    if (seciliCozunurluk.AverageFrameRate > 0)
                    {
                        fps = seciliCozunurluk.AverageFrameRate;
                    }
                }

                videoWriter = new VideoFileWriter();

                videoWriter.Open(
                    aktifVideoDosyasi,
                    genislik,
                    yukseklik,
                    fps,
                    VideoCodec.MPEG4,
                    2000000
                );

                kayitBaslangicZamani = DateTime.Now;
                kameraKaydiAktif = true;

                btnKayitBaslat.Enabled = false;
                btnKayitDurdur.Enabled = true;

                MessageBox.Show(
                    "Kamera kaydı başlatıldı.\n\n" +
                    "Dosya konumu:\n" +
                    aktifVideoDosyasi
                );
            }
            catch (Exception ex)
            {
                kameraKaydiAktif = false;

                if (videoWriter != null)
                {
                    videoWriter.Close();
                    videoWriter.Dispose();
                    videoWriter = null;
                }

                MessageBox.Show(
                    "Kamera kaydı başlatılamadı:\n" +
                    ex.Message
                );
            }
        }

        private void btnKayitDurdur_Click(
    object sender,
    EventArgs e)
        {
            if (!kameraKaydiAktif)
            {
                MessageBox.Show(
                    "Devam eden bir kamera kaydı yok."
                );

                return;
            }

            KaydiDurdur();

            MessageBox.Show(
                "Kamera kaydı durduruldu.\n\n" +
                "Dosya konumu:\n" +
                aktifVideoDosyasi
            );
        }
    }
}
