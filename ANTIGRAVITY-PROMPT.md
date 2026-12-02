# Antigravity'ye (veya Codex'e) verilecek

Durum: Claude şartnameyi (`docs/SPEC.md`), planı (`docs/PLAN.md`) ve **1.–7. taşların hepsini** yazdı:
- 1. taş: ayrıştırıcı, dizin, arama
- 2. taş: güvenli yazma, yeniden adlandırma, çöp, işlem günlüğü, artımlı güncelleme, önbellek, ayarlar
- 3. taş: Claude için MCP sunucusu
- 4. taş: WPF ana pencere (düzenleyici, sekmeler, ağaç, arama, kenar panelleri, otomatik kayıt)
- 5. taş: yeniden adlandırma/çöp/geçmiş, bugünün notu, şablonlar, hızlı yakalama, ayarlar, koyu tema
- 6. taş: Kozmos bağlantı haritası
- 7. taş: ölçümler, düşük bellek kipi, simge, elle test listesi

Hepsi derlendi ve test edildi: 298/298. API `docs/CONTRACT.md` içinde. v1 tamam. Açık kalanlar `docs/PLAN.md` sonundaki denetim tablosunda (❌ ve ⚠️ satırları) ve `docs/MANUEL-TEST.md` içinde ("—" satırları). Bundan sonraki işler için aşağıdaki mesajı "Şimdilik yalnız şu işi bitir: …" diye uyarlayarak kullanın.

Klasörü `Desktop\Dev\iplik` olarak klonla (`gh repo clone VENESS20/iplik`). Önce `kur.bat`'ı çalıştır (SDK kontrolü + derleme + test). Sonra aşağıdaki iki mesajdan birini kullan.

## A) Adım adım (önerilen)

```
Bu projede docs/SPEC.md ve docs/PLAN.md dosyalarını baştan sona oku. Önkoşulu kontrol et (`dotnet --list-sdks`, .NET 8 yoksa dur ve söyle). Çalıştığın klasör projenin kökü, dışına dokunma.

PLAN.md'deki kilometre taşlarını sırayla uygula. 1.–6. taşlar bitti. Önce docs/CONTRACT.md'yi ve PLAN.md'deki taş kayıtlarını oku. Mevcut Core/Mcp/App kodunu ve testlerini bozma. Şimdilik yalnız 7. taşı bitir.
- Not mantığını arayüzde yeniden yazma. Dizin için VaultIndex/VaultSnapshot (+ IndexCache, Apply) kullan, arama için VaultSearch/QuickSwitcher kullan.
- Kasaya yazan her şey VaultWriter (kaynak: JournalSources.User) üzerinden geçmeli. Ayarlar için IplikSettings kullan.
- Yeni bir çekirdek ihtiyacı çıkarsa Core'a ekle, test yaz ve CONTRACT.md'yi güncelle.
- Önce kırmızı testleri yaz ve kırmızı olduklarını gör, sonra uygula.
- Core'a WPF/Win32 bağımlılığı EKLEME.

Taş bitince: `dotnet build -c Release` (0 hata, 0 uyarı) ve `dotnet test` çalıştır, geçince Türkçe commit at (yalnız kendi dosyaların), PLAN.md'de biten kutuları işaretle, bana kısa rapor ver (ne yapıldı, ölçümler, neye dikkat etmeliyim) ve geri bildirim bekle. Testi sırf geçsin diye gevşetme.

Kısıtlar: proje klasörü dışına dokunma, push etme, yönetici izni isteme, ağ/telemetri ekleme, testlerde kullanıcının gerçek dosyalarına, %AppData% veya %LocalAppData% klasörlerine dokunma (dizinleri enjekte et), başka uygulamanın adını/kodunu/görselini kopyalama. Arayüz ve belgeler Türkçe.
```

Sonraki taşlar için aynı mesajı "Şimdilik yalnız N. taşı bitir" diyerek tekrar gönder. MCP sunucusu (3. taş) hazır. Bir taşta `Iplik.Mcp`'ye dokunulacaksa şu uyarıyı da ekle:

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
