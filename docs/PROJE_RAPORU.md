# Akıllı Duruş Analizi — Proje Raporu

**Sürüm:** `1.0.0`  
**Platform:** Windows 10/11 (x64) · C# .NET 11 WinForms  
**Yapay Zeka Modeli:** Ultralytics YOLO11n-Pose (`ONNX Runtime`, COCO-17)  
**Veritabanı:** SQLite (`Microsoft.Data.Sqlite`)  
**Kaynak Kod:** https://github.com/mehmetdemrr58/Durus-pozisyon

---

## 1. Proje Seçimi ve Planlama

### 1.1 Problem Tanımı
Bilgisayar başında uzun süre çalışan öğrenciler ve ofis çalışanları, fark etmeden başlarını öne eğmekte (forward head posture), omuzlarını asimetrik tutmakta ve kamburlaşmaktadır. Bu durum boyun, sırt ve bel ağrılarına, verimlilik kaybına ve uzun vadede kas-iskelet sistemi rahatsızlıklarına yol açar.

### 1.2 SMART Hedef
> *"Webcam üzerinden çalışan, YOLO11n-Pose yapay zeka modeliyle 17 vücut eklemini gerçek zamanlı analiz edip öne baş düşmesini ve omuz dengesizliğini tespit eden, sonuçları SQLite veritabanına kaydeden ve Admin paneliyle raporlayan bir C# .NET masaüstü uygulamasını tek dosya EXE olarak teslim etmek."*

- **Belirli (Specific):** Boyun eğimi, öne baş düşmesi, omuz dengesi, gövde duruşu ve el seviyesi analizi.
- **Ölçülebilir (Measurable):** 0–100 arası genel ve alt puanlar, derece cinsinden ortalama açılar, 20 saniyelik test kayıtları.
- **Ulaşılabilir (Achievable):** Açık kaynak YOLO11n-Pose ONNX modeli ve standart webcam ile donanım maliyeti olmadan çalışır.
- **İlgili (Relevant):** Bilgisayar başı İSG ve ergonomi problemini doğrudan çözer.
- **Süreli (Time-bound):** Planlama, analiz, tasarım, kodlama, test ve dokümantasyon aşamaları tamamlanarak `v1.0.0` olarak teslim edilmiştir.

### 1.3 Fizibilite (Yapılabilirlik)
- **Teknik:** .NET 11 SDK, Visual Studio 18 (Insiders), `Microsoft.ML.OnnxRuntime`, `OpenCvSharp4` ve `Microsoft.Data.Sqlite` kütüphaneleri standart bir CPU üzerinde akıcı çalışmaktadır. GPU zorunluluğu yoktur.
- **Maliyet:** Kullanılan tüm yazılım ve kütüphaneler ücretsiz/açık kaynaklıdır; ek sunucu veya bulut API maliyeti yoktur (tamamen yerel çalışır).
- **Süre:** Modüler katmanlı mimari (`Forms`, `Controls`, `Services`, `Models`) sayesinde hızlı geliştirilmiş ve doğrulanmıştır.

### 1.4 Paydaşlar ve Kapsam
- **Paydaşlar:** Son kullanıcı (öğrenci/çalışan), sistem yöneticisi (Admin), geliştirici.
- **Kapsam Dahilinde:** Giriş/kayıt, rol tabanlı yetkilendirme, canlı YOLO Pose analizi, öne baş düşmesi tespiti, kişisel kalibrasyon, 20 sn test, kanıt fotoğrafı, Duruş Koçu (sesli + Windows bildirimi), trend grafiği, kullanıcı yönetimi, CSV/JSON/HTML dışa aktarma.
- **Kapsam Dışında:** Mobil uygulama, bulut sunucu senkronizasyonu, tıbbi teşhis (uygulama ergonomik farkındalık ve uyarı aracıdır).

---

## 2. Gereksinim Analizi

### 2.1 İşlevsel ve İşlevsel Olmayan Gereksinimler
| Kod | Tür | Gereksinim |
|---|---|---|
| FR-01 | İşlevsel | Kullanıcı `Ad Soyad`, `E-Posta` ve `Şifre` ile kayıt olabilir; ardından `Giriş Yap` ile oturum açar. |
| FR-02 | İşlevsel | Uygulama kameradan gelen görüntüde YOLO11n-Pose ile 17 eklemi tespit edip iskelet çizer. |
| FR-03 | İşlevsel | Yana eğime ek olarak öne baş düşmesini (`verticalNeckRatio`, `earPitchRatio`) tespit eder. |
| FR-04 | İşlevsel | `Kalibrasyon Yap` ile 12 karelik kişisel dik oturuş referansı alınır. |
| FR-05 | İşlevsel | `Testi Başlat` ile 20 saniyelik test yapılır; ortalama puanlar ve en düşük puanlı kanıt fotoğrafı veritabanına kaydedilir. |
| FR-06 | İşlevsel | `Duruş Koçu` açıkken 3 saniye üst üste kötü duruşta (< 70 puan) sesli ve görsel bildirim verilir. |
| FR-07 | İşlevsel | Yalnızca Admin geçmiş kayıtları, trend grafiğini, kullanıcı yönetimini görebilir ve CSV/JSON/HTML raporu indirebilir. |
| NFR-01 | İşlevsel Olmayan | **Güvenlik:** Parolalar düz metin tutulmaz; PBKDF2-HMAC-SHA256 + 16-byte rastgele tuz (salt) ile özetlenir. |
| NFR-02 | İşlevsel Olmayan | **Güvenlik:** Tüm SQL sorguları parametreli çalıştırılarak SQL enjeksiyonu engellenir. |
| NFR-03 | İşlevsel Olmayan | **Performans:** Kamera ve ONNX çıkarımı arka plan `Task` üzerinde çalışarak arayüzün donmasını engeller. |
| NFR-04 | İşlevsel Olmayan | **Gizlilik:** Görüntüler internete gönderilmez; yalnızca yerel bilgisayarda işlenir. |
| NFR-05 | İşlevsel Olmayan | **Kullanılabilirlik:** Koyu lacivert yüksek kontrastlı tema, anlaşılır Türkçe geri bildirimler ve renk kodlu durum rozetleri (`Yeşil / Sarı / Kırmızı`). |

### 2.2 Kullanıcı Hikâyeleri
- **Kullanıcı olarak**, kameram üzerinden 20 saniyelik duruş testi yapmak istiyorum; **böylece** duruş puanımı ve ergonomik önerileri görebilirim.
- **Kullanıcı olarak**, arka planda Duruş Koçu'nu açmak istiyorum; **böylece** fark etmeden öne eğildiğimde anında uyarı alabilirim.
- **Admin olarak**, tüm kullanıcıların geçmiş testlerini, gelişim grafiklerini ve kanıt fotoğraflarını inceleyip CSV/JSON/HTML olarak dışa aktarmak istiyorum; **böylece** ergonomi takibini raporlayabilirim.

### 2.3 MoSCoW Önceliklendirmesi
- **Olmalı (Must):** Giriş/Kayıt, YOLO Pose 17 eklem, öne baş düşmesi tespiti, SQLite kayıt, Admin yetkilendirmesi.
- **Olması İyi Olur (Should):** Kişisel kalibrasyon, Duruş Koçu uyarısı, Trend grafiği, Kanıt fotoğrafı, CSV/JSON/HTML dışa aktarma.
- **Olabilir (Could):** Video dosyasından analiz (`.mp4`), 30–45 dakikalık mola hatırlatıcısı.
- **Bu Sürümde Olmayacak (Won't):** Bulut senkronizasyonu, mobil istemci, çoklu kişi aynı anda skorlama.

---

## 3. Yabancı Kaynak Araştırması ve İSG

### 3.1 Kaynak Araştırması
| Kaynak Türü | Kullanılan Kaynak | Kullanım Amacı |
|---|---|---|
| Resmî Belge | Ultralytics YOLO Docs (YOLO11-Pose) | `[1, 56, 8400]` çıkış tensörü ve COCO-17 eklem indeksleri |
| Resmî Belge | Microsoft .NET & ONNX Runtime Docs | `InferenceSession`, `DenseTensor`, WinForms ve Single-File Publish |
| Kod Deposu | OpenCvSharp GitHub (açık kaynak lisansı incelenerek) | `VideoCapture`, `Mat`, `BitmapConverter`, çizim araçları |
| Akademik / Ergonomi | Google Akademik & IEEE Xplore | İleri baş duruşu (Forward Head Posture) ve ekran başı ergonomi açıları |

### 3.2 İş Sağlığı ve Güvenliği (İSG — 6331 Sayılı Kanun)
- **Bilgisayar Başı Ergonomi:** Ekranın üst kenarı göz hizasında, sırt destekli, dirsekler ~90° olmalıdır.
- **20-20-20 Kuralı:** Her 20 dakikada bir, 20 fit (~6 metre) uzağa 20 saniye bakılarak göz dinlendirilir.
- **Elektrik Güvenliği:** Cihazlara ıslak elle dokunulmaz, çoklu priz aşırı yüklenmez; acil durum numarası `112`'dir.

| Tehlike | Risk | Olasılık (1–5) | Şiddet (1–5) | Risk Puanı | Önlem |
|---|---|---|---|---|---|
| Uzun süre öne eğik oturma | Boyun/bel kas-iskelet rahatsızlığı | 4 | 4 | **16** | Duruş Koçu uyarısı + ergonomik oturuş |
| Ekrana uzun süre aralıksız bakma | Göz yorgunluğu ve baş ağrısı | 4 | 2 | **8** | 20-20-20 kuralı |
| Dağınık/açık güç kablosu | Takılma veya elektrik tehlikesi | 2 | 4 | **8** | Kablo düzenleyici ve kuru ortam |

---

## 4. Algoritma ve İş Akışı Tasarımı

### 4.1 İş Akışı
```mermaid
flowchart LR
    A["Kullanıcı Girişi (LoginForm)"] --> B["Canlı Kamera Akışı (OpenCvSharp)"]
    B --> C["YOLO11n-Pose ONNX (17 Eklem)"]
    C --> D["Açı & Öne Eğilme Hesabı + EMA"]
    D --> E["2D Dijital İkiz & Puanlama"]
    E --> F{"Test Aktif mi?"}
    F -- "Evet (20 sn)" --> G["Ortalama + En Kötü Kare Kaydı (SQLite)"]
    F -- "Hayır" --> H{"Duruş Koçu Açık mı?"}
    H -- "3 sn Kötü Duruş" --> I["Sesli & Windows Bildirim Uyarısı"]
    G --> J["Admin Paneli (Trend, Kullanıcı, CSV/JSON/HTML)"]
```

### 4.2 Sözde Kod — Duruş Puanlama ve Öne Baş Düşmesi
```text
BAŞLA
  OKU kameraKaresi
  eklemler = YOLO11nPoseCalistir(kameraKaresi)
  EĞER solOmuz.guven < 0.30 VEYA sağOmuz.guven < 0.30 İSE
      YAZ "Omuzlar Görünmüyor"
      DÖN
  EĞER SONU

  omuzOrta = (solOmuz + sağOmuz) / 2
  omuzGenislik = mesafe(solOmuz, sağOmuz)
  basEgimi = MAKS(YataydanAci(solGöz, sağGöz), YataydanAci(solKulak, sağKulak))
  yanBoyunAcisi = MAKS(DikeydenAci(omuzOrta, basNoktasi), basEgimi * 1.15)
  dikeyOran = (omuzOrta.y - burun.y) / omuzGenislik
  oneEgimAcisi = MAKS(0, (0.54 - dikeyOran) * 145)

  EĞER kulaklar ve burun görünüyorsa İSE
      kulakOrani = (burun.y - kulakOrta.y) / omuzGenislik
      EĞER kulakOrani > 0.08 İSE
          oneEgimAcisi = MAKS(oneEgimAcisi, (kulakOrani - 0.08) * 145)
      EĞER SONU
  EĞER SONU

  boyunAcisi = KAREKÖK(yanBoyunAcisi² + oneEgimAcisi²)
  omuzAcisi = YataydanAci(solOmuz, sağOmuz)

  EĞER kalibreEdildi İSE
      boyun, omuz, gövde, basEgimi ve dikeyOran değerlerinden kişisel referansı çıkar
  EĞER SONU

  agirlikliPuan = boyunPuan*0.40 + omuzPuan*0.25 + govdePuan*0.25 + elPuan*0.10
  enKotuEksen = MİN(boyunPuan, omuzPuan, govdePuan)
  genelPuan = MİN(agirlikliPuan, enKotuEksen + 15)
  EĞER genelPuan >= 80 İSE durum = "İYİ, DİK DURUŞ"
  DEĞİLSE EĞER genelPuan >= 55 İSE durum = "DİKKAT EDİLMELİ"
  DEĞİLSE durum = "KÖTÜ DURUŞ"
  EĞER SONU
BİTİR
```

---

## 5. Veritabanı Tasarımı ve Güvenlik

### 5.1 ER Diyagramı (Kavramsal Model)
```mermaid
erDiagram
    USERS ||--o{ TEST_RECORDS : "yapar (1-N)"
    USERS {
        int id PK
        string full_name
        string email UK
        string password_hash
        string role
        string created_at
    }
    TEST_RECORDS {
        int id PK
        int user_id FK
        string full_name
        string created_at
        int duration_sec
        int overall_score
        string status_label
        int neck_score
        int shoulder_score
        int posture_score
        int hand_score
        real avg_neck_angle
        real avg_shoulder_angle
        real avg_spine_angle
        int calibrated
        string notes
        string snapshot_path
    }
```

### 5.2 Normalizasyon
- **1NF:** Her sütun tek (atomik) değer içerir; tekrar eden grup yoktur.
- **2NF:** Tüm tablolar tekil `id` birincil anahtarına sahiptir; anahtar dışı alanlar anahtarın tamamına bağlıdır.
- **3NF:** Kullanıcı ve test kayıtları ayrı tablolara bölünerek `user_id` yabancı anahtarı (`FOREIGN KEY ... ON DELETE CASCADE`) ile ilişkilendirilmiştir.

### 5.3 SQL CRUD Örnekleri
- **Create:** `INSERT INTO test_records (...) VALUES ($uid, $name, ...);`
- **Read:** `SELECT * FROM test_records ORDER BY id DESC;`
- **Update:** `UPDATE users SET role = $role WHERE id = $id;`
- **Delete:** `DELETE FROM test_records WHERE id = $id;` (`WHERE` koşulu unutulmaz.)

### 5.4 Güvenlik Önlemleri
- **Kimlik Doğrulama (Authentication):** Kullanıcı e-posta/kullanıcı adı ve şifreyle doğrulanır.
- **Yetkilendirme (Authorization):** `IsAdmin` kontrolü hem arayüzde (menü gizleme) hem de tüm hassas metotlarda (`ExportCsv`, `ExportJson`, `ExportHtml`, `DeleteSelectedRecord`, `ClearAllRecords`, kullanıcı yönetimi) uygulanır.
- **Parola Güvenliği:** `Rfc2898DeriveBytes.Pbkdf2` (SHA-256, 120.000 iterasyon, 16-byte rastgele salt) + `CryptographicOperations.FixedTimeEquals`.
- **SQL Enjeksiyon Koruması:** Tüm sorgular `$param` parametreli çalışır.

---

## 6. Yazılım Test Süreçleri, Hata Ayıklama ve Optimizasyon

### 6.1 Otomatik Birim Testleri (`AkilliDurusAnalizi.Tests`)
`dotnet test` ile çalışan **5/5 başarılı xUnit testi** (`CoreTests.cs`):
- Varsayılan Admin doğrulaması ve hatalı şifre reddi
- Kullanıcı kayıt validasyonu (boş ad, geçersiz e-posta, kısa şifre, mükerrer e-posta)
- Test kaydı CRUD, Admin/Kullanıcı rol filtreleme ve `CSV` / `JSON` / `HTML` dışa aktarma
- `YoloPoseEngine.AngleFromVertical` ve `HorizontalTilt` açı hesap doğrulamaları

### 6.2 Sınır Değer Analizi (Duruş Puanı ve Eşikler)
| Test Girdisi | Beklenen Sonuç | Neden Seçildi? |
|---|---|---|
| `overallScore = 80` | `İYİ, DİK DURUŞ` (Yeşil) | İyi duruş alt sınır değeri |
| `overallScore = 79` | `DİKKAT EDİLMELİ` (Sarı) | İyi sınırının hemen altı |
| `overallScore = 55` | `DİKKAT EDİLMELİ` (Sarı) | Uyarı alt sınır değeri |
| `overallScore = 54` | `KÖTÜ DURUŞ` (Kırmızı) | Kötü duruş üst sınır değeri |
| Öne baş düşmesi (`dikeyOran = 0.08`) | Yüksek boyun açısı, kırmızı/sarı uyarı | Ön kamera kör noktası testi |
| Admin dışı kullanıcı dışa aktarma | Erişim engellendi / sekme gizli | Yetkilendirme testi |

### 6.3 Tespit Edilip Çözülen Gerçek Hatalar (Debugging)
1. **Çalışma Zamanı Hatası (`SQLite Error 19: UNIQUE constraint failed: users.email`):** Eski `Admin` kaydı ve mevcut `admin@gmail.com` çakışıyordu; `SeedDefaultAdmin` önce e-posta kontrolü yapacak şekilde düzeltildi.
2. **Mantık Hatası (Öne eğilince `Boyun: 2 deg` göstermesi):** Sadece X ekseni yana eğim ölçülüyordu; `verticalNeckRatio` ve `earPitchRatio` eklenerek öne baş düşmesi yakalandı.
3. **Arayüz Yerleşim Hatası:** `DockStyle.Fill` nedeniyle `Kayıtları Temizle / Dışa Aktar` sayfasındaki butonların üst üste binmesi `DockStyle.None` ile giderildi; sol menü genişliği `255px` yapılarak yazı taşması önlendi.

### 6.4 Optimizasyon
- ONNX Runtime grafik optimizasyonu: `GraphOptimizationLevel.ORT_ENABLE_ALL`.
- EMA (`alpha = 0.35`) yumuşatma ile eklem titreşiminin engellenmesi.
- Arayüz ve kamera/YOLO iş parçacıklarının ayrılması (`Task.Run` + `BeginInvoke`).
- Çift tamponlu (`OptimizedDoubleBuffer`) özel GDI+ çizim kontrolleri (`SkeletonCanvasPanel`, `TrendChartPanel`).

---

## 7. Sürüm Kontrolü, Kalite ve Bakım

- **Git & GitHub:** Tüm sürümler `main` dalında düzenli commit mesajlarıyla yönetilmiştir (`bin/`, `obj/`, `.vs/`, `*.db` dosyaları `.gitignore` ile hariç tutulmuştur).
- **Kalite Güvencesi (QA) & Kontrol (QC):** Katmanlı dosya yapısı, tek dosya derleme testi, çalışma zamanı doğrulaması ve gerçek kamera geri bildirimi ile iteratif düzeltme.
- **Bakım Türleri:** Düzeltici (UNIQUE hatası, yerleşim), Uyarlayıcı (.NET 11 & tek dosya EXE), İyileştirici (Duruş Koçu, Trend Grafiği, Kanıt Fotoğrafı, Kullanıcı Yönetimi), Önleyici (EMA yumuşatma, PBKDF2-SHA256, parametreli SQL).
- **Sürümleme (SemVer):** `1.0.0` (1 ana sürüm, 0 küçük sürüm, 0 yama).
