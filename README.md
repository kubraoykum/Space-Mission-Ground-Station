# Space Mission Ground Station

**Ders:** SOFTWARE DEVELOPMENT WITH STANDARDS

Space Mission Ground Station, **SOFTWARE DEVELOPMENT WITH STANDARDS** dersi kapsamında uzay ve uydu görevleri için uluslararası yazılım mühendisliği ve uzay standartları temel alınarak geliştirilmiş bir yer istasyonu, görev güvence ve 3B dijital ikiz platformudur. Uygulama; canlı ve simüle edilmiş telemetri izleme, hata senaryosu testleri, gereksinim doğrulama matrisi, görev raporlama ve Unity tabanlı 3B görselleştirme yeteneklerini tek bir masaüstü arayüzünde sunar.

## Kullanılan Standartlar

Projenin yazılım yaşam döngüsü, gereksinim mühendisliği, mimari tasarım, kalite güvencesi ile doğrulama ve geçerleme (V&V) süreçlerinde aşağıdaki standartlar referans alınmıştır:

- **ECSS-E-ST-40C Rev.1 (2025)** – Uzay Mühendisliği: Yazılım
- **ECSS-Q-ST-80C Rev.2 (2025)** – Uzay Ürün Güvencesi: Yazılım Ürün Güvencesi
- **ISO/IEC 12207** – Yazılım Yaşam Döngüsü Süreçleri
- **ISO/IEC/IEEE 29148:2018** – Gereksinim Mühendisliği
- **IEEE 1016** – Yazılım Tasarım Tanımlamaları
- **ISO/IEC 25010** – Yazılım Ürün Kalite Modeli
- **ISO/IEC/IEEE 29119 Serisi & IEEE 1012** – Yazılım Testi ile Doğrulama ve Geçerleme (V&V)

## Demo

**Demo Link:** *(Yakında eklenecektir)*

---

## Nasıl Kurulur?

### 1. Hazır Windows Paketi ile Hızlı Çalıştırma (Önerilen)
1. Bu deponun **Releases** bölümünden `Space-Mission-Ground-Station-Windows.zip` dosyasını indirin.
2. ZIP dosyasının tamamını bir klasöre çıkarın (`Unity3D` klasörü `SpaceMissionGroundStation.exe` ile aynı klasörde kalmalıdır).
3. `SpaceMissionGroundStation.exe` dosyasını çalıştırın ve **Simülasyonu başlat** düğmesine tıklayın. İlk açılışta Unity 3B dijital ikiz modeli otomatik olarak yüklenir.

*(Hazır paketle çalıştırmak için Visual Studio, Unity Editor veya fiziksel donanım gerekmez; Windows'ta .NET Framework 4.7.2 veya üzeri yeterlidir.)*

### 2. Kaynaktan Derleme (Geliştiriciler İçin)

#### Gereksinimler
- **İşletim Sistemi:** Windows 10 / 11 (x64)
- **Çalıştırma Ortamı:** .NET Framework 4.7.2 veya üzeri
- **Derleme İçin:** Visual Studio 2022 (".NET masaüstü geliştirme" iş yükü ile)
- **3B Dijital İkiz (Opsiyonel / Derleme İçin):** Unity **2022.2.21f1**

#### Kurulum Adımları
1. Bu depoyu bilgisayarınıza klonlayın veya ZIP olarak indirip çıkarın:
   ```bash
   git clone https://github.com/kubraoykum/Space-Mission-Ground-Station.git
   ```
2. Proje klasöründeki `SpaceMissionGroundStation.sln` dosyasını **Visual Studio** ile açın.
3. NuGet paketlerinin otomatik geri yüklenmesini bekleyin (gerekirse **Çözüm Gezgini > NuGet Paketlerini Geri Yükle** seçeneğini kullanın).
4. Üst menüden **Derle > Çözümü Derle (Build Solution)** adımıyla uygulamayı derleyin.
5. *(Opsiyonel – 3B Dijital İkiz için)* `UnityProject` klasörünü **Unity 2022.2.21f1** ile açın ve `Assets/Scenes/Scene3D.unity` sahnesini **Windows x86-64** hedefi için `Unity3D` klasörüne derleyin (veya Releases paketindeki `Unity3D` klasörünü derlenen `.exe` dosyasının yanına kopyalayın).

---

## Nasıl Çalışır?

1. **Uygulamayı Başlatma:** Visual Studio üzerinden **Başlat (F5)** tuşuna basarak veya derlenen çalıştırılabilir dosyayı açarak **Space Mission Ground Station** ana ekranını başlatın.
2. **Simülasyon ve Hata Senaryoları:**
   - Üst araç çubuğundan bir görev senaryosu seçin (*Normal, Paket kaybı, Gecikme, Bozulan paket, Sıra hatası, Sensör arızası*).
   - **Simülasyonu başlat** düğmesine tıklayarak telemetri akışını, irtifa grafiğini, hız/sıcaklık göstergelerini ve paket tablosunu anlık olarak izleyin.
   - Alt zaman çizelgesiyle görevi duraklatabilir, geri/ileri sarabilir veya baştan oynatabilirsiniz.
3. **3B Dijital İkiz ve Kayıt Oynatma:**
   - **3B modeli aç** ile görev verilerini Unity tabanlı 3B dijital ikiz üzerinde görüntüleyin.
   - **Görevi kaydet** ile telemetri verilerini CSV formatında dışa aktarabilir, **Görev kaydını aç** ile daha önce kaydedilmiş bir görevi yeniden oynatabilirsiniz.
4. **Doğrulama Testleri ve Görev Raporu:**
   - **Doğrulama testlerini çalıştır** düğmesiyle gereksinim ve test matrisini otomatik olarak değerlendirin.
   - **Görev raporunu kaydet** ile doğrulama sonuçlarını ve tespit edilen olayları `.txt` raporu olarak kaydedin.
5. **Canlı Telemetri (Seri Port / COM):**
   - Fiziksel donanım bağlıysa COM portunu ve baud hızını seçip (varsayılan: `115200` baud, 8 veri biti, paritesiz, 1 durdurma biti) **COM bağlan** düğmesine tıklayın.
   - Uygulama, yeni satırla sonlanan 17 alanlı CSV telemetri paketlerini canlı olarak işler.
