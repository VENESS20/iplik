# Antigravity'ye (veya Codex'e) verilecek

Durum: Claude şartnameyi (`docs/SPEC.md`), planı (`docs/PLAN.md`) ve **1. taşı** yazdı. 1. taş ayrıştırıcı, dizin, arama ve hızlı geçişten oluşuyor. Derlendi ve test edildi: 89/89. API `docs/CONTRACT.md` içinde. Sıradaki iş **2. taş**.

Klasörü `Desktop\Dev\iplik` olarak klonla (`gh repo clone VENESS20/iplik`). Önce `kur.bat`'ı çalıştır (SDK kontrolü + derleme + test). Sonra aşağıdaki iki mesajdan birini kullan.

## A) Adım adım (önerilen)

```
Bu projede docs/SPEC.md ve docs/PLAN.md dosyalarını baştan sona oku. Önkoşulu kontrol et (`dotnet --list-sdks`, .NET 8 yoksa dur ve söyle). Çalıştığın klasör projenin kökü, dışına dokunma.

PLAN.md'deki kilometre taşlarını sırayla uygula. 1. taş bitti. Önce docs/CONTRACT.md'yi oku, mevcut Core API'sini ve testlerini bozma. Şimdilik yalnız 2. taşı bitir. 2. taşın içeriği: VaultPaths.TryResolve ve kaçış tablosu; VaultWriter (atomik yazma, satır sonu/BOM koruma, Create üzerine yazmaz, Append); RenamePlanner (kod blokları değişmez, tek adımda geri alınır); çöp ve işlem günlüğü; snapshot.Apply ile artımlı güncelleme (tam yeniden kurulumla aynı sonucu verdiği rastgele işlem dizisi testi); dizin önbelleği; IplikSettings; WithoutHidden. Önce kırmızı testleri yaz ve kırmızı olduklarını gör, sonra uygula. Türkçe testler tr-TR ve en-US kültürlerinde aynı sonucu vermeli. Core'a WPF/Win32 bağımlılığı EKLEME. API'yi PLAN.md'deki "Planlanan Core API"ye yakın tut, değiştirirsen nedenini yaz. Bitince docs/CONTRACT.md'yi güncelle.

Taş bitince: `dotnet build -c Release` (0 hata, 0 uyarı) ve `dotnet test` çalıştır, geçince Türkçe commit at (yalnız kendi dosyaların), PLAN.md'de biten kutuları işaretle, bana kısa rapor ver (ne yapıldı, ölçümler, neye dikkat etmeliyim) ve geri bildirim bekle. Testi sırf geçsin diye gevşetme.

Kısıtlar: proje klasörü dışına dokunma, push etme, yönetici izni isteme, ağ/telemetri ekleme, testlerde kullanıcının gerçek dosyalarına, %AppData% veya %LocalAppData% klasörlerine dokunma (dizinleri enjekte et), başka uygulamanın adını/kodunu/görselini kopyalama. Arayüz ve belgeler Türkçe.
```

Sonraki taşlar için aynı mesajı "Şimdilik yalnız N. taşı bitir" diyerek tekrar gönder. 3. taşta (MCP) şu ek uyarıyı ekle:

```
MCP sunucusunda güvenlik pazarlık konusu değil: yazma araçları ayar kapalıyken araç listesinde HİÇ görünmez; silme/üzerine yazma/taşıma aracı yok; claude: kapali notlar ve kapalı klasörler hiçbir araçtan (hata iletileri dahil) sızmaz; yollar kasa dışına çıkamaz; stdout'a MCP dışında tek bayt yazılmaz; mcp.log'a not içeriği ve sorgu metni yazılmaz. Her kural için test yaz. Uçtan uca stdio testi zorunlu.
```

4. taştan itibaren şu hafiflik uyarısını ekle:

```
HAFİFLİK EN ÖNEMLİ KURAL: uygulama kullanıcı oyun oynarken tepside açık duracak ve hiç hissedilmemeli. Sürekli çalışan zamanlayıcı yok (debounce yalnız değişiklikte başlar, tetiklenince durur); AllowsTransparency, DropShadowEffect ve animasyon KULLANMA; kapatılan pencere Close() ile yok edilir; dizinleme/arama/Kozmos yerleşimi arka planda ve iptal edilebilir; tam ekran oyun ön plandayken (SHQueryUserNotificationState) hiçbir pencere oyunun üstüne açılmaz. docs/SPEC.md'deki "Hafiflik kuralları" pazarlık konusu değil. Uygulamayı gerçekten çalıştırıp kendin dene. İkon: Dev\ikonlar\iplik.ico varsa kullanılır (csproj: <PropertyGroup Condition="Exists('$(MSBuildProjectDirectory)\..\..\ikonlar\iplik.ico')"><ApplicationIcon>$(MSBuildProjectDirectory)\..\..\ikonlar\iplik.ico</ApplicationIcon></PropertyGroup>).
```

## B) Tek seferde hedef (Codex `/goal` için, 1. taş bittikten sonra)

```
/goal docs/SPEC.md içindeki İplik v1'i docs/PLAN.md sırasıyla tamamla. İşlev referansı Obsidian/Logseq sınıfı yerel bağlantılı not araçları (sadece işlev; ad, simge, arayüz ve kod bize ait; kapsam dışı listesine uy). Doğrulama: `dotnet build -c Release` hatasız ve uyarısız, `dotnet test` hepsi geçmeli; SPEC "Doğrulama" bölümündeki tüm testler var ve geçiyor; örnek kasa bağlantı tablosu birebir; MCP uçtan uca stdio testi ve gizlilik sızıntı testleri geçiyor; 5.000 notluk kasada açılış, arama p95 (< 50 ms), boşta CPU, çalışma kümesi ve MCP çağrı süreleri ölçülüp README.md'ye yazılmış; README.md ve docs/MANUEL-TEST.md yazılmış. Kısıtlar: proje klasörü dışına dokunma, testlerde gerçek kullanıcı dosyalarına/AppData'ya dokunma, kasada .md dışındaki dosyaları değiştirme, sembolik bağlantıları takip etme, yönetici izni isteme, ağ veya telemetri ekleme, push etme. Her taş sonunda Türkçe commit. Şu durumlarda dur ve rapor ver: ölçütlerin hepsi sağlandığında; SDK veya paket yüzünden ilerleyemediğinde; aynı hata üç denemede düzelmediğinde; şartnamede olmayan geri dönüşü zor bir karar gerektiğinde.
```
