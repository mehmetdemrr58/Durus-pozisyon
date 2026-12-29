# Akıllı Duruş Analizi — Sunum Akışı (5–7 Dakika)

> **Not:** Canlı demo sırasında internet veya kamera sorunu yaşanma ihtimaline karşı Masaüstündeki **`AkilliDurusAnalizi_Tanitim.mp4`** (40 sn, 1080p) yedek video olarak hazır tutulmalıdır.

## 1. Problem (≈ 45 saniye)
- *"Bilgisayar başında saatler geçirirken hepimiz fark etmeden başımızı öne eğiyoruz, omuzlarımız dengesizleşiyor ve kambur oturuyoruz."*
- *"Bu sorun boyun/bel ağrısına yol açıyor. Geleneksel yöntemlerde kişi duruşunun bozulduğunu ancak ağrı başlayınca fark ediyor."*

## 2. Çözüm (≈ 45 saniye)
- *"Bu yüzden ek sensör veya internet bağlantısı gerektirmeyen, tamamen yerel çalışan **Akıllı Duruş Analizi** masaüstü uygulamasını geliştirdik."*
- *"Uygulama standart bir web kamerasıyla 17 eklem noktasını takip ediyor, öne baş düşmesini yakalıyor, 20 saniyelik testler yapıyor ve arka planda **Duruş Koçu** olarak uyarıyor."*

## 3. Mimari ve Teknoloji (≈ 1 dakika)
- **Arayüz:** C# .NET 11 WinForms (`MainForm`, `LoginForm`, çift tamponlu `SkeletonCanvasPanel` ve `TrendChartPanel`).
- **Yapay Zeka:** Ultralytics **YOLO11n-Pose**, `ONNX Runtime` üzerinde CPU'da yerel çalışır (görüntü internete çıkmaz).
- **Veri & Güvenlik:** SQLite (`users`, `test_records`), **PBKDF2-SHA256 + 16-byte salt** parola özeti, **parametreli SQL** sorguları ve **Admin / Kullanıcı** rol ayrımı.

## 4. Canlı Gösterim / Demo (≈ 2 dakika)
1. **Tanıtım Videosu (isteğe bağlı açılış):** `AkilliDurusAnalizi_Tanitim.mp4` (40 sn).
2. **Giriş:** `Kayıt Ol` → onay mesajı → `Giriş Yap` (Admin: `Admin@gmail.com` / `Admin`).
3. **Kalibrasyon & Canlı Takip:** Dik oturup `Kalibrasyon Yap`, ardından başı öne eğip kırmızı/sarı uyarıyı ve açı artışını göster.
4. **Duruş Koçu:** Üst bardan `Duruş Koçu: Açık` yapıp 3 saniye kötü duruşta uyarı sesini, kırmızı banner'ı ve bildirimi göster.
5. **Admin Paneli:** `Geçmiş Kayıtlar` → Trend Grafiği → `Sonuç Detayı` (kanıt fotoğrafı) → `Kullanıcı Yönetimi` → `HTML / CSV` dışa aktarma.

## 5. Sonuç ve Öğrenilenler (≈ 45 saniye)
- *"**Öne eğilme problemi:** Başlangıçta sadece yana eğimi ölçüyorduk; gerçek testte başı doğrudan öne eğmenin gözden kaçtığını fark edip dikey burun/omuz oranı ve kulak eğimi ekledik."*
- *"**Veritabanı çakışması ve arayüz:** SQLite UNIQUE hatasını ve `DockStyle` yerleşim sorununu hata ayıklama ile çözdük; projeyi tek dosya EXE ve GitHub deposu olarak teslim ettik."*

## 6. Olası Soru-Cevap Hazırlığı
- **Görüntüler bir sunucuya gönderiliyor mu?** → Hayır. YOLO ONNX modeli ve SQLite veritabanı %100 yerel çalışır.
- **Şifreler nasıl saklanıyor?** → Düz metin saklanmaz; 16-byte rastgele tuz ile `PBKDF2-HMAC-SHA256` (120.000 iterasyon) olarak özetlenir.
- **Normal kullanıcı başka birinin kaydını veya raporu indirebilir mi?** → Hayır. Hem menüler gizlidir hem de metotlarda `IsAdmin` yetki kontrolü vardır.
- **İleride ne eklenebilir?** → Video dosyasından analiz (`.mp4`) ve 30–45 dakikalık mola hatırlatıcısı.
