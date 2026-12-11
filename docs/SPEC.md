# İplik şartnamesi (v1)

Windows masaüstü uygulaması: düz Markdown (`.md`) dosyalarından oluşan, birbirine `[[bağlantı]]` ile bağlı kişisel not ağı. Notlar kullanıcının seçtiği bir klasörde (**kasa**) düz dosya olarak durur; uygulama kapalıyken de Dosya Gezgini, başka bir editör veya Obsidian ile açılabilir. Yanında gelen **İplik MCP sunucusu**, Claude'un (Claude Code / Claude Desktop) aynı notları yerelde arayıp okumasını ve izin verilirse not yazmasını sağlar. Bu klasör (proje kökü) tek başına bir projedir.

## İşlev referansı
Obsidian / Logseq sınıfı yerel, bağlantılı not araçları. Sadece işlev; ad, simge, arayüz ve kod bize ait. Hedef "her şeyi yapan" değil, **açınca hemen yazmaya başlanan** sade bir araç: tek pencere, az ayar, hızlı yakalama.

### Kapsam dışı (v1)
Bulut/hesap eşitleme, ağ erişimi, eklenti sistemi, WYSIWYG zengin düzenleyici, tuval/beyaz tahta, PDF/resim düzenleme, not şifreleme, mobil, uygulama içi yapay zekâ (Claude yalnız MCP üzerinden bağlanır), çoklu kasa aynı anda (v1'de tek etkin kasa; ayarlardan değiştirilebilir).

## İş bölümü
- **Claude:** bu belgeler (`SPEC.md`, `PLAN.md`), çözüm iskeleti; istenirse `Iplik.Core` + `Iplik.Tests` + `docs/CONTRACT.md`.
- **Antigravity / Codex:** `Iplik.App` (WPF), `Iplik.Mcp` (MCP sunucusu), arayüz testleri, README ölçümleri, `docs/MANUEL-TEST.md`.

## Teknoloji
C# / .NET 8. Arayüz WPF. MCP sunucusu: resmî C# MCP SDK'sı (`ModelContextProtocol` NuGet paketi, en güncel kararlı sürüm), **yalnız stdio** taşıması. Markdown ayrıştırma: `Markdig` (yalnız okuma görünümü ve başlık/bağlantı çıkarımında yardımcı; bağlantı/etiket ayrıştırıcısı Core'da kendi kodumuz). Core WPF/Win32'ye bağımlı DEĞİL. Ağ ve telemetri YOK (MCP stdio dışında hiçbir soket açılmaz).

## Projeler
| Proje | Tür | Görev |
|---|---|---|
| `Iplik.Core` | net8.0 sınıf kitaplığı | Kasa okuma/yazma, ayrıştırma (başlık, `[[bağlantı]]`, `#etiket`, ön bilgi), dizin, arama, bağlantı grafiği, yeniden adlandırma planı, Kozmos yerleşimi, ayarlar |
| `Iplik.App` | net8.0-windows WPF | Ana pencere, hızlı yakalama, Kozmos görünümü, tepsi, ayarlar |
| `Iplik.Mcp` | net8.0 konsol | Claude için stdio MCP sunucusu; Core'u kullanır, App çalışmasa da çalışır |
| `Iplik.Tests` | xUnit | Core + Mcp testleri |
| `Iplik.App.Tests` | xUnit (STA) | ViewModel/arayüz testleri |

## Kasa ve dosya biçimi
1. **Kasa:** Herhangi bir klasör. İlk açılışta seçilir (varsayılan öneri `%UserProfile%\Documents\Iplik`). Var olan bir Obsidian kasası da seçilebilir; İplik onun `.obsidian` klasörüne dokunmaz.
2. **Not:** Kasadaki her `.md` dosyası bir nottur. Notun adı dosya adıdır (uzantısız). Alt klasörler serbesttir.
3. **Yok sayılanlar:** Nokta ile başlayan klasörler (`.git`, `.obsidian`, `.iplik`, `.trash`), `node_modules`, sembolik bağlantı/bağlantı noktası (reparse point) olan klasörler. Sembolik bağlantılar asla takip edilmez.
4. **Ön bilgi (frontmatter):** Dosya başında `---` ile çevrili YAML bloğu isteğe bağlıdır. v1'de okunan alanlar: `etiketler`/`tags` (liste veya virgüllü dizge), `takma`/`aliases` (bağlantı çözümünde ad yerine geçer), `claude` (`kapali` ise MCP bu notu hiç görmez). Bilinmeyen alanlar korunur, asla silinmez.
5. **Bağlantı sözdizimi (Obsidian uyumlu):** `[[Not]]`, `[[Not|görünen metin]]`, `[[Not#Başlık]]`, `[[klasör/Not]]`. Gömme `![[...]]` v1'de bağlantı gibi sayılır, içerik gömülmez. Standart Markdown bağlantısı `[metin](Not.md)` de kasa içi bir `.md` dosyasını gösteriyorsa bağlantı sayılır. Kod blokları (```` ``` ````) ve satır içi kod (`` ` ``) içindeki `[[...]]` ve `#...` YOK SAYILIR.
6. **Bağlantı çözümü:** Ad karşılaştırması Türkçe büyük/küçük harf duyarsızdır (`İ/i`, `I/ı` doğru eşlenir, kültürden bağımsız). Önce tam yol, sonra ad, sonra takma ad. Aynı adlı birden çok not varsa önce bağlantıyı veren notla aynı klasördeki, yoksa en kısa yollu not kazanır (Obsidian ile aynı); belirsizlik arayüzde uyarı ikonuyla gösterilir. Aksanlar ayırt edilir (`Çay` ≠ `Cay`), noktalı/noktasız i ailesi (`İ/I/ı/i`) edilmez. Ek dosya hedefleri (`.png`, `.pdf`…) not bağlantısı sayılmaz. Çözülemeyen bağlantı "hayalet not" olur: tıklanınca o adla not oluşturulur.
7. **Etiket:** `#etiket`, `#iç/içe` (harf, rakam, `_`, `-`, `/`; yalnız rakamdan oluşan `#123` etiket değildir; satır başındaki `# Başlık` etiket değildir).
8. **Kodlama:** UTF-8 (BOM'lu veya BOM'suz okunur; yazarken dosyanın mevcut biçimi ve satır sonu (`\r\n`/`\n`) korunur, yeni dosyalar BOM'suz UTF-8 + `\n`).

## Özellikler
1. **Ana pencere (tek pencere, üç bölge):**
   - **Sol:** Kasa ağacı (klasörler + notlar, sürükle-bırak ile taşıma), üstte filtre kutusu; altta "Etiketler" listesi (sayılarıyla).
   - **Orta:** Düzenleyici. Düz metin + hafif Markdown renklendirme (başlıklar büyük/kalın, `[[bağlantı]]` mavi ve `Ctrl+Tık` ile açılır, hayalet bağlantı soluk, `#etiket` renkli, kod blokları eş aralıklı). Üstte sekmeler (en çok 8 açık sekme; fazlası en eskiyi kapatır). `Ctrl+E` düzenleme ↔ okuma görünümü (Markdig ile render, salt okunur; onay kutuları tıklanabilir).
   - **Sağ (daraltılabilir):** **Geri bağlantılar** (bu nota bağlanan notlar, eşleşen satırın önizlemesiyle), **Bağlanmamış anmalar** (notun adı geçen ama bağlantı vermeyen notlar; tek tıkla `[[...]]`'e çevirme), **Giden bağlantılar**, **Başlıklar** (anahat; tıklayınca o başlığa gider).
2. **`[[` otomatik tamamlama:** `[[` yazılınca açılır; not adları ve takma adları bulanık + Türkçe duyarsız aranır; `Enter` seçer, `Esc` kapatır; yoksa "Yeni not: …" seçeneği. `#` için etiket tamamlama.
3. **Hızlı geçiş (`Ctrl+O`):** Not adında bulanık arama, son açılanlar üstte; `Enter` açar, `Ctrl+Enter` yeni sekmede, yoksa oluşturur.
4. **Tam metin arama (`Ctrl+Shift+F`):** Türkçe aksan/harf duyarsız (`sut cay` → `Süt ve Çay`), tüm terimler (VE), `"tam ifade"`, `etiket:proje`, `yol:Projeler/`, `-hariç`. Sonuçlar dosya başına gruplu, eşleşen satır vurgulu. Yazdıkça ~150 ms debounce, eski sorgu iptal edilir.
5. **Bugünün notu (`Ctrl+T`):** `Günlük/yyyy-MM-dd.md` (klasör ve biçim ayarlanabilir); yoksa şablondan oluşturulur. Önceki/sonraki gün düğmeleri.
6. **Hızlı yakalama (genel kısayol, varsayılan `Ctrl+Alt+I`):** Uygulama tepside olsa da ekranın ortasında küçük, çerçevesiz bir kutu açar. Yazılan metin, `Enter` ile hedefe eklenir (varsayılan: bugünün notunun sonuna `- HH:mm metin` satırı; ayarlardan "Gelen Kutusu.md" seçilebilir), `Shift+Enter` yeni satır, `Esc` iptal. Kutu odak kaybedince kapanmaz, yazılanı kaybetmez.
7. **Not işlemleri:** Yeni not (`Ctrl+N`, seçili klasörde "Adsız", "Adsız 2"…), yeniden adlandırma (`F2`), taşıma, kopyalama, silme. **Yeniden adlandırma/taşıma tüm kasadaki bağlantıları günceller:** önce kaç dosyada kaç bağlantının değişeceği gösterilir, onayla uygulanır, tek adımda geri alınabilir.
8. **Silme güvenliği:** Silinen not `.iplik/cop/` klasörüne (aynı göreli yoluyla) taşınır, asla kalıcı silinmez; "Çöp" görünümünden geri yüklenir veya kalıcı silinir (onaylı). Çöp, `TrashRetentionDays` (varsayılan 30) sonra açılışta temizlenir. Her silme/taşıma/yeniden adlandırma `.iplik/gunluk.json` işlem günlüğüne yazılır; "Son işlemi geri al" (`Ctrl+Shift+Z` dosya işlemleri için) desteklenir.
9. **Otomatik kayıt:** Değişiklikten 1 sn sonra (debounce) atomik yazma: `geçici dosya → File.Replace` (+ aynı klasörde `.bak` YOK; kasa kirletilmez, onun yerine `%LocalAppData%\Iplik\yedek\` altında son 20 sürüm). Kaydet düğmesi yok; `Ctrl+S` anında kaydeder. Kapanışta ve Windows oturumu kapanırken anında yazar.
10. **Dış değişiklikler:** Kasa `FileSystemWatcher` ile izlenir (olaylar 300 ms toplanır). Başka bir program (Obsidian, Claude, Git) bir notu değiştirirse: açık ve kaydedilmemiş değişiklik yoksa sessizce yeniden yüklenir; varsa üstte sarı şerit "Dosya dışarıda değişti: [Diskteki sürümü al] [Benimkini koru] [Farkı göster]". Kendi yazdığımız değişiklik izleyiciyi tetiklemez (yazma damgası ile ayırt edilir). İzleyici taşarsa (buffer overflow) tam yeniden tarama yapılır.
11. **Kozmos (bağlantı haritası, `Ctrl+G`):** Notlar düğüm, bağlantılar kenar. İki kip: **Yerel** (açık notun 1–3 adım komşuluğu, varsayılan 2) ve **Tüm kasa**. Düğüm boyutu bağlantı sayısıyla, rengi en üst klasörle; hayalet notlar soluk. Fareyle kaydırma/yakınlaştırma, düğüm sürükleme, üzerine gelince ad + geri bağlantı sayısı, tıklama notu açar. Filtreler: etiket, klasör, hayaletleri gizle, yalnız bağlantılı notlar. Yerleşim Core'da deterministik kuvvet yönelimli algoritmayla (sabit tohum) **arka planda** hesaplanır; çizim `DrawingVisual` ile tek katmanda, animasyon yok. 2.000 düğümü aşan "Tüm kasa" görünümünde yalnız en çok bağlantılı 2.000 düğüm çizilir ve bu uyarıyla belirtilir.
12. **Şablonlar:** `Şablonlar/` klasöründeki notlar "Şablondan yeni not" menüsünde listelenir. Yer tutucular: `{{tarih}}`, `{{saat}}`, `{{başlık}}`. Bugünün notu için ayrı şablon seçilebilir.
13. **Tepsi ve tek örnek:** Kapatma düğmesi pencereyi kapatır (bellekten yok eder), uygulama tepside kalır (ayardan "kapatınca çık" seçilebilir). Tepsi menüsü: Aç, Hızlı yakala, Bugünün notu, Ayarlar, Çıkış. İkinci çalıştırma mevcut pencereyi öne getirir (mutex + adlandırılmış kanal). `iplik://ac?not=...` protokolü v1'de YOK.
14. **Ayarlar penceresi:** Kasa klasörü, tema (sistem/açık/koyu), yazı tipi ve boyutu, satır genişliği sınırı, günlük not klasörü/biçimi/şablonu, hızlı yakalama hedefi ve kısayolu (`HotkeyGesture`; geçersiz/çakışan kısayol uyarı verir), çöp saklama günü, kapatınca çık / tepside kal, Windows ile başlat (HKCU Run), **Claude** sekmesi (bkz. 16).
15. **Hata günlüğü:** Olay işleyicilerinde istisnaları sessizce yutma; `%LocalAppData%\Iplik\hata.log` (NOT İÇERİĞİ YAZMA, yalnız istisna, yığın ve gerekiyorsa kasaya göreli dosya yolu).

### 16. Claude bağlantısı (İplik MCP sunucusu)
`Iplik.Mcp.exe`, Claude'un başlattığı yerel bir stdio MCP sunucusudur. App'in çalışmasını gerektirmez; ayarları `%AppData%\Iplik\settings.json` dosyasından okur (yoksa salt okunur, kasa `--kasa <yol>` argümanından). Kasa dizinini kendisi kurar (önbellek varsa onu kullanır).

**Araçlar (v1):**
| Araç | Kip | Açıklama |
|---|---|---|
| `notlari_ara(sorgu, sinir=20)` | okuma | Tam metin arama (özellik 4 sözdizimi). Dönüş: yol, başlık, eşleşen satırlar (her biri ≤ 200 karakter), değişme tarihi. |
| `notu_oku(yol_veya_ad, bolum?)` | okuma | Notun tamamını (≤ 100.000 karakter; fazlası kesilir ve belirtilir) veya bir başlık altındaki bölümü döndürür. |
| `not_listesi(klasor?, etiket?, sinir=100)` | okuma | Notların yol/başlık/etiket/değişme tarihi listesi, en yeni önce. |
| `baglantilar(yol_veya_ad)` | okuma | Giden bağlantılar, geri bağlantılar ve hayalet bağlantılar. |
| `etiketler()` | okuma | Etiketler ve not sayıları. |
| `bugunun_notu()` | okuma | Bugünün notu (yoksa boş olduğunu söyler, oluşturmaz). |
| `proje_baglami(proje)` | okuma | `Projeler/<proje>/` (klasör ayarlanabilir) altındaki notların listesi + `Projeler/<proje>/Bağlam.md` varsa içeriği. Claude'un bir projeye başlarken tek çağrıyla bağlam toplaması için. |
| `not_olustur(yol, icerik)` | yazma | Yeni not oluşturur. **Var olan dosyanın üzerine asla yazmaz** (hata döner). |
| `nota_ekle(yol_veya_ad, icerik, baslik?)` | yazma | Notun sonuna (veya verilen başlığın bölümünün sonuna) ekler; mevcut metni değiştirmez/silmez. |
| `gunluge_ekle(icerik)` | yazma | Bugünün notuna `- HH:mm (Claude) içerik` satırı ekler; not yoksa şablondan oluşturur. |
| `bolum_degistir(yol_veya_ad, baslik, icerik)` | düzenleme | Başlığın bölüm gövdesini (alt başlıklar dahil) değiştirir; başlık satırı korunur, önceki hâl yedeklenir. Başlık birden çok kez geçiyorsa hata. |
| `cope_tasi(yol_veya_ad)` | düzenleme | Notu uygulamanın çöpüne (`.iplik/cop/`) taşır; kalıcı silmez. Çöp penceresinden geri yüklenir, saklama süresi dolunca uygulama siler. |

**Güvenlik kuralları (ZORUNLU):**
- **Varsayılan salt okunur.** Yazma araçları yalnız Ayarlar → Claude → "Claude not yazabilsin" açıksa listelenir (kapalıyken araç listesinde hiç görünmez).
- Düzenleme araçları ayrıca "Claude var olan notları değiştirebilsin ve çöpe taşıyabilsin" (`Claude.AllowEdit`, varsayılan kapalı) açıksa listelenir; yazma izni kapalıyken etkisizdir.
- **Kalıcı silme, yeniden adlandırma, taşıma ve tüm notun üzerine yazma aracı YOK.**
- Yollar kasaya göredir; `..`, mutlak yol, sürücü harfi, UNC, alternatif veri akışı (`:`), ayrılmış adlar (`CON`, `NUL`…) reddedilir; tam yol çözüldükten sonra kasanın içinde olduğu yeniden doğrulanır. Sembolik bağlantı/reparse point izlenmez. Yalnız `.md` okunur/yazılır.
- **Gizli notlar:** ön bilgide `claude: kapali` olan notlar ve Ayarlar → Claude → "Claude'a kapalı klasörler" listesindeki klasörler (varsayılan: `Özel/`) aramada, listede, bağlantılarda ve okumada hiç görünmez; ad ile istense bile "bulunamadı" döner (varlığı sızdırılmaz).
- Yazılan her dosya atomik yazılır ve App'in işlem günlüğüne (`.iplik/gunluk.json`, kaynak: `claude`) eklenir; App'te "Claude'un son değişiklikleri" listesi ve geri alma vardır.
- Yanıt boyutu sınırlıdır (tek yanıt ≤ 100.000 karakter); sınır aşılırsa kesilir ve kesildiği yazılır.
- `%LocalAppData%\Iplik\mcp.log`: yalnız zaman, araç adı, kasaya göreli yol ve sonuç durumu. **Not içeriği ve sorgu metni yazılmaz.**
- Sunucu stdout'a yalnız MCP iletileri yazar (günlük stderr/dosyaya); hiçbir ağ soketi açmaz.

**Kurulum yardımı:** Ayarlar → Claude sekmesi; Claude Code için tek satır komutu (`claude mcp add iplik -- "<exe yolu>" --kasa "<kasa yolu>"`) ve Claude Desktop için `claude_desktop_config.json` parçasını gösterir, "Kopyala" düğmeleriyle. Uygulama bu dosyaları kendisi DEĞİŞTİRMEZ. Ayrıca "Bağlantıyı sına" düğmesi `Iplik.Mcp.exe --sina` çalıştırıp araç listesini ve kasa özetini gösterir.

**Proje kullanımı (README'de anlatılır):** `Projeler/<ad>/Bağlam.md` (amaç, kararlar, açık sorular) + `Projeler/<ad>/Oturumlar/` düzeni önerilir; projelerin `CLAUDE.md` dosyasına "oturum başında `proje_baglami(<ad>)` çağır, sonunda yapılanları `nota_ekle` ile `Oturumlar/` altına yaz" satırı eklenebilir.

## Hafiflik kuralları (ZORUNLU — kullanıcı oyun oynarken arka planda açık duracak)
- Boştayken CPU ≈ %0: sürekli çalışan `DispatcherTimer` YOK. Debounce zamanlayıcıları yalnız değişiklikte başlar, tetiklenince durur. İzleyici olay tabanlıdır, yoklama yok.
- `AllowsTransparency=true` ve `DropShadowEffect` KULLANMA. Animasyon yok.
- Pencere kapatılınca `Close()` ile yok edilir; tepside yalnız dizin ve izleyici kalır. Kozmos penceresi kapanınca yerleşim verisi bırakılır.
- Dizinleme, arama, Kozmos yerleşimi arka planda (`BelowNormal` öncelik), arayüz hiç donmaz; eski iş iptal edilir.
- Dizin önbelleği `%LocalAppData%\Iplik\dizin\<kasa-özeti>.bin` (dosya yolu + boyut + değişme zamanı ile geçerlilik); açılışta yalnız değişen dosyalar yeniden ayrıştırılır.
- Tam ekran oyun ön plandayken (`SHQueryUserNotificationState`) hızlı yakalama kısayolu çalışmaya devam eder ama kutu oyunun üstüne açılmaz; bunun yerine tepside kısa bildirim gösterilir (ayardan kapatılabilir). Arka plan dizin yenilemesi oyun bitene kadar ertelenir.
- Hedefler: 5.000 notlu kasada soğuk açılış ≤ 3 sn, önbellekle ≤ 1 sn; tam metin arama p95 < 50 ms; not açma < 100 ms; boşta 60 sn CPU < %0,5; tepside çalışma kümesi ≤ 60 MB, ana pencere açık ≤ 150 MB. `Iplik.Mcp` çağrı başına ≤ 200 ms (önbellek sıcak).

## Güvenlik kuralları
Yalnız kasaya (yalnız `.md` dosyaları ve `.iplik/` klasörü), `%AppData%\Iplik` ve `%LocalAppData%\Iplik` klasörlerine yazar. Kasadaki `.md` dışındaki dosyaları asla değiştirmez/silmez/taşımaz (taşıma yalnız kullanıcı onaylı not taşımasında). Yönetici izni istemez. Not içeriği ağa gitmez ve günlüğe yazılmaz. Testler gerçek `%AppData%`, `%LocalAppData%` ve kullanıcı belgelerine dokunmaz (dizinler enjekte edilir).

## Doğrulama (bitiş ölçütleri)
- `dotnet build -c Release` hatasız ve uyarısız, `dotnet test` hepsi geçmeli.
- Core testleri en az: bağlantı/etiket/ön bilgi ayrıştırma (kod bloğu içi yok sayma, `|` ve `#` biçimleri, Türkçe `İ/ı`), bağlantı çözümü (aynı ad, takma ad, hayalet), geri bağlantı ve bağlanmamış anma, arama sözdizimi ve Türkçe duyarsızlık (iki farklı kültürde aynı sonuç), yeniden adlandırma planı (tüm bağlantı biçimleri güncellenir, kod blokları değişmez, geri alma), atomik yazma ve satır sonu/BOM koruma, çöp ve işlem günlüğü, yol güvenliği (kaçış denemeleri tablosu), gizli not filtreleme, Kozmos yerleşiminin deterministik olması.
- MCP testleri: araç listesi salt okunur/yazma kipinde doğru; gizli notlar hiçbir araçtan sızmıyor; üzerine yazma reddediliyor; yol kaçışı reddediliyor; stdout'a MCP dışı çıktı yazılmıyor (uçtan uca stdio testi: sunucuyu süreç olarak başlat, `initialize` + `tools/list` + `tools/call`).
- Uyum: örnek bir Obsidian kasası fikstürü (`Iplik.Tests/Data/ornek-kasa/`) ile bağlantı sayıları elle hazırlanmış beklenen tabloyla birebir aynı.
- Manuel (`docs/MANUEL-TEST.md`): kasa seç, not yaz/bağla/yeniden adlandır (bağlantılar güncellendi mi), dışarıdan değiştir (Not Defteri ile), hızlı yakalama (pencere kapalıyken), Kozmos'ta gezinme, sil → çöp → geri yükle, Claude Code'a `claude mcp add` ile bağlayıp arama/okuma/yazma (yazma kapalıyken araç yok), tam ekran oyun açıkken kısayol.
- Ölçüm (README'ye): 5.000 notluk üretilmiş kasada soğuk/sıcak açılış, arama ortalama/p95, boşta CPU, çalışma kümesi, MCP çağrı süreleri. Yöntem, makine ve veri yazılır.

## Çalışma kuralları
Kilometre taşı bitince build+test, geçince Türkçe commit (yalnız kendi dosyaların), kısa rapor, geri bildirim bekle. Push etme. Belirsizlikleri README sonuna "Varsayımlar" başlığıyla yaz. Şartnameyle çelişen veya geri dönüşü zor bir karar gerekirse dur ve sor.
