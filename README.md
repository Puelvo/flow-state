# Flow State

Ders çalışma süresi takip uygulaması: Windows (WPF, .NET 9) + Android (MAUI), Supabase ile senkron.

## Kurulum
GitHub deposunun **Releases** bölümünden en son sürümü aç:
- **Windows:** `FlowState-Windows.exe` dosyasını indirip çift tıkla. .NET kurulumu gerekmez.
- **Android:** `FlowState.apk` dosyasını telefona indirip kur. İlk kurulumda "bilinmeyen kaynaklardan yüklemeye izin ver" açılmalı.

İndirilen dosyayı doğrulamak, güvenlik uyarıları ve imzalama: [docs/GUVENLIK.md](docs/GUVENLIK.md). Mağazalara çıkış: [docs/YAYIN.md](docs/YAYIN.md).

## Özellikler
- **Çalış ekranı:** tam ekran canlı piksel bahçe. Gökyüzündeki **güneş saat** ortada ders adını, süreyi ve durumu gösterir; çevresindeki 60 ışın dolarak ilerler (kronometrede her ışın bir dakika, her saat bir tur). Gece güneşin yerini ay alır. Bahçe vakti saate göre değişir ya da sabitlenir.
- **Kronometre / geri sayım:** seçici güneşin yanında durur, oturum başlayınca gizlenir. Geri sayımda süre çevrilen kadranla seçilir (en fazla 2 saat).
- **Süre dolunca:** çan çalar, **Akışta Kal** (süre işlemeye devam eder) ya da **Bitir ve Kutla** seçilir. 5 dakika cevap verilmezse oturum hedef süreyle biter. Telefonda bu seçim bildirimden de yapılır.
- **Gezgin ve jeep:** çalışma başlayınca gezgin kırmızı jeep'e biner, patikada gezer; molada durur. Oturum bitince iner, hayvanlar etrafına toplanıp kutlar.
- **Jeton ve market:** jeton yalnızca oturum bitince gelir. Markette dostlar (zebra, zürafa, gergedan, fil, aslan) ve süsler (çit, çiçekler, tabela, kamp ateşi, çadır, salıncak) satın alınır.
- **Dostlar ve isimler:** her hayvanın sevimli bir adı vardır; çift tıklayarak (telefonda çift dokunarak) değiştirilir. İsimler hesaba kaydedilir ve tüm cihazlarda aynı görünür. Hayvanlar sürükle-bırak ile taşınır.
- **Nadir dostlar:** 45 dakikadan uzun oturumlar küçük bir şansla sahip olunan hayvanın altın ya da yavru hâlini getirir (10'luk koleksiyon).
- **Seri ağacı:** art arda çalışılan günlerle filizden meyveli ağaca büyür.
- **İstatistik:** gün / hafta / ay / toplam, seri, ders dağılımı, son 14 gün, 18 haftalık ısı haritası, günün saatleri.
- **Geçmiş:** oturum listesi, silme, CSV (Excel) dışa aktarma.
- **Sosyal:** kullanıcı adıyla arkadaşlık, arkadaşın o an çalışıp çalışmadığı, kodla katılınan odalar ve lider tablosu.
- **Masaüstü widget'ı:** küçük, üstte kalabilen pencere ya da ince **Sessiz Bakış** şeridi (sürüklenir, yerini hatırlar, "her zaman üstte" düğmesi var).
- **Android:** masaüstüyle aynı bahçe; çalışırken süren bildirim (duraklat / bitir), piksel bahçeli ana ekran widget'ı (4x2 önerilir, 4x1'e küçülür).
- **Görünüm:** tema rengi, açık / koyu tema.
- **Hesap ve senkron:** Supabase hesabıyla telefon ve bilgisayar aynı dersleri, oturumları, satın alımları ve hayvan isimlerini paylaşır; süren oturum da senkronlanır. Ayarlar'dan şifre değiştirilir. Veriler önce cihazda tutulur, internet yokken de çalışır.
- Veriler `%APPDATA%\FlowState\data.json` içinde saklanır; 15 sn'de bir otomatik kayıt, çökme olsa bile oturum kaybolmaz.

## Geliştirme
- Masaüstü: `dotnet run`, paketlemek için `dotnet publish -c Release -o dist`.
- Android: proje yolundaki Türkçe karakter (`Masaüstü`) aapt2'yi bozar. Kaynağı ASCII bir klasöre kopyala (bin/obj/dist/.git hariç), `Mobile` klasöründe şunu çalıştır:
  `dotnet publish -f net10.0-android -c Release -p:AndroidSdkDirectory=<Android SDK yolu>`
  Çıktı: `Mobile\bin\Release\net10.0-android\publish\com.puelvo.flowstate-Signed.apk` → `dist\FlowState.apk`.

## Supabase kurulumu (bir kez)
Supabase panelinde **SQL Editor**'e sırayla `supabase/zoo.sql`, `supabase/animal_names.sql`, `supabase/live_session.sql` ve `supabase/social.sql` içeriğini yapıştırıp çalıştır. Kurulmadıysa Sosyal sekmesi bunu söyler. Ders, oturum, satın alım ve isim tablolarında herkes yalnızca kendi satırlarını görür (RLS). Sosyal tablolara doğrudan erişim kapalıdır; her şey, çağıranın kim olduğunu ve arkadaş/üye olup olmadığını denetleyen fonksiyonlardan geçer. Çevrimiçi durumu, seans sürerken ~45 sn'de bir gönderilen sinyale dayanır; 5 dakika sinyal gelmezse kişi çevrimdışı görünür.
