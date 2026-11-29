# Yapılacaklar

Son güncelleme: 25 Kasım 2026. Son sürüm: **v1.3.10** (`main` = `79a48f2`).
Proje özeti: [docs/OZET.md](docs/OZET.md) · Tasarım: [docs/TASARIM.md](docs/TASARIM.md) · Güvenlik ve imza: [docs/GUVENLIK.md](docs/GUVENLIK.md) · Mağazalar: [docs/YAYIN.md](docs/YAYIN.md)

## 0. Yarım kalan iş (29 Kasım, dal `mobil-duzeltmeler`)

Yapıldı, masaüstü ve Android derleniyor:
- Hayvan isimleri hesaba kaydediliyor (Supabase `animal_names` tablosu kuruldu; `supabase/animal_names.sql`). İki cihazla denenmedi.
- README güncellendi.
- Android bildirim izni doğrudan Android'den isteniyor (eskisi soruyu hiç göstermiyordu; telefonda izin `granted=false` idi). Deneme uygulamasında doğrulandı.
- İstatistik ve Geçmiş alt çubuktan kalktı, Ayarlar'ın en üstünden açılıyor (geri tuşu Ayarlar'a döner). Telefonda görüldü.
- Bildirim tasarımı: kendi zemini kaldırıldı (Android 12+ kutu içinde kutu gösteriyordu). **Telefonda henüz bakılmadı.**
- Widget: büyük güneş saat tasarımı (gökyüzü zemin, süre güneşin içinde). **Telefonda henüz bakılmadı.**

Sırada:
- [x] **Kart açıkken arka planın griye dönmesi** (29 Kasım): sebep gölge değil, karartma katmanı. `BoxView` yarı saydam rengi Android'de opak gri çiziyordu; `ShowOverlay`'de `Grid` zeminine çevrildi. Kadran ve ödül kartında telefonda doğrulandı.
- [x] Widget telefonda görüldü (29 Kasım): 4x2'de güneş çok büyüktü, durdur düğmesi kırpılıyor ve "Odaklanıyorsun" kesiliyordu. Güneş artık sağ sütuna en az 120dp bırakacak kadar küçülüyor (`TimerWidget.cs`, `widget_timer.xml`). **Düzeltilmiş hali telefona kuruldu, henüz bakılmadı.**
- [ ] Bildirimi deneme uygulamasında görsel kontrol et (kutu içinde kutu gitti mi?).

Deneme düzeni: Mobil artık bu bilgisayarda derleniyor (.NET 10: `%LOCALAPPDATA%\dotnet10\dotnet.exe`, Android API 36 kurulu).
Kaynak `C:\fsb_widget`'a kopyalanıp şu kimlikle derlenir: `-p:ApplicationId=com.puelvo.flowstate.dev "-p:ApplicationTitle=Flow State Dev" -p:EmbedAssembliesIntoApk=true -p:RuntimeIdentifier=android-arm64`.
Telefona "Flow State Dev" olarak kurulur, asıl uygulamaya dokunmaz. Telefon USB hata ayıklamayla bağlıyken, kullanıcı telefonu kullanmıyorken dene.

## 1. Önce denenecekler (v1.3.10, gerçek cihazda henüz denenmedi)

**Telefon**
- [ ] v1.3.8 ya da v1.3.9'un üstüne kaldırmadan kuruluyor mu?
- [ ] Geri sayım dolunca: "Akışta Kal" ve "Bitir ve Kutla" çıkıyor mu, ikisi de doğru kaydediyor mu?
- [ ] Ekran kapalıyken ve uygulama arkadayken bildirim zamanında geliyor mu, düğmeleri çalışıyor mu?
- [ ] 5 dakika cevap verilmezse oturum hedef süreyle bitiyor mu?
- [ ] Widget ve süren bildirim, süre dolunca doğru görünüyor mu?
- [ ] Kronometre / geri sayım seçicisi güneşin yanında rahat duruyor mu?
- [ ] Tema renkleri ortalı mı, ilk renk kırpılmadan görünüyor mu?
- [ ] Bahçe akıcı mı; hayvan sürükleme, çift dokunup isim verme, market, koyu tema çalışıyor mu?

**Masaüstü**
- [ ] Süre dolunca çalan çanın sesi hoş mu, yüksekliği uygun mu?
- [ ] Sessiz Bakış şeridi: sürükleme, hatırlama, her zaman üstte düğmesi
- [ ] Ayarlar → Şifre değiştir (gerçek Supabase ile ilk deneme; önce çıkış yapma)
- [ ] Hayvanları fareyle sürükleme

## 2. Sıradaki işler

- [ ] **Hayvan yürüyüşleri:** zebra ve zürafa geldi (29 Kasım, 9 kare). Filin gerçek yürüyüş kareleri hâlâ yok (iki poz ve zıplama).
- [ ] **`tools/SpriteGen`'i GitHub'a yedekle:** dört kaynak dosyanın tek kopyası bilgisayarda.
- [x] **Hayvan isimlerinin senkronu** (29 Kasım)
- [ ] **Şifremi unuttum** (masaüstü ve Android).
- [x] README güncellendi (29 Kasım)
- [ ] GitHub'daki eski dalları temizle (`tasarim-ekran-goruntuleri`, `claude/*`, `feature/*`); silmeden önce sor.

## 3. Karar bekleyen fikirler

- [ ] Pomodoro döngüsü (25/5; molada hayvanlar oynar, mola bitince jeep kalkar)
- [ ] Arkadaşlar bahçede (o an çalışan arkadaşın gezgini yolunda belirir)
- [ ] Haftalık kartpostal (bahçenin paylaşılabilir görseli)
- [ ] Seri ağacı ödülleri (7, 14, 30 günde satın alınamayan süsler) ve günün eşiğini 1 dakikadan 10 dakikaya çıkarma
- [ ] Seri koruma kalkanı (ancak seri ödülleri geldikten sonra anlamlı)
- [ ] İkinci harita ve yeni hayvanlar (market bitince jetonun kullanım yeri kalmıyor)
- [ ] Ortam sesleri
- [ ] Oturum başında kısa niyet yazma
- Açık soru: altı aydır kullanan biri arkadaşına telefonunu uzattığında ne gösteriyor olsun? (Yönü bu belirler.)

## 4. Mağazaya çıkmadan şart olanlar (ayrıntı: docs/YAYIN.md)

- [ ] Şifremi unuttum
- [ ] Uygulamadan ve web'den hesap silme
- [ ] Gizlilik politikası (herkese açık adres)
- [ ] Sosyalde bildirme / engelleme
- [ ] Mağaza görselleri ve metinleri
- [ ] Play: en az 12 testçi, 14 gün kapalı test
- [ ] Windows: Microsoft Store paketi (imzasız exe'deki SmartScreen uyarısını çözer)
- [ ] `flowstate.keystore` ve şifresinin yedeği alındı mı? (kaybolursa Android uygulaması güncellenemez)

## 5. İleride

- [ ] **Uygulama tanıtım turu (tutorial):** ilk açılışta kısa tur: çalışmayı başlatma / bitirme, geri sayım ve akışta kalma, jeton ve market, dostlar ve isim verme, senkron. Masaüstü ve Android. Acelesi yok.

## Çalışma kuralları

- Commit ve push yalnızca kullanıcı isteyince. `main`'e push otomatik olarak yeni sürüm (APK ve exe) yayımlar.
- `tools/SpriteGen` şimdilik commit'e katılmaz. İmza anahtarı ve şifreler depoya girmez.
- Uygulamayı denerken gerçek hesaba örnek veri yazma: yalıtılmış kopya kullan (geçici veri klasörü, sahte sunucu adresi).
- Günlük hedef özelliğini ve güneşin altına teşvik yazısını yeniden ekleme. Ortak düğme barı ve sahneyi kapatan büyük arayüz istenmiyor.
- Android'i yerelde derlemek için kaynağı ASCII yollu bir klasöre kopyala (`Masaüstü` yolundaki ü derlemeyi bozar).
