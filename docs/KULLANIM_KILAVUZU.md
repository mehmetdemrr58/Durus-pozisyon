# Akıllı Duruş Analizi — Kullanım Kılavuzu

## 1. Uygulamayı Başlatma
- **Masaüstü EXE:** `AkilliDurusAnalizi.exe` dosyasına çift tıklayın.
- İlk açılışta `Data\posture_app.db` veritabanı otomatik oluşturulur.
- **Varsayılan Admin Girişi:**
  - E-Posta: `Admin@gmail.com`
  - Şifre: `Admin`

## 2. Kayıt Olma ve Giriş Yapma
1. Yeni kullanıcı için **Ad Soyad**, geçerli **E-Posta** (`@` içermeli) ve en az 4 karakterli **Şifre** girin.
2. **Kayıt Ol** butonuna tıklayın. Yeşil onay mesajı görünür (otomatik giriş yapılmaz).
3. Ardından **Giriş Yap** butonuna tıklayarak uygulamaya girin.

## 3. Canlı Analiz, Kalibrasyon ve Test
1. Kameranızın karşısına dik şekilde oturun; başınız ve iki omzunuz çerçevede net görünmelidir.
2. **Kalibrasyon Yap** butonuna basın. 12 kare boyunca dik oturuşunuz örneklenir ve üstte **`Kalibre Edildi ✓`** yazar.
3. **Testi Başlat** butonuna basın. 20 saniyelik geri sayım başlar.
4. Test bittiğinde ortalama puanlarınız ve en düşük puanlı anın **iskelet kanıt fotoğrafı** veritabanına kaydedilir.

![Canlı Analiz Ekranı](images/Arayuz_1_Canli_Analiz.png)

## 4. Anlık Duruş Koçu
1. Üst çubuğun solundaki **`Duruş Koçu: Kapalı`** butonuna tıklayın; yeşil **`Duruş Koçu: Açık`** olur.
2. Test başlatmadan arka planda çalışır.
3. Duruşunuz **3 saniye kesintisiz** şekilde bozulursa (< 70 puan) sesli uyarı (çift bip), ekran içi kırmızı uyarı banner'ı ve Windows bildirimi alırsınız (10 sn bekleme süreli).

## 5. Admin Özellikleri (Yalnızca `Admin` Rolü)
- **Geçmiş Kayıtlar:** Tüm kullanıcıların testlerini listeler ve üstte **Gelişim & Trend Grafiği** gösterir. Bir satıra çift tıklayarak **Sonuç Detayı** (ve kanıt fotoğrafı) ekranını açabilirsiniz.

![Geçmiş Kayıtlar ve Trend Grafiği](images/Arayuz_2_Gecmis_Ve_Trend.png)
- **Sonuç Detayı:** Genel/alt puanlar, ortalama açılar, ergonomik öneriler ve en düşük duruş anına ait iskelet kanıt fotoğrafını gösterir.
- **Kayıtları Temizle / Dışa Aktar:**
  - Özet kartlarda toplam test, ortalama ve en yüksek puan yer alır.
  - **CSV (Excel)**, **JSON Raporu** veya **HTML / PDF Raporu** olarak dışa aktarabilirsiniz (HTML dosyasını tarayıcıda açıp `Ctrl + P` ile PDF kaydedin).
  - **Tüm Test Kayıtlarını ve Kanıt Fotoğraflarını Temizle** butonu veritabanındaki test kayıtlarını ve `Data\Snapshots\` fotoğraflarını kalıcı olarak siler.
- **Kullanıcı Yönetimi:** Kullanıcıları listeleme, **Rol Değiştir** (`Admin` / `Kullanıcı`), **Şifre Sıfırla** ve **Kullanıcıyı Sil** (kendi aktif hesabınızı silemez/düşüremezsiniz).

## 6. Sık Karşılaşılan Sorunlar
- **"Kamera Bulunamadı" hatası:** Windows Kamera Gizlilik Ayarları'ndan masaüstü uygulamalarının kamera erişimine izin verin ve kamerayı kullanan başka bir uygulamayı kapatın.
- **"Omuzlar Görünmüyor" uyarısı:** Kameradan biraz geriye oturun; iki omzunuzun da kadraj içinde olduğundan emin olun.
- **Puan düşük görünüyor:** Dik oturup **Kalibrasyon Yap** butonuna tekrar basın; ortam ışığının yüzünüzü net aydınlattığından emin olun.
