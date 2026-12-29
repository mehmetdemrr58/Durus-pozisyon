# Akıllı Duruş Analizi (`v1.0.0`)

Ultralytics **YOLO11n-Pose** (ONNX Runtime) ve **C# .NET 11 WinForms** ile geliştirilmiş, tamamen yerel (offline) çalışan yapay zeka destekli gerçek zamanlı duruş analizi ve ergonomi koçu masaüstü uygulaması.

---

## Temel Özellikler

- **Gerçek Zamanlı YOLO11n-Pose Motoru (`YoloPoseEngine.cs`)**: 17 vücut eklem noktasını (COCO-17) ONNX Runtime üzerinden yerel olarak tespit eder; EMA yumuşatma ile titreşimsiz açı takibi yapar.
- **Öne Baş Düşmesi & Omuz Dengesi Algılama**: Yalnızca sağa/sola eğimi değil, kameraya doğru öne/aşağı eğilmeyi de dikey burun/omuz oranı ve kulak eğimi ile algılar.
- **Kişisel Kalibrasyon**: Kullanıcının 12 karelik dik oturuşunu referans alarak kamera yüksekliği ve kişisel oturuş farklarını normalize eder.
- **2D Dijital İkiz İskelet Kanvası (`SkeletonCanvasPanel.cs`)**: Çift tamponlu (flicker-free) grid üzerinde normalize edilmiş canlı iskelet görünümü ve anlık skor rozeti.
- **20 Saniyelik Test & Kanıt Fotoğrafı**: Test sırasında en düşük puanlı anın iskelet çizimli karesini `Data/Snapshots/` altına kaydeder ve **Sonuç Detayı** ekranında gösterir.
- **Anlık Duruş Koçu**: Üst bardan açıldığında arka planda takip yapar; 3 saniye üst üste kötü duruş (< 70 puan) durumunda sesli, çift bip, ekran içi kırmızı banner ve Windows bildirim balonu ile uyarır (10 sn bekleme süreli).
- **Güvenli Kimlik Doğrulama & Rol Yetkilendirme**:
  - Yerel SQLite veritabanı (`Data/posture_app.db`), **PBKDF2-HMAC-SHA256** (120.000 iterasyon + 16-byte salt) parola özetleme ve **parametreli SQL sorguları**.
  - `Kayıt Ol` → ardından `Giriş Yap` akışı.
  - **Kullanıcı** rolü yalnızca canlı analiz ve test yapabilir; geçmiş kayıtlar, kullanıcı yönetimi ve dışa aktarma yalnızca **Admin** rolüne açıktır.
- **Admin Paneli**:
  - **Gelişim & Trend Grafiği** (`TrendChartPanel.cs`): Son 15 testin Genel, Boyun, Omuz ve Gövde puan değişimi.
  - **Kullanıcı Yönetimi**: Listeleme, Rol Değiştirme, Şifre Sıfırlama, Hesap Silme.
  - **Raporlama & Dışa Aktarma**: Excel uyumlu **CSV** (UTF-8 BOM), yapılandırılmış **JSON** ve PDF olarak yazdırılabilir **HTML** raporu + tek tıkla kayıt ve kanıt fotoğrafı temizleme.

---

## Gereksinimler ve Çalıştırma

### Seçenek A: Tek Dosya `.exe` (Son Kullanıcı)
- Windows 10/11 (x64) ve webcam.
- `AkilliDurusAnalizi.exe` dosyasına çift tıklayarak ek kurulum olmadan çalıştırabilirsiniz.

### Seçenek B: Kaynak Koddan (Visual Studio Insiders / .NET 11 SDK)
```powershell
git clone https://github.com/mehmetdemrr58/Durus-pozisyon.git
cd Durus-pozisyon
dotnet build AkilliDurusAnalizi.csproj -c Release
dotnet run --project AkilliDurusAnalizi.csproj -c Release
```
Visual Studio 18 (Insiders) ile `AkilliDurusAnalizi.sln` dosyasını açıp **F5** ile de başlatabilirsiniz.

### Varsayılan Admin Hesabı
| Alan | Değer |
|---|---|
| Ad Soyad | `Admin` |
| E-Posta | `Admin@gmail.com` |
| Şifre | `Admin` |

---

## Proje Yapısı
```text
AkilliDurusAnalizi/
├── AkilliDurusAnalizi.sln
├── AkilliDurusAnalizi.csproj
├── Program.cs                        # Uygulama giriş noktası & giriş/çıkış döngüsü
├── Controls/
│   ├── SkeletonCanvasPanel.cs        # 2D dijital ikiz iskelet çizimi
│   └── TrendChartPanel.cs            # Admin gelişim/trend çizgi grafiği
├── Forms/
│   ├── LoginForm.cs                  # Giriş Yap / Kayıt Ol ekranı
│   └── MainForm.cs                   # Ana panel, Duruş Koçu, Admin & dışa aktarma
├── Services/
│   ├── DatabaseService.cs            # SQLite, PBKDF2-SHA256, CRUD, CSV/JSON/HTML
│   └── YoloPoseEngine.cs             # YOLO11n-Pose ONNX çıkarım & açı analizi
├── Models/
│   └── yolo11n-pose.onnx             # Yerel poz tahmin modeli (COCO-17)
├── AkilliDurusAnalizi.Tests/
│   ├── AkilliDurusAnalizi.Tests.csproj
│   └── CoreTests.cs                  # xUnit birim testleri (5/5)
└── docs/
    ├── PROJE_RAPORU.md               # Kapsamlı proje raporu
    ├── KULLANIM_KILAVUZU.md          # Ekran görüntülü kullanım kılavuzu
    └── images/                       # Arayüz ekran görüntüleri
```

## Dokümantasyon
- [Proje Raporu](docs/PROJE_RAPORU.md)
- [Kullanım Kılavuzu](docs/KULLANIM_KILAVUZU.md)

## Ekran Görüntüleri
### Canlı Analiz, 2D İskelet ve Duruş Koçu
![Canlı Analiz](docs/images/Arayuz_1_Canli_Analiz.png)

### Geçmiş Kayıtlar ve Gelişim Trend Grafiği (Admin)
![Geçmiş Kayıtlar ve Trend Grafiği](docs/images/Arayuz_2_Gecmis_Ve_Trend.png)

## Otomatik Testler
```powershell
dotnet test AkilliDurusAnalizi.Tests\AkilliDurusAnalizi.Tests.csproj -c Release
```

## Sürüm Geçmişi
- `v1.0.0` — İlk kararlı sürüm (YOLO11n-Pose ONNX, Duruş Koçu, Trend Grafiği, Kanıt Fotoğrafı, Admin Kullanıcı Yönetimi, CSV/JSON/HTML raporlama).
