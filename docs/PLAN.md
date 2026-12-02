# İplik uygulama planı

**Amaç:** [SPEC.md](SPEC.md)'deki yerel, bağlantılı not uygulamasını ve Claude MCP sunucusunu bağımsız doğrulanabilir kilometre taşlarına ayırmak.
**Mimari:** Kasa düz `.md` dosyalarıdır; tek doğruluk kaynağı disktir. `Iplik.Core` dosyaları ayrıştırıp değişmez (immutable) bir **dizin anlık görüntüsü** (`VaultSnapshot`) üretir; arama, bağlantı grafiği ve Kozmos bu görüntü üzerinde çalışır. Değişiklikler (kendi yazdıklarımız, izleyici olayları) artımlı olarak yeni bir görüntü üretir. App (WPF/MVVM) ve Mcp (stdio) aynı Core'u kullanır, birbirine bağımlı değildir. Bütün dosya yazmaları Core'daki tek bir `VaultWriter` üzerinden geçer (yol güvenliği, atomik yazma, işlem günlüğü tek yerde).
**Teknoloji:** C# / .NET 8, WPF/MVVM, xUnit, Markdig, ModelContextProtocol (C# SDK).

## Ortak sınırlar
- Proje kökü dışına dokunma; testler yalnız bellekte veya `Iplik.Tests/Data` fikstürlerinden kopyalanan geçici kasalarda çalışır.
- Ağ/telemetri, yönetici işlemi, başka ürünün adı/görseli/kodu yok. Push yok.
- Her taş sonunda: `dotnet build -c Release` (0 hata, 0 uyarı) + `dotnet test` (hepsi geçer) + Türkçe yerel commit + kısa rapor.

## Planlanan Core API (taş 1–2'de kesinleşir, `docs/CONTRACT.md`'ye yazılır)
```csharp
// Ayrıştırma (saf, G/Ç yok)
ParsedNote NoteParser.Parse(string relativePath, string text);
//   → Title, Frontmatter (FrontmatterData: Tags, Aliases, ClaudeHidden, Raw), Headings[], Links[] (LinkRef: Target, Heading?, Alias?, Span, Kind=Wiki|Markdown|Embed), Tags[], Tasks[]

// Türkçe metin
string TurkishText.Fold(string s);          // kültürden bağımsız: İ/I/ı/i, ş/s, ğ/g, ü/u, ö/o, ç/c → küçük ASCII
bool   TurkishText.ContainsFolded(string haystack, string foldedNeedle);

// Dizin
VaultSnapshot VaultIndex.Build(IVaultSource source, CancellationToken ct);           // tam tarama
VaultSnapshot snapshot.Apply(IReadOnlyList<VaultChange> changes, IVaultSource src);  // artımlı
NoteEntry?    snapshot.Resolve(string linkTarget, string? fromPath);                 // bağlantı çözümü
IReadOnlyList<Backlink> snapshot.Backlinks(string path);
IReadOnlyList<Mention>  snapshot.UnlinkedMentions(string path);
IReadOnlyList<string>   snapshot.Ghosts();                                           // çözülemeyen hedefler

// Arama
SearchQuery       SearchQuery.Parse(string text);    // terimler, "ifade", etiket:, yol:, -hariç
IReadOnlyList<SearchHit> VaultSearch.Run(VaultSnapshot s, SearchQuery q, int limit, CancellationToken ct);
IReadOnlyList<NameHit>   QuickSwitcher.Match(VaultSnapshot s, string query, int limit);  // bulanık ad/takma ad

// Yazma (tek kapı)
VaultWriter(string vaultRoot, IClock clock, IJournal journal);
WriteResult  writer.Save(string relPath, string text);                 // atomik, satır sonu/BOM korur
WriteResult  writer.Create(string relPath, string text);               // varsa hata
WriteResult  writer.Append(string relPath, string text, string? underHeading);
RenamePlan   RenamePlanner.Plan(VaultSnapshot s, string fromRel, string toRel);   // etkilenen dosyalar + yeni metinler
WriteResult  writer.Apply(RenamePlan plan);                            // tek işlem, geri alınabilir
WriteResult  writer.MoveToTrash(string relPath);
WriteResult  writer.Undo(JournalEntry entry);
SafePath?    VaultPaths.TryResolve(string vaultRoot, string userPath); // kaçış/ayrılmış ad/reparse reddi

// Gizlilik (Mcp için)
VaultSnapshot snapshot.WithoutHidden(ClaudeVisibility rules);          // gizli notlar ve onlara giden bilgi çıkarılmış görünüm

// Kozmos
GraphLayout ForceLayout.Compute(GraphModel g, LayoutOptions o, CancellationToken ct);  // sabit tohum, deterministik
GraphModel  GraphModel.Local(VaultSnapshot s, string centerPath, int depth, GraphFilter f);
GraphModel  GraphModel.Global(VaultSnapshot s, GraphFilter f, int maxNodes = 2000);

// Ayarlar
IplikSettings IplikSettings.Load(string path);   // bozuksa güvenli varsayılan + uyarı; Normalize() çakışan kısayolları düzeltir
```

## İnceleme odağı (her taşta)
1. Türkçe `I/İ/ı/i` ve birleşik Unicode (NFC/NFD) — `tr-TR` ve `en-US` kültürlerinde aynı sonuç.
2. Kod blokları ve satır içi kod içindeki `[[...]]` / `#...` hiçbir yerde (ayrıştırma, yeniden adlandırma, bağlanmamış anma) dokunulmamalı.
3. Hiçbir işlem kullanıcı metnini kaybetmemeli: bozuk ön bilgi, çok büyük dosya, ikili dosya, eşzamanlı dış değişiklik.
4. Gizli notlar MCP'nin hiçbir çıktısında (arama, liste, geri bağlantı, hata iletisi) görünmemeli.
5. Deterministik sıralama: aynı ad, eşit puan, aynı zaman damgası.

## 1. Çözüm, ayrıştırıcı ve dizin
**Dosyalar:** `Iplik.sln`; `Iplik.Core/Text/`, `Parsing/`, `Index/`, `Search/`; `Iplik.Tests/*Tests.cs`; `Iplik.Tests/Data/ornek-kasa/` (≥ 40 not: alt klasörler, aynı ad, takma ad, hayalet, kod bloğu, Türkçe adlar, ön bilgili/ön bilgisiz) ve `Data/beklenen-baglantilar.tsv`.
- [x] SDK kontrolü, çözüm + Core + Tests (`net8.0`, nullable, uyarılar hata). *(Claude, 1 Aralık 2026: SDK 8.0.428; Release build 0 uyarı/0 hata; henüz test yok.)*
- [x] `TurkishText` + testleri (iki kültürde).
- [x] `NoteParser`: ön bilgi, başlıklar, wiki/markdown/gömme bağlantılar, etiketler, görevler; kod bloğu/satır içi kod dışlama. Önce kırmızı testler.
- [x] `VaultIndex.Build` (`IVaultSource` soyutlaması: bellek ve disk), bağlantı çözümü, geri bağlantılar, bağlanmamış anmalar, hayaletler.
- [x] Fikstür kasada bağlantı sayıları beklenen tabloyla birebir.
- [x] `SearchQuery` + `VaultSearch` + `QuickSwitcher`; 5.000 üretilmiş notla p95 ölçümü test çıktısına.
- [x] `docs/CONTRACT.md` ilk sürümü; build/test/commit.

**1. taş kaydı (Claude, 1 Aralık 2026):**
- Release build 0 uyarı / 0 hata. `dotnet test` **89/89** geçti.
- Örnek kasa: 42 not ve 62 satırlık elle hazırlanmış bağlantı tablosu. `tr-TR`, `en-US` ve değişmez kültürde birebir aynı sonuç.
- 5.000 notta arama p95 ≈ 11 ms. Ayrıntılar `docs/CONTRACT.md` içinde.
- Yöntem notu: testler kodla birlikte yazıldı. Önce kırmızı olarak çalıştırılmadılar. İlk koşuda 2 test kırmızıydı, ikisi de test hatasıydı (ordinal sırada `İ` > `O`; etiket anahtarında `ı` → `i` katlaması). Testler düzeltildi, eşik gevşetilmedi.
- Karar: aynı adlı notlarda önce kaynakla aynı klasör seçilir (Obsidian uyumu). SPEC 6. madde buna göre güncellendi.

## 2. Yazma, güvenlik, artımlı güncelleme, ayarlar
**Dosyalar:** `Iplik.Core/Paths/`, `Writing/`, `Settings/`, `Index/IndexSupport.cs` (gerçekleşen yerleşim).
- [x] `VaultPaths.TryResolve` + en az 30 satırlık kaçış denemesi tablosu (`..`, mutlak, UNC, `:`, `CON`, uzun yol, sembolik bağlantı fikstürü).
- [x] `VaultWriter`: atomik yazma, satır sonu/BOM koruma, `Create` üzerine yazmaz, `Append` (başlık altına), `%LocalAppData%` sürüm yedeği (enjekte edilen dizine).
- [x] `RenamePlanner`: tüm bağlantı biçimleri, takma adlı ve başlıklı bağlantılar, klasör taşıma; kod blokları değişmez; tek işlemde uygula + geri al.
- [x] Çöp + işlem günlüğü (`.iplik/gunluk.json`), `PurgeTrash`, `Undo`.
- [x] `snapshot.Apply` artımlı güncelleme (oluştur/değiştir/sil/yeniden adlandır) — tam yeniden kurulumla aynı sonucu verdiği rastgele işlem dizisi testi.
- [x] Dizin önbelleği (sürümlü ikili biçim; bozuksa yok sayılır).
- [x] `IplikSettings` (+ `ClaudeVisibility`), `snapshot.WithoutHidden`.
- [x] CONTRACT güncelle; build/test/commit.

**2. taş kaydı (Claude, 1 Aralık 2026):**
- Release build 0 uyarı / 0 hata. `dotnet test` **201/201** geçti (1. taşın 89 testi dahil).
- Yol güvenliği: 45 satırlık reddetme tablosu ve 9 güvenli yol. Bağlantı noktası (junction) testi gerçek bir junction oluşturarak çalıştı.
- Yeniden adlandırma doğrulaması: "taşımadan önce X'e giden her bağlantı, sonra X'in yeni yoluna gider" değişmezi örnek kasada 6 senaryoda sınandı (not, klasör, kendi göreli bağlantıları, ad çakışması, takma ad, yalnız harf büyüklüğü). Geri alma bütün kasayı bayt bayt eski hâline getiriyor.
- Artımlı güncelleme: 60 tur rastgele oluştur/değiştir/sil/yeniden adlandır dizisi; her turda tam yeniden kurulumla birebir aynı sonuç.
- Yöntem notu: testler yine kodla birlikte yazıldı, önce kırmızı olarak çalıştırılmadı. İlk koşuda 3 sorun çıktı:
  - Testte uyumsuz bir `Task.WaitAll` vardı (xUnit kuralı derlemeyi durdurdu). Test `async` yapıldı.
  - Bir test beklentisi yanlıştı: `a:b.md` Windows'ta sürücüye göreli yoldur ve kod onu doğru olarak reddediyordu.
  - Test temizliği junction'ı silemiyordu. Temizlik kodu düzeltildi.
  Hiçbir eşik veya beklenti gevşetilmedi.
- Kararlar ve sınırlar `docs/CONTRACT.md` içinde.

## 3. İplik MCP sunucusu
**Dosyalar:** `Iplik.Mcp/` (konsol), `Iplik.Tests/Mcp/`.
- [ ] `ModelContextProtocol` paketinin güncel kararlı sürümü (README'de sürüm yazılır), stdio taşıması, günlük yalnız stderr + `mcp.log`.
- [x] Okuma araçları: `notlari_ara`, `notu_oku`, `not_listesi`, `baglantilar`, `etiketler`, `bugunun_notu`, `proje_baglami`.
- [x] Yazma araçları yalnız ayar açıkken listelenir: `not_olustur`, `nota_ekle`, `gunluge_ekle` (hepsi `VaultWriter` üzerinden, kaynak `claude`).
- [x] Araç açıklamaları Türkçe ve Claude'un doğru kullanacağı kadar net (parametre örnekleriyle).
- [x] Uçtan uca stdio testi (süreç başlat, `initialize`, `tools/list`, `tools/call`); gizlilik sızıntı testi (her araç × gizli not); stdout temizliği.
- [x] `--sina` kipi; README'ye Claude Code ve Claude Desktop kurulumu; build/test/commit.

**3. taş kaydı (Claude, 1 Aralık 2026):**
- `ModelContextProtocol` 2.4.0 (NuGet'teki en güncel kararlı sürüm, net8.0 hedefi var) ve `Microsoft.Extensions.Hosting` 10.0.14.
- Release build 0 uyarı / 0 hata. `dotnet test` **224/224** geçti. 23 MCP testi var:
  - 18'i araçları doğrudan çağırıyor.
  - 4'ü gerçek `Iplik.Mcp` sürecini stdio üzerinden kullanıyor: SDK istemcisi, ham JSON-RPC satırlarıyla stdout temizliği, `--sina` ve hatalı argümanlar.
  - 1'i performans ölçümü (5.000 not).
- Gizlilik sızıntı testi bütün okuma araçlarını bütün görünür notlar ve 10 sorgu üzerinde çalıştırıyor. Gizli notların yolu veya içeriği hiçbir çıktıda geçmiyor.
- Gizli bir not, var olmayan bir notla aynı "Not bulunamadı: …" yanıtını alıyor. `not_olustur`, gizli yol, gizli not ve var olan not için aynı iletiyi veriyor.
- 5.000 notluk diskteki kasada MCP çağrıları ortalama 18–25 ms, en kötü < 50 ms (hedef ≤ 200 ms). Sunucu açılışı ~0,5 sn.
- Testler ilk koşuda geçti. Tek derleme hatası bir null uyarısıydı (`ServerInfo?.Name`).
- Yöntem notu: testler yine kodla birlikte yazıldı, önce kırmızı olarak çalıştırılmadı.
- Kararlar:
  - Yazma araçları sunucu başlarken izin açıksa listelenir.
  - İzin kapatılırsa çalışan sunucuda her çağrıda yeniden denetlenip hemen reddedilir.
  - İzni açmak için Claude oturumunun yeniden başlatılması gerekir.

## 4. Ana pencere: kasa, düzenleyici, kenar panelleri
**Dosyalar:** `Iplik.App/` (WPF, `net8.0-windows`, Per-Monitor-V2 manifest), `Iplik.App.Tests/`.
- [x] İlk açılışta kasa seçimi; arka planda dizinleme + ilerleme; tek örnek + tepsi.
- [x] Kasa ağacı (sanallaştırılmış), etiket listesi, sekmeler, düzenleyici renklendirme (görünür satırlar için, yazmayı geciktirmeden), `Ctrl+Tık` bağlantı, `Ctrl+E` okuma görünümü.
- [x] `[[` ve `#` otomatik tamamlama, `Ctrl+O` hızlı geçiş, `Ctrl+Shift+F` arama paneli.
- [x] Sağ panel: geri bağlantılar, bağlanmamış anmalar (tek tıkla bağla), giden bağlantılar, başlıklar.
- [x] Otomatik kayıt (debounce, sahte zamanlayıcıyla test), dış değişiklik şeridi ve fark görünümü, izleyici taşması.
- [x] Arayüz testleri; build/test/commit.

**4. taş kaydı (Claude, 2 Aralık 2026):**
- Paketler: AvalonEdit 6.3.1.120 (MIT; düzenleyici, renklendirme, tamamlama) ve Markdig 1.6.0 (okuma görünümü). Tepsi simgesi WinForms `NotifyIcon` ile. Simge koddan çiziliyor.
- `Iplik.App.Tests`: **44 test**, hepsi geçiyor. Toplam test sayısı 268 (224 + 44).
  - Saf yardımcılar: satır renklendirme, `[[`/`#` sorgusu, Ctrl+Tık bağlantısı, görev çevirme, satır farkı, ağaç, izleyici olayı → dizin değişikliği.
  - Sekme: elle ilerletilen geciktiriciyle otomatik kayıt, BOM/CRLF koruma, dış değişiklik ve çakışma (asla üzerine yazmaz, "benimkini koru" geri alınabilir), diskte silinen not.
  - Ana ViewModel: en çok 8 sekme, bağlantı ve hayalet açma, hızlı geçiş, arama, bağlanmamış anmayı bağlama, önbellek.
  - Gerçek `MainWindow` (ekran dışında): yazma, sekme değiştirme, pencereyi kapatıp yeniden açma.
- **Bulunan ve düzeltilen hata:** Pencere kapanırken düzenleyiciye boş belge veriliyordu. Bu, açık sekmeye "metin boşaldı" olarak gidiyor ve ardından gelen kayıt notu **boş olarak** yazıyordu. Uygulamayı geçici bir kasa kopyasıyla elle çalıştırırken işlem günlüğünde fark edildi. `MainWindowTests` testi düzeltme geri alınınca kırmızı oluyor (`""`), düzeltmeyle yeşil.
- Elle doğrulama (geçici kasa kopyası, `IPLIK_DATA_DIRECTORY` ile ayrı veri klasörü):
  - Açılış, ağaç ve etiketler, hızlı geçişle not açma çalışıyor.
  - Renklendirme doğru: ön bilgi soluk, başlıklar, çözülmüş ve hayalet bağlantılar ayrı renkte.
  - Okuma görünümünde görev kutuları ve bağlantılar doğru.
  - Pencere kapatılınca süreç tepside kalıyor ve hiçbir not değişmiyor.
- **Hedefi aşan ölçüm:** Ana pencere açıkken çalışma kümesi ~270–350 MB. SPEC hedefi ≤ 150 MB. 7. taşta incelenecek (AvalonEdit, FlowDocument ve WinForms yükü; pencere kapanınca GC zorlanmıyor).
- Henüz yok (5. taşa kaldı): tam ekran oyun algılama ve arka plan dizin yenilemesini erteleme, koyu tema, ayarlar penceresi.
- Yöntem notu: Testler kodla birlikte yazıldı. İstisna: pencere hatası testi düzeltmeden önce kırmızı olarak çalıştırıldı.

## 5. Not işlemleri, bugünün notu, hızlı yakalama, ayarlar
- [x] Yeni/yeniden adlandır (önizlemeli onay)/taşı/sil → çöp; Çöp görünümü; "Son işlemi geri al"; "Claude'un son değişiklikleri".
- [x] Bugünün notu, şablonlar, yer tutucular.
- [x] Genel kısayol ile hızlı yakalama kutusu; tam ekran oyun davranışı.
- [x] Ayarlar penceresi (Claude sekmesi: yazma izni, kapalı klasörler, kopyalanabilir kurulum komutları, "Bağlantıyı sına"); Windows ile başlat.
- [x] Arayüz testleri; build/test/commit.

**5. taş kaydı (Claude, 2 Aralık 2026):**
- Çekirdeğe `NoteTemplates`, `DailyNotes` ve `QuickCapture` eklendi. MCP'deki `gunluge_ekle` artık aynı kodu kullanıyor; uygulama ve Claude günlüğe aynı biçimde yazıyor.
- Uygulamaya eklenenler:
  - yeniden adlandırma/taşıma (not ve klasör; "N dosyada M bağlantı" onayı)
  - çöpe taşıma (Del), çöp ve geçmiş penceresi ("Yalnız Claude'un değişiklikleri" süzgeci, işlem bazında geri alma)
  - son işlemi geri al (Ctrl+Alt+Z)
  - bugünün notu (Ctrl+T) ve ◀ ▶ günlük gezinme, şablondan yeni not
  - hızlı yakalama kutusu (genel kısayol, varsayılan Ctrl+Alt+I)
  - ayarlar penceresi (Genel, Günlük ve yakalama, Claude)
  - koyu tema, Windows ile başlat (`--tepside`)
  - tam ekran oyun algılama: kısayol kutu açmaz, tepside bildirim gösterir; arka plan dizin yenilemesi 10 sn aralıkla ertelenir
- **Kısayol sapması:** SPEC'teki `Ctrl+Shift+Z` yerine `Ctrl+Alt+Z` kullanıldı, çünkü düzenleyicide `Ctrl+Shift+Z` metin için "yinele" kısayoludur.
- **Karar:** Boş günlük klasörü artık geçerli ve "kasa kökü" anlamına geliyor (önceden varsayılana dönüyordu).
- **Bulunan ve düzeltilen hata:** UTF-8 BOM ile kaydedilmiş `settings.json` (Not Defteri veya PowerShell ile düzenlenmiş) okunamıyor ve ayarlar sessizce varsayılana dönüyordu. Uygulamayı elle çalıştırırken `hata.log`'da görüldü. Aynı sorun `.iplik` durum dosyalarında da vardı. İkisi de düzeltildi ve testlendi.
- Testler: **287/287** (Core+MCP 232, uygulama 55). Yeni testler:
  - günlük not, şablon ve yakalama (6)
  - BOM (2)
  - yeniden adlandırma ve geri alma, klasör taşıma, çöp/geri yükle/kalıcı sil, geçmiş ve Claude süzgeci, bugünün notu ve günler arası gezinme, şablondan not, hızlı yakalamada açık sekmenin önce kaydedilmesi
  - ayar doğrulama, Claude kurulum komutları (JSON geçerliliği dahil), gerçek MCP sunucusuyla "Bağlantıyı sına", kayıt defteri (test anahtarında), sanal tuş eşleme, pencerelerin kurulabilmesi
- Elle doğrulama (geçici kasa kopyası, ayrı veri klasörü):
  - koyu tema, bugünün notu ve ◀ ▶ çalışıyor
  - genel kısayolla açılan kutuya yazılan metin bugünün notuna eklendi ve açık sekmede göründü
  - koyu temada okunmayan ağaç ve seçim düğmesi yazıları düzeltildi
- Bilinen eksikler:
  - düzenleyicinin kaydırma çubuğu koyu temada açık renkte kalıyor
  - tam ekran oyunda kutunun açılmadığı gerçek bir oyunla denenmedi (yalnız sorgunun istisnasız çalıştığı testlendi)
  - bellek hedefi aşılıyor (~250–270 MB)
- Yöntem notu: testler kodla birlikte yazıldı; önce kırmızı olarak çalıştırılmadı.

## 6. Kozmos
- [x] Core `GraphModel` + `ForceLayout` (Barnes–Hut veya ızgara yaklaşımı; 2.000 düğüm ≤ 1 sn hedefi; deterministik test).
- [x] WPF `DrawingVisual` çizimi, kaydır/yakınlaştır/sürükle, üzerine gelme, tıkla aç; yerel/tüm kasa; filtreler.
- [x] Ölçüm + testler; build/test/commit.

**6. taş kaydı (Claude, 2 Aralık 2026):**
- `Iplik.Core.Graph.GraphModel`:
  - yerel (1–3 adım) ve tüm kasa görünümü
  - süzgeçler: hayaletler, yalnız bağlantılı, etiket, klasör
  - 2.000 düğüm sınırı: en çok bağlantılı düğümler tutulur ve kesildiği bildirilir
  - kendine bağlantılar çizilmez; kenar ağırlığı iki yönün toplamı
- `ForceLayout` belirlenimci bir Fruchterman–Reingold uygulaması:
  - başlangıç konumları ayçiçeği sarmalı, rastgelelik yok
  - itme ızgarayla yalnız komşu hücrelerde hesaplanıyor
  - itme hesabı paralel ama her düğüm yalnız kendi kuvvetini sabit sırayla topladığı için sonuç değişmiyor; testte iki çalıştırma bit bit aynı
- **Ölçüm** (2.000 düğüm, ~10.800 kenar, yapay yoğun grafik):
  - ısınmış hâlde 0,24–0,67 sn
  - süreçteki ilk çağrı 0,8–1,6 sn (JIT ve iş parçacığı havuzu ısınması)
  - 1.000+ düğümde adım sayısı 250'den 160'a indi; yoğunluk ölçüsü neredeyse aynı (düğüm başına 25 / 27 komşu)
  - SPEC'teki "≤ 1 sn" hedefi ısınmış hâlde sağlanıyor, ilk açılışta sağlanmıyor
- Uygulama: `KozmosWindow` (Ctrl+G veya "Kozmos" düğmesi):
  - `GraphCanvas` tek görselde (`OnRender`) çiziyor: bütün kenarlar tek `StreamGeometry`, düğümler daire
  - animasyon yok; yalnız etkileşimde yeniden çiziliyor
  - tekerlek yakınlaştırır, boş alanı sürüklemek kaydırır, düğümü sürüklemek taşır, tıklamak notu açar (hayaletse oluşturur)
  - üzerine gelince komşu kenarlar vurgulanır ve ipucu çıkar (ad, yol, geri bağlantı sayısı)
  - pencere kapanınca grafik ve yerleşim bırakılır
- Testler: **298/298** (Core+MCP 239, uygulama 59). Grafik testlerindeki düğüm ve komşu sayıları örnek kasada elle sayıldı.
- İlk koşuda 2 uygulama testi kırmızıydı, ikisi de test beklentisi hatasıydı:
  - yerel görünümde komşular arası kenarları saymamıştım (11 değil 16)
  - "yalnız bağlantılı" süzgecinin görünüm içi bağlantılara baktığını hesaba katmamıştım
  Kod değişmedi; testlere açıklama eklendi.
- Elle doğrulama (koyu tema, geçici kasa): yerel ve tüm kasa görünümü doğru sayılarla çiziliyor. Koyu temada okunmayan düğme ve kutu yazıları düzeltildi.
- Yöntem notu: testler kodla birlikte yazıldı; önce kırmızı olarak çalıştırılmadı.

## 7. Ölçüm ve v1 bitişi
- [x] 5.000 notluk üretilmiş kasa betiği (proje içine, `work/` altına üretir); SPEC'teki tüm ölçümler README'ye.
- [x] Özgün ikon (`Dev\ikonlar\iplik.ico` varsa onu kullan), `docs/MANUEL-TEST.md`, README "Varsayımlar".
- [x] SPEC bitiş ölçütlerini tek tek denetle; build/test/commit; push yok.

**7. taş kaydı (Claude, 2 Aralık 2026):**
- `araclar/kasa-uret.ps1`: belirlenimci 5.000 notluk kasa (7,6 MB).
- `araclar/olcum.ps1` ve uygulamada `--olcum` kipi: hazır olma süresi, pencere açıkken ve tepsideyken bellek, boşta işlemci. Ölçüm tablosu README'de.
- `araclar/ikon-uret.ps1`: `Iplik.App/iplik.ico` (7 boyut). Uygulama ve MCP sunucusu bunu kullanıyor; `Dev\ikonlar\iplik.ico` varsa o öncelikli. Sürüm 1.0.0.
- Bellek çalışması:
  - Pencere kapanınca yığın sıkıştırılıyor ve çalışma kümesi kırpılıyor. Tepside 291 MB'tan 8,7 MB'a iniyor.
  - Pencere açıkken yükün ~95 MB'ı WPF'nin ekran kartıyla çizimi. İsteğe bağlı "Düşük bellek kipi (yazılımla çizim)" ayarı eklendi (208 MB).
  - Pencere açıkken 150 MB hedefi bu yapıyla (WPF + AvalonEdit + 5.000 notun bellekteki dizini) sağlanamadı.
- Bulunan sorunlar:
  - Windows PowerShell 5.1, BOM'suz UTF-8 betikleri ANSI okuyup Türkçe karakterleri bozuyordu. Betikler BOM'lu kaydedildi.
  - Bu makinede virüs tarayıcısı yeni derlenmiş programın ilk çalıştırmasını ~10 sn geciktiriyor (ilk ölçüm 12,2 sn çıkmıştı). Ölçüm betiğine ısınma çalıştırması eklendi.
- Testler: 298/298. Ayar testine düşük bellek kipi eklendi.

### SPEC bitiş ölçütleri denetimi

| Ölçüt (SPEC "Doğrulama") | Durum | Kanıt |
|---|---|---|
| `dotnet build -c Release` hatasız ve uyarısız, `dotnet test` hepsi geçer | ✅ | Temiz git kopyasında 0 uyarı, 298/298 |
| Ayrıştırma: kod bloğu dışlama, `\|` ve `#`, Türkçe `İ/ı` | ✅ | `NoteParserTests`, `TurkishTextTests` |
| Bağlantı çözümü: aynı ad, takma ad, hayalet | ✅ | `FixtureVaultTests` |
| Geri bağlantı ve bağlanmamış anma | ✅ | `FixtureVaultTests` |
| Arama sözdizimi, iki kültürde Türkçe duyarsızlık | ✅ | `SearchTests` (tr-TR, en-US, değişmez) |
| Yeniden adlandırma: tüm bağlantı biçimleri, kod blokları değişmez, geri alma | ✅ | `RenamePlannerTests` (6 senaryo, bayt bayt geri alma) |
| Atomik yazma, satır sonu/BOM koruma | ✅ | `VaultWriterTests` |
| Çöp ve işlem günlüğü | ✅ | `VaultWriterTests` |
| Yol güvenliği (kaçış tablosu) | ✅ | `VaultPathsTests` (45 satır + gerçek junction) |
| Gizli not süzme | ✅ | `IncrementalAndCacheTests`, `McpToolsTests` |
| Kozmos yerleşimi belirlenimci | ✅ | `GraphTests` |
| MCP: araç listesi salt okunur/yazma kipinde doğru | ✅ | `McpEndToEndTests` |
| MCP: gizli notlar hiçbir araçtan sızmaz | ✅ | `McpToolsTests.No_tool_output_leaks_hidden_notes` |
| MCP: üzerine yazma ve yol kaçışı reddedilir | ✅ | `McpToolsTests`, `McpEndToEndTests` |
| MCP: stdout'a MCP dışı çıktı yazılmaz (uçtan uca stdio) | ✅ | `McpEndToEndTests.Stdout_contains_only_json_rpc_messages` |
| Örnek kasada bağlantı sayıları elle hazırlanmış tabloyla birebir | ✅ | `beklenen-baglantilar.tsv` (62 satır) |
| Elle test listesi | ✅ yazıldı / kısmen denendi | `docs/MANUEL-TEST.md` (Claude'un denediği satırlar işaretli) |
| Ölçümler README'de (yöntem, makine, veri) | ✅ | README "Ölçümler" |
| Soğuk açılış ≤ 3 sn | ✅ | 1,37 sn |
| Önbellekli açılış ≤ 1 sn | ❌ | 1,06 sn |
| Arama p95 < 50 ms | ✅ | ~11 ms |
| Not açma < 100 ms | — ölçülmedi | Otomatik ölçüm yok; elle gözlemde anında |
| Boşta 60 sn CPU < %0,5 | ✅ | tek çekirdeğin %0,05'i |
| Tepside çalışma kümesi ≤ 60 MB | ✅ | 8,7 MB |
| Pencere açıkken ≤ 150 MB | ❌ | 291 MB (düşük bellek kipinde 208 MB) |
| MCP çağrısı ≤ 200 ms | ✅ | en kötü < 50 ms |
| Kozmos 2.000 düğüm ≤ 1 sn | ⚠️ | ısınmış 0,24–0,67 sn; süreçteki ilk çağrı 0,8–1,6 sn |
| Hafiflik: sürekli zamanlayıcı, saydam pencere, gölge, animasyon yok | ✅ | Kod taraması: yalnız tek seferlik geciktirici ve 300 ms toplama zamanlayıcısı |
| Tam ekran oyunda pencere üste çıkmaz, dizin yenileme ertelenir | ⚠️ kodda var, gerçek oyunla denenmedi | `Fullscreen.IsActive`, `VaultSession.IsBusy` |
| Ağ/telemetri yok | ✅ | Kod taraması: ağ API'si yok; MCP yalnız stdio |

## 8. Canlı önizleme ve Obsidian benzeri arayüz (v1.1)
- [x] Obsidian'daki gibi canlı önizleme: Markdown işaretleri yalnız imlecin ve seçimin olduğu satırlarda görünür.
- [x] Obsidian benzeri arayüz: sol simge şeridi, sekmeler, renkler, durum çubuğu.
- [x] Ayar: canlı önizleme aç/kapa. Build/test/commit; push kullanıcı onayıyla.

**8. taş kaydı (Claude, 2 Aralık 2026):**
- `Editing/Conceal.cs`: satır başına gizleme kuralı, saf işlev. Başlık, alıntı, liste/görev, wiki ve Markdown bağlantıları, satır içi kod, kalın, italik ve üstü çizili işaretlerini bulur. Kod bloklarında yalnız çit (```` ``` ````) gizlenir, dil adı kalır. Ön bilgiye dokunulmaz. 26 test.
- `Editing/LivePreview.cs`: AvalonEdit öğe üreteci. Gizlenen işaret yer kaplamaz; imleç gizli işaretin içine giremez. Liste işareti `•`, görev kutusu tıklanabilir `CheckBox`, `---` çizgi olur. İmleç satır değiştirince yalnız etkilenen satırlar yeniden çizilir.
- `LineContextCache`: kod bloğu ve ön bilgi hesabı, belge sürümü başına bir kez yapılır. Renklendirici ve önizleme bunu paylaşır.
- Renklendirmeye italik, üstü çizili, alıntı ve biten görev eklendi. Dış adresli Markdown bağlantıları da bağlantı renginde gösteriliyor. Başlıklar büyüdü (H1 1,75×). Etiketler hap zeminli.
- Arayüz:
  - Üst düğme çubuğu kaldırıldı; yerine sol simge şeridi geldi (Segoe Fluent Icons, yoksa MDL2).
  - Not sekmeleri üstü yuvarlak; etkin sekme düzenleyiciyle aynı zeminde.
  - Notun üstünde yol, oku/düzenle simgesi ve günlük not okları var.
  - Altta durum çubuğu: durum mesajı, geri bağlantı, kelime ve karakter sayısı.
  - Palet Obsidian'a yakın: koyu `#1E1E1E`/`#262626`, açık `#FFFFFF`/`#F6F6F6`, vurgu moru.
  - Ağaç ve metin seçimleri vurgu renginde. Kaydırma çubukları ince.
  - Windows başlık çubuğu temayı izliyor (DWM koyu kip).
- Bulunan sorunlar:
  - Ekran yakalama betiği DPI'yı bilmediği için 125% ölçekte pencerenin sağı ve altı kesiliyordu. Yakalama betiğinde süreç DPI farkındalığı açıldı (yalnız deneme aracı).
  - Düzenleyicinin klavye odak çerçevesi (noktalı çizgi) kaldırıldı.
- Testler: **330/330** (Core+MCP 239, uygulama 91).
