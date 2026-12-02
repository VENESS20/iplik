# Çekirdek (Core), MCP ve uygulama sözleşmesi — 1.–7. taş (v1.0.0)

`Iplik.Core`, `Iplik.Mcp` ve `Iplik.Tests` Claude tarafından yazıldı ve **derlenip test edildi** (.NET SDK 8.0.428, Release, 0 uyarı / 0 hata, 298/298 test).
Bu belge üç bölümden oluşur:
- 1. taş: okuma, dizin, arama
- 2. taş: yazma, güvenlik, ayarlar
- 3. taş: MCP sunucusu Core WPF/Win32'ye bağımlı değildir. Bütün türler değişmezdir veya saf işlevdir; `VaultSnapshot` iş parçacıkları arasında paylaşılabilir.

## Kullanım

```csharp
using Iplik.Core.Index;
using Iplik.Core.Search;
using Iplik.Core.Vault;

// Dizinleme (arka planda çağırın; iptal edilebilir)
var snapshot = VaultIndex.Build(new DiskVaultSource(kasaKlasoru), ct);

// Not ve bağlantılar
NoteEntry? not = snapshot.TryGet("Projeler/İplik/Bağlam.md");      // ".md" isteğe bağlı, büyük/küçük harf duyarsız
var giden   = snapshot.OutgoingLinks(not.Path);                      // ResolvedLink: Target (null = hayalet), Ambiguous, GhostKey
var geri    = snapshot.Backlinks(not.Path);                          // kendine bağlantılar hariç; LineText ≤ 200 karakter
var anmalar = snapshot.UnlinkedMentions(not.Path);                   // Mention: Span özgün metinde, "[[...]]"e çevirmek için
var hedef   = snapshot.ResolveDetailed("Bağlam", fromPath: not.Path); // otomatik tamamlama / Ctrl+Tık
var hayaletler = snapshot.Ghosts();
var etiketler  = snapshot.Tags();                                    // TagCount(Name, NoteCount)

// Arama
var sonuc = VaultSearch.Run(snapshot, "çay -kahve etiket:proje yol:Günlük/ \"tam ifade\"", limit: 50, ct);
var hizli = QuickSwitcher.Match(snapshot, "zet", limit: 20, recentPaths: sonAcilanlar);
string bag = QuickSwitcher.LinkTextFor(snapshot, hizli[0].Note);    // [[...]] içine yazılacak metin

// Tek not ayrıştırma (düzenleyici renklendirmesi için)
ParsedNote p = NoteParser.Parse(yol, metin);                         // Headings, Links, Tags, Tasks, ExcludedSpans, LineStarts

// Türkçe metin
TurkishText.Fold("Süt ve Çay")      == "sut ve cay";                  // arama: harf + aksan duyarsız
TurkishText.FoldCase("ŞÇĞÜÖI")      == "şçğüöi";                      // ad/bağlantı: yalnız harf duyarsız (ş≠s), İ/I/ı/i aynı
TurkishText.FoldWithMap(satir, true)                                 // vurgulama için özgün konum eşlemesi
```

## Kurallar ve kararlar

- **Bağlantı çözümü** (`VaultSnapshot.ResolveDetailed`): Markdown bağlantıları ve `./`, `../` ile başlayan hedefler önce kaynağın klasörüne göre çözülür. `/` ile başlayan hedef kasa köküne göredir. `/` içeren hedef önce kökten tam yol, sonra yol sonu eşleşmesi (en kısa). Yalnız ad verilirse sıra şöyledir: **kaynakla aynı klasördeki not → en kısa yollu aynı adlı not (`Ambiguous = true`) → takma ad**. Karşılaştırma `FoldCase` iledir: `Çay` ≠ `Cay`, ama `ISMAIL` = `İsmail`. SPEC'teki "en kısa yol kazanır" kuralına Obsidian uyumu için "önce aynı klasör" eklendi.
- **Ek dosyalar** (`![[resim.png]]`, `[x](belge.pdf)`) not bağlantısı sayılmaz, `ParsedNote.Attachments` listesine girer. Uzantı listesi: `VaultPath.IsAttachment`. `[[v1.2 planı]]` gibi noktalı adlar not sayılır.
- **Kod dışlama:** Çitli bloklar (```` ``` ````/`~~~`, kapanış en az açılış uzunluğunda, kapanmayan blok dosya sonuna kadar sürer) ve satır içi kod (eşit uzunlukta ters tırnak dizileri arası). **Girintili (4 boşluk) metin kod sayılmaz**, çünkü Obsidian'da iç içe listelerle karışır.
- **Etiket:** Satır başı veya boşluk / `(` / `[` / `{` / `,` / `;` sonrasında `#` + harf/rakam/`_`/`-`/`/`. Yalnız rakam, `-`, `_` ve `/` içeren etiketler sayılmaz. Sondaki `/` atılır. Ön bilgi etiketleri `FromFrontmatter = true` ve `Line = -1` ile gelir.
- **Ön bilgi:** Yalnız ilk satırda başlar (BOM sonrası). Kapanış `---` veya `...` olmalıdır, yoksa gövde sayılır. Anahtarlar Türkçe katlanarak karşılaştırılır: `tags/tag/etiketler/etiket`, `aliases/alias/takma/takmaadlar`, `claude` (`kapali/kapalı/gizli/false/no/off/hayır` → `ClaudeHidden`). Etiketler virgül ve boşlukla bölünür, takma ad skaleri bölünmez.
- **Görevler:** `-`/`*`/`+` veya `1.`/`1)` + `[ ]`/`[x]`/`[X]`. Madde işaretsiz `[ ]` görev değildir.
- **Bağlanmamış anmalar:** En az 3 karakterlik ad veya takma ad, tam kelime (`Emreyle` sayılmaz), `FoldCase` ile aranır. Kod, ön bilgi ve bağlantı içindeki geçişler sayılmaz.
- **Arama:** Bütün terimler geçmelidir (ad veya metin). Puan = ad eşleşmesi başına 50 + geçiş sayısı (terim başına en çok 20) + ad tam eşleşirse 200. Sıra: puan ↓, değişme zamanı ↓, yol. Not başına en çok 5 satır. Yalnız hariç tutma içeren sorgu boş sonuç döndürür. Yalnız etiket/yol koşulu varsa koşula uyan bütün notlar döner (satırsız). Kod ve ön bilgi metni de aranır.
- **Hızlı geçiş puanları:** tam 1000 › önek 800–900 › kelime başı 650–700 › içerir 500–600 › baş harfler 450 › alt dizi 100–300. Takma ad −30, yol −10. Son açılanlara +5…+25. Eşitlikte kısa ad, sonra kısa yol, sonra ordinal yol.
- **Disk kaynağı:** `.` ile başlayan klasörler, `node_modules`, reparse point klasör ve dosyalar atlanır. 5 MB üstü (`maxParseBytes`) ve `\0` içeren dosyalar `IsParsed = false` ile yalnız adıyla dizinlenir. `ReadText` kasa dışını okumaz.
- **Sıralama ve belirlenimcilik:** `Notes` ordinal yol sırasındadır. Aynı girdi aynı çıktıyı verir. `tr-TR`, `en-US` ve değişmez kültürde testler aynıdır.

## PLAN'daki API'den sapmalar

| Plan | Gerçekleşen | Neden |
|---|---|---|
| `LinkRef.Kind = Wiki/Markdown/Embed` | `LinkRef.Syntax` (`Wiki`/`Markdown`) + `IsEmbed` | `![](x.md)` hem Markdown hem gömmedir. Çözüm kuralı sözdizimine bağlıdır. |
| `NoteEntry? Resolve(...)` | `Resolve` + `ResolveDetailed` → `LinkResolution(Note, Ambiguous)` | Arayüz belirsizlik uyarısı gösterecek. |
| `snapshot.Apply(...)`, `WithoutHidden`, yazma API'leri | 2. taşta eklendi | aşağıya bakın |

## Ölçüm (1. taş, 1 Aralık 2026)

20 mantıksal çekirdekli geliştirme makinesi, Release. Veri: bellekte üretilmiş 5.000 not (≈ 8,4 MB metin, Türkçe kelimeler, rastgele bağlantı/etiket), `PerformanceTests`.

| Ölçüm | Sonuç | SPEC hedefi |
|---|---|---|
| Dizinleme (ayrıştırma + bağlantı çözümü, diskten okuma hariç) | ~230–290 ms | soğuk açılış ≤ 3 sn |
| Tam metin arama, 200 sorgu | ortalama ~5 ms, p95 ~10–11 ms, en kötü ~21 ms | p95 < 50 ms |
| Hızlı geçiş p95 | ~3–4 ms | — |
| Bağlanmamış anmalar (bir not) | ~88 ms | — (arka planda çağrılmalı) |

## Bilinen sınırlar

- Arama katlaması aksanları Latin-1 ve Latin Extended-A/B aralığında (U+0000–U+024F) kaldırır. Vietnamca gibi diğer bileşik harfler yalnız küçük harfe çevrilir.
- Satır içi kod satırlar arasında sürmez (CommonMark'tan farklı).
- HTML yorumları (`<!-- -->`) ve Obsidian yorumları (`%% %%`) içindeki bağlantılar sayılır.
- `UnlinkedMentions` bütün kasayı tarar (ön eleme yapılır). Büyük kasada arayüz bunu arka planda ve tembel çağırmalıdır.

---

# 2. taş: yazma, güvenlik, artımlı güncelleme, ayarlar

## Kullanım

```csharp
using Iplik.Core.Index;
using Iplik.Core.Paths;
using Iplik.Core.Settings;
using Iplik.Core.Writing;

// Ayarlar (her zaman geçerli nesne; bozuk dosyada varsayılanlar + uyarı)
var ayar = IplikSettings.Load(ayarYolu, out string? uyari);
ayar.Save(ayarYolu);                                   // önce Normalize, atomik yazma

// Tek yazma kapısı: App için kaynak "kullanici", MCP için "claude"
var yazici = new VaultWriter(kasa, yedekKlasoru, JournalSources.User);
var r = yazici.Save("Klasör/Not.md", metin, expectedModifiedUtc: acilistakiZaman); // dışarıda değiştiyse Conflict
yazici.Create("Yeni.md", "...");                       // varsa AlreadyExists; ASLA üzerine yazmaz
yazici.Append("Günlük/2026-12-01.md", "- 10:00 not", underHeading: "Yapılanlar");
yazici.MoveToTrash("Eski.md");                         // .iplik/cop/Eski.md
yazici.ListTrash(); yazici.RestoreFromTrash(copYolu); yazici.DeleteForever(copYolu); yazici.PurgeTrash(ayar.TrashRetentionDays);
yazici.Journal(); yazici.Undo(kayitId); yazici.UndoLast(JournalSources.Claude);

// Yeniden adlandırma: önce plan (önizleme), onaydan sonra uygula
RenamePlan plan = RenamePlanner.Plan(snapshot, "Eski Ad.md", "Klasör/Yeni Ad");   // ".md" isteğe bağlı
RenamePlan klasor = RenamePlanner.PlanFolder(snapshot, "Projeler/A", "Arşiv/A");
// plan.FileCount dosyada plan.LinkCount bağlantı değişecek → kullanıcıya göster
yazici.Apply(plan);                                    // tek günlük kaydı; Undo ile tamamen geri alınır

// Dış değişiklikler (FileSystemWatcher olayları toplandıktan sonra)
snapshot = snapshot.Apply(new[] { new VaultChange(VaultChangeKind.Renamed, "Yeni.md", "Eski.md") }, kaynak);

// Önbellek
var onbellek = File.Exists(onbellekYolu) ? IndexCache.TryLoad(File.OpenRead(onbellekYolu)) : null;
snapshot = VaultIndex.Build(kaynak, onbellek, ct);     // snapshot.Stats: FilesRead / FilesReused
IndexCache.Save(snapshot, stream);

// Claude görünümü
var claudeIcin = snapshot.WithoutHidden(ayar.Claude.ToVisibility());

// Dışarıdan gelen yollar
if (!VaultPaths.TryResolve(kasa, kullaniciYolu, out SafePath? guvenli, out PathError hata)) { /* reddet */ }
```

## Güvenlik kuralları (testlerle güvence altında)

- **Tek kapı:** Kasaya yazan her kod `VaultWriter` kullanır. Her yol `VaultPaths.TryResolve` ile doğrulanır. Şunlar reddedilir:
  - boş yol, mutlak yol, sürücü harfi (`a:b.md` dahil), UNC ve `\\?\` önekli yollar
  - `..` parçaları
  - `:` (alternatif veri akışı) ve `<>"|?*`, denetim karakterleri
  - sonu nokta veya boşlukla biten parçalar
  - ayrılmış Windows adları (`CON`, `NUL`, `COM1`, `LPT9`, `COM¹`…)
  - `.` ile başlayan klasör ve dosyalar, `node_modules`
  - `.md` olmayan dosyalar
  - kasa dışına çıkan yollar
  - yol üzerindeki sembolik bağlantı ve bağlantı noktaları (junction)
- **Atomik yazma:** Aynı klasörde gizli geçici dosyaya (`.ad.xxxx.tmp`) yazılır, sonra `File.Replace` ile yer değiştirilir. Yeni dosyada `File.Move(overwrite: false)` kullanılır, böylece yarış durumunda da üzerine yazılmaz.
- **Biçim korunur:** Var olan dosyada UTF-8 BOM ve baskın satır sonu (CRLF/LF) korunur. Yeni dosya BOM'suz UTF-8 ve LF'dir.
- **Silme yok:** `MoveToTrash` notu `.iplik/cop/<aynı yol>` altına taşır; ad çakışırsa ` (2)` eklenir. Oluşturma işleminin geri alınması da notu silmez, çöpe taşır. Kalıcı silme yalnız iki yerde var, ikisi de yalnız çöpteki dosyalara dokunur:
  - `DeleteForever` (arayüz önce onay almalı)
  - `PurgeTrash` (saklama süresi dolanlar)
- **Yedek:** İçerik değiştiren her işlem önce eski baytları kasa dışındaki yedek klasörüne yazar (not başına son 20 sürüm).
- **İşlem günlüğü:** `.iplik/gunluk.json` (son 200 kayıt) ve `.iplik/cop.json`. Uygulama ve MCP aynı anda yazabildiği için her okuma-değiştirme-yazma `.iplik/kilit` dosya kilidiyle (en çok 5 sn bekleme) yapılır. 20 eşzamanlı yazıcıyla kayıp olmadığı sınandı. Bozuk durum dosyası `*.bozuk-<zaman>` adıyla kenara alınır ve boş başlanır.
- **Geri alma güvenli:** Her değişiklikte işlem sonrası SHA-256 özeti saklanır. Dosya sonradan değiştiyse geri alma hiçbir şey yapmaz ve `Conflict` döner, sonraki düzenlemeler ezilmez. Özgün konumda yeni bir not varsa `AlreadyExists` döner. Geri alma da günlüğe yazılır; geri almanın kendisi geri alınamaz.

## Yeniden adlandırma kuralları (`RenamePlanner`)

- Taşınan notlara giden bütün bağlantılar ve taşınan notların kendi göreli bağlantıları yeniden yazılır. Yalnız bağlantı aralıkları değişir; kod blokları, ön bilgi ve diğer metin bayt bayt korunur.
- **Wiki bağlantısı:**
  - Yalnız adla yazılmışsa ve yeni ad kasada tekse yeni ad yazılır.
  - Yeni ad başka notta da varsa, ya da bağlantı yol biçimindeyse (`a/b`, `../b`), uzantısız kasa yolu yazılır.
  - `#başlık`, `|görünen metin` ve `!` (gömme) korunur.
- **Markdown bağlantısı:** Kaynağa göreli kalır (`../Arşiv/A.md`). `/` ile başlayanlar köke göreli kalır. Boşluk `%20`, parantez `%28`/`%29` olur. Açılı ayraçlı (`<...>`) adres öyle kalır. Başlık parçası ve `"title"` korunur.
- Takma adla verilen bağlantılara dokunulmaz, çünkü takma ad notla birlikte taşınır.
- Değişmez (testte 6 senaryo): taşımadan önce X'e çözülen her bağlantı, taşımadan sonra X'in yeni yoluna çözülür. Hayaletler değişmez.
- `Apply` önce bütün hedefleri ve plandaki metinlerin diskteki metinle aynı olduğunu denetler (`Conflict` / `AlreadyExists`). Sonra düzenlemeleri, ardından taşımaları yapar. Bir adım başarısız olursa yapılanlar geri alınır. Yalnız harf büyüklüğü değişen yeniden adlandırma (`Cay` → `CAY`) desteklenir.

## Artımlı güncelleme ve önbellek

- `VaultSnapshot.Apply(changes, source)` yeni bir görüntü döndürür, eskisi değişmez. Yalnız değişen notlar okunur; bağlantılar bütün kasa için yeniden çözülür. 60 turluk rastgele işlem dizisinde her turda tam yeniden kurulumla birebir aynı sonuç verdi.
- Yok sayılan yerler (`.obsidian/`, `node_modules/`) ve `.md` olmayan dosyalar için gelen olaylar etkisizdir. Klasör yeniden adlandırma gibi toplu olaylarda veya izleyici taşmasında `VaultIndex.Build` çağrılmalıdır.
- `IndexCache`: gzip'li ikili biçim, sihirli sayı + sürüm. Yol + boyut + değişme zamanı eşleşirse metin diskten okunmaz. Bozuk, yarım veya başka sürümdeki önbellek `null` döner.
- Önbellek kasa metnini içerir. Bu yüzden `%LocalAppData%\Iplik\dizin\` altında, kullanıcıya özel bir yerde tutulmalıdır.

## Ayarlar ve Claude görünürlüğü

- `IplikSettings` varsayılanları: `Claude.AllowWrite = false`, `Claude.HiddenFolders = ["Özel"]`, `CaptureHotkey = "Ctrl+Alt+I"`, `TrashRetentionDays = 30`, `DailyFolder = "Günlük"`.
- `Normalize` sınır dışı ve geçersiz değerleri düzeltir: yazı boyutu 9–40, kasa dışını gösteren klasörler, `/` içeren tarih biçimi, geçersiz kısayol, saklama günü 1–3650, yinelenen veya boş gizli klasörler.
- `HotkeyGesture`: en az bir Ctrl/Alt/Win + tek tuş (A–Z, 0–9, F1–F24, adlı tuşlar). Biçim: `Ctrl+Alt+Shift+Win+Tuş`.
- `ClaudeVisibility.IsHidden`: ön bilgide `claude: kapali` olan notlar veya kapalı klasörlerdeki notlar. Klasör eşleşmesi harf büyüklüğüne duyarsızdır ve klasör sınırına bakar (`Özel` ≠ `Özellikler`).
- `WithoutHidden` sonucunda gizli notlar yokmuş gibi davranılır:
  - Onlara giden bağlantılar hayalet olur.
  - Onlardan gelen geri bağlantılar, anmalar ve arama sonuçları görünmez.

## Bilinen sınırlar (2. taş)

- Taşınan bir not, taşınmayan bir nota yalnız adla bağlanıyorsa ve yeni klasörde aynı adlı başka bir not varsa, "önce aynı klasör" kuralı yüzünden bağlantı başka nota dönebilir. Planlayıcı bu durumu henüz algılamıyor.
- Yeniden adlandırma sonrası boş kalan klasörler silinmez.
- `DiskVaultSource.GetInfo` yolu çağıranın verdiği harf büyüklüğüyle döndürür. Tam tarama ise diskteki yazılışı kullanır.

---

# 3. taş: İplik MCP sunucusu (`Iplik.Mcp`)

## Yapı

| Dosya | Görev |
|---|---|
| `Program.cs` | Argümanlar, `--sina`, stdio sunucusu. Günlük yalnız stderr'e gider (Warning ve üstü). |
| `McpOptions.cs` | `--kasa`, `--ayarlar`, `--yedek`, `--gunluk`, `--sina`. Varsayılanlar `%AppData%\Iplik\settings.json`, `%LocalAppData%\Iplik\yedek`, `%LocalAppData%\Iplik\mcp.log`. |
| `VaultService.cs` | Her çağrıda diskteki değişiklikleri alır (yol, boyut, zaman farkı → `VaultSnapshot.Apply`). Ayar dosyası değiştiyse yeniden okur. `Visible()` = `Current().WithoutHidden(...)`. |
| `IplikReadTools.cs` | 7 okuma aracı (`ReadOnly`, `Idempotent`, `OpenWorld = false`). |
| `IplikWriteTools.cs` | 3 yazma aracı (`Destructive = false`). Yalnız `AllowWrite` açıkken sunucuya eklenir. |
| `AccessLog` | `mcp.log`: `zaman<TAB>araç<TAB>yol|-<TAB>sonuç`. İçerik ve sorgu yazılmaz. |

## Araç sözleşmesi

- Not, yol (`/`, `\` veya `.md` içeriyorsa) ya da ad (`[[bağlantı]]` kurallarıyla) ile verilebilir. Yollar `VaultPaths.Validate` ile denetlenir ve `.md` yoksa eklenir.
- Hatalar `McpException` ile döner; istemci bunu `IsError = true` olarak görür. İletiler Türkçedir:
  - `Not bulunamadı: <girdi>`
  - `Geçersiz yol (<neden>).`
  - `Başlık bulunamadı: <başlık>`
  - `Bu yolda zaten bir not var veya bu yola yazılamaz.`
  - `Claude'un not yazma izni kapalı (İplik → Ayarlar → Claude).`
  - `İçerik boş.` / `İçerik çok uzun …`
- Yanıtlar en çok 100.000 karakterdir; kesilirse sonuna not düşülür. Yazma içeriği de en çok 100.000 karakterdir.
- `gunluge_ekle` satırı tek satıra indirir. Not yoksa `DailyTemplate` şablonundan (`{{tarih}}`, `{{saat}}`, `{{başlık}}`) ya da `# yyyy-MM-dd` ile oluşturur.
- `proje_baglami(proje)` yalnız tek klasör adı kabul eder (`/` ve `..` reddedilir). Proje klasörü `ProjectsFolder` (varsayılan `Projeler`) altındadır.
- Sunucu yönergesi (`ServerInstructions`) Claude'a şunları söyler: proje çalışmasına `proje_baglami` ile başla; gizli notları tahmin etmeye çalışma; yazma açıksa oturum özetini `Oturumlar/` altına yaz.

## Gizlilik kuralları (testlerle güvence altında)

- Claude'a giden her içerik `WithoutHidden` görünümünden gelir. Gizli notlar aramada, listede, etiket sayılarında, geri bağlantılarda, proje bağlamında ve bugünün notunda görünmez.
- Gizli bir notu adıyla veya yoluyla istemek, var olmayan not ile birebir aynı iletiyi verir.
- Yazmada gizli klasör, gizli not ve var olan not aynı iletiyi alır; böylece varlık sızmaz. `nota_ekle` gizli nota "bulunamadı" der.
- Görünür bir notun içindeki `[[Gizli Not]]` metni görünür içeriktir. Bu bağlantı `baglantilar` çıktısında "henüz yazılmamış" olarak listelenir.
- Stdout'a yalnız JSON-RPC satırları yazılır. Ham satır testi bunu her satırı JSON olarak ayrıştırarak denetler.

## Bilinen sınırlar

- Yazma izni sonradan açılırsa araçların görünmesi için Claude oturumu yeniden başlatılmalıdır. Kapatmak hemen etkilidir.
- Her çağrı kasayı yeniden listeler. 5.000 notta ~20 ms sürer; çok büyük kasalarda (50.000+) izleyiciye geçilebilir.
- Sunucu dizin önbelleğini kullanmaz; açılışta kasayı baştan okur (5.000 notta ~0,5 sn).


---

# 4. taş: WPF uygulaması (`Iplik.App`)

## Yapı

| Klasör / dosya | Görev |
|---|---|
| `App.xaml(.cs)` | Tek örnek (mutex + adlandırılmış kanal), ayarlar, kasa seçimi (`OpenFolderDialog`), tepsi. `ShutdownMode = OnExplicitShutdown`. `--kasa <klasör>` argümanı ayara yazılmaz. |
| `Infrastructure/Mvvm.cs` | `ObservableObject`, `RelayCommand`, `IUiDispatcher`, `IDebouncer` (tek seferlik; WPF'de `DispatcherTimer`, testte `ManualDebouncerFactory`). |
| `Services/VaultSession.cs` | Önbellekle arka planda dizinleme. `FileSystemWatcher` olayları 300 ms toplanır (tek seferlik `Threading.Timer`, yoklama yok). Klasör olayı veya taşmada tam tarama. `Notify` kendi yazmalarımızı hemen dizine yansıtır. Çıkışta önbellek yazılır. |
| `Services/AppPaths.cs` | `%AppData%\Iplik`, `%LocalAppData%\Iplik` (yedek, hata.log, dizin önbelleği). `IPLIK_DATA_DIRECTORY` ile tek klasöre yönlendirilebilir. `ErrorLog`: yalnız istisna ve yığın, not içeriği yazılmaz. |
| `Services/Shell.cs` | `SingleInstance`, `TrayIcon`, `AppIcon` (simge koddan çizilir). |
| `Editing/EditorText.cs` | Saf işlevler: `Classify`, `LineContext`, `TryGetLinkQuery`, `TryGetTagQuery`, `LinkAt`, `ToggleTask`, `NewNoteFileName`, `LineDiff`. |
| `Editing/AvalonSupport.cs` | `MarkdownColorizer` (yalnız görünür satırlar; kod/ön bilgi bağlamı belge sürümü başına bir kez), `SuggestionData` (tamamlama). |
| `Editing/ReadViewRenderer.cs` | Markdig → `FlowDocument`. Wiki bağlantıları önce `[metin](iplik:hedef)` biçimine çevrilir; satır sayısı korunur, böylece görev kutuları kaynak satıra eşlenir. |
| `ViewModels/` | `MainViewModel`, `NoteTabViewModel`, `QuickSwitcherViewModel`, `SearchViewModel`, `TreeNode`, dönüştürücüler. WPF denetimlerine bağımlı değiller, testlerde eşzamanlı çalışırlar. |
| `Views/MainWindow.xaml(.cs)` | Tek AvalonEdit düzenleyicisi. Her sekmenin kendi `TextDocument`'i olduğu için geri alma geçmişi korunur. Hızlı geçiş pencere içi bir katmandır (saydam pencere yok). |

## Kurallar

- Kasaya yazan her şey `Session.Writer` (kaynak `kullanici`) üzerinden geçer. Kayıt `expectedModifiedUtc` ile yapılır; dışarıda değişen dosya asla ezilmez, çakışma şeridi açılır.
- "Benimkini koru" diskteki sürümü yazıcının yedeğine alır, yani geri alınabilir. "Diskteki sürümü al" kaydedilmemiş değişiklikleri atar; arayüz önce onay ister.
- En çok 8 sekme açılır. Fazlasında en eski (çakışmasız) sekme kaydedilip kapatılır. Kaydedilemeyen sekme kapatılmaz.
- Pencere kapatılınca `Close()` ile yok edilir. Sekmeler `MainViewModel`'de yaşar; tepsiden açılınca geri gelir.
- Pencere kapanırken düzenleyici önce sekmeden ayrılır. Sekmeye yalnız kendi `TextDocument`'indeki değişiklikler yazılır. Bu kural pencere kapanışında notun boşalmasını önler; `MainWindowTests` ile güvence altında.

## Bilinen sınırlar (4. taş)

- Ana pencere açıkken çalışma kümesi ~270–350 MB; hedef ≤ 150 MB. 7. taşta ölçülüp azaltılacak.
- Henüz yok: tam ekran oyun algılama, arka plan dizin yenilemesini erteleme, koyu tema, ayarlar penceresi, yeniden adlandırma ve çöp arayüzü (5. taş), Kozmos (6. taş).
- Okuma görünümünde tablolar ve resimler düz metin olarak gösterilir. Dış bağlantılar (https) tıklanınca açılmaz.
- `[[` tamamlaması en çok 15 öneri gösterir.


---

# 5. taş: not işlemleri, günlük not, hızlı yakalama, ayarlar

## Çekirdek (`Iplik.Core.Writing`)

```csharp
NoteTemplates.Expand(metin, yerelZaman, baslik);       // {{tarih}} {{saat}} {{başlık}} {{baslik}}
NoteTemplates.List(snapshot, ayar);                    // ayar.TemplatesFolder altındaki notlar
DailyNotes.PathFor(ayar, gun);                         // "Günlük/2026-12-02.md" (boş klasör = kök)
DailyNotes.InitialText(ayar, snapshot, gun);           // ayar.DailyTemplate varsa genişletilmiş şablon, yoksa "# yyyy-MM-dd"
DailyNotes.TryGetDate(ayar, yol, out tarih);
QuickCapture.TargetPath(ayar, zaman);                  // günlük not veya ayar.InboxNote
QuickCapture.Append(yazici, ayar, snapshot, metin, zaman, prefix: null, target: null);  // "- SS:dd metin", sonraki satırlar "  " girintili
```

MCP `gunluge_ekle` aynı `QuickCapture.Append`'i `prefix: "(Claude) "` ile çağırır. Gizlilik denetimleri MCP'de kalır.

## Uygulama

- `MainViewModel` (partial `MainViewModel.Operations.cs`):
  - yeniden adlandırma: `PlanRename` / `PlanFolderRename` → `ApplyRename`
  - çöp: `TrashNote`, `TrashItems`, `RestoreFromTrash`, `DeleteForever`
  - geçmiş: `History(onlyClaude)`, `Undo(entry)`, `UndoLast(source)`
  - günlük not ve şablon: `OpenToday`, `OpenAdjacentDaily`, `Templates`, `NewFromTemplate`
  - hızlı yakalama: `Capture`
  - `Now` testte sabitlenir.
- `ApplyRename` açık sekmeleri yeni yola taşır (`NoteTabViewModel.Retarget`) ve dizine değişiklikleri hemen bildirir. `Undo` da yeniden adlandırmada sekmeleri geri taşır, ardından tam yeniden tarama yapar.
- Hızlı yakalama hedef not açıksa önce onu kaydeder. Böylece ekleme çakışma şeridi açmaz, sekme sessizce yenilenir.
- `SettingsViewModel` bir kopya üzerinde çalışır:
  - `TryApply` doğrular; hata varsa hedef ayarlar değişmez.
  - Claude Code komutunu ve Claude Desktop JSON'unu üretir.
  - `FindMcpExe` sunucuyu uygulamanın yanında veya geliştirme düzeninde arar.
  - `TestConnectionAsync` sunucuyu `--sina` ile çalıştırır.
- `Services/SystemServices.cs`:
  - `Fullscreen.IsActive` (`SHQueryUserNotificationState`; yoklama yok, gerektiğinde sorulur)
  - `GlobalHotkey` (`RegisterHotKey`, `MOD_NOREPEAT`)
  - `StartupRegistration` (HKCU Run, `--tepside`)
  - `Palette` (açık/koyu; "sistem" Windows uygulama temasını okur; fırçalar `DynamicResource` ile anında değişir)
- Tam ekran oyun ön plandayken:
  - hızlı yakalama kutusu açılmaz (isteğe bağlı tepsi bildirimi gösterilir)
  - `VaultSession.IsBusy` bekleyen dizin yenilemesini 10 sn aralıklarla erteler; değişiklikler kaybolmaz
- JSON durum ve ayar dosyaları UTF-8 BOM ile kaydedilmiş olsa da okunur (`FileOps.WithoutBom`).

## Kısayollar

`Ctrl+T` bugünün notu, `F2` yeniden adlandır/taşı, `Del` (ağaçta) çöpe taşı, `Ctrl+Alt+Z` son dosya işlemini geri al, genel `Ctrl+Alt+I` hızlı yakalama (ayarlanabilir).

## Bilinen sınırlar (5. taş)

- Kısayol sapması: SPEC'teki `Ctrl+Shift+Z` yerine `Ctrl+Alt+Z`, çünkü düzenleyicide `Ctrl+Shift+Z` metin için "yinele" kısayoludur.
- Düzenleyicinin kaydırma çubuğu koyu temada açık renkte kalıyor.
- Tam ekran davranışı gerçek bir oyunla denenmedi.
- Yazma izni açıldıktan sonra MCP araçlarının görünmesi için Claude oturumu yeniden başlatılmalı.
- Klasör silme (çöpe) arayüzü yok; yalnız notlar tek tek çöpe taşınır.


---

# 6. taş: Kozmos

## Çekirdek (`Iplik.Core.Graph`)

```csharp
var g = GraphModel.Global(snapshot, new GraphFilter(IncludeGhosts: true, OnlyLinked: false, Tag: "proje", Folder: null), maxNodes: 2000);
var y = GraphModel.Local(snapshot, "Kavramlar/Zettelkasten.md", depth: 2, GraphFilter.Default);   // merkez: y.CenterIndex
GraphLayout l = ForceLayout.Compute(g, new LayoutOptions(Iterations: 250, Size: 1000), ct, pinned: null);  // l.X[i], l.Y[i] ∈ [0, 1000]
```

- `GraphNode` alanları:
  - `Key`: not yolu veya `"?" + hayalet anahtarı`
  - `Label`
  - `Path`: hayaletse null
  - `IsGhost`
  - `Group`: en üst klasör, kök için `""`, hayalet için `"?"`
  - `Degree`: görünümdeki farklı komşu sayısı
  - `Backlinks`
- `GraphEdge(From < To, Weight)`: yönsüz; ağırlık iki yöndeki bağlantıların toplamı.
- Süzgeçler (etiket, klasör) grafiği daraltır. Kenarlar yalnız görünümdeki düğümler arasında kalır. "Yalnız bağlantılı" bu görünüm içindeki bağlantılara bakar. Yerel görünümde süzgeç merkeze uygulanmaz.
- `ForceLayout`:
  - belirlenimci (rastgelelik yok; paralel itme her düğüm için sabit sırayla toplanır)
  - 1.000+ düğümde en çok 160 adım
  - `pinned` ile sabitlenen düğümler yerinde kalır; bu durumda sonuç sığdırılmaz
  - iptal edilebilir

## Uygulama

- `KozmosViewModel` grafiği ve yerleşimi arka planda hesaplar; yeni istek eskisini iptal eder. `Release()` pencere kapanınca verileri bırakır.
- `GraphCanvas` tek `OnRender` içinde çizer: kenarlar tek `StreamGeometry`, düğüm boyu `3 + 1.6·√derece`, renk gruba göre (8 renk), hayaletler içi boş daire. Etiketler 80 düğüme kadar ya da yakınlaştırınca hepsi gösterilir; aksi hâlde yalnız merkez ve üzerine gelinen düğüm.
- Düğüme tıklamak notu açar. Hayalete tıklamak notu oluşturur.

## Ölçüm

2.000 düğüm, ~10.800 kenar (yapay, yoğun): yerleşim ısınmış hâlde 0,24–0,67 sn; süreçteki ilk çağrı 0,8–1,6 sn.

## Bilinen sınırlar

- Düğüm sürüklemek yerleşimi yeniden hesaplamaz, yalnız o düğümü taşır.
- Kozmos penceresindeki düğme ve kutular koyu temada açık renkte kalır; okunur, ama temaya uymaz.
- İlk açılışta 2.000 düğümlük yerleşim 1 sn'yi aşabilir.


---

# 7. taş: ölçüm ve bitiş

- Ölçüm kipi: `Iplik.exe --kasa <klasör> --olcum <çıktı.json> [--olcum-sure <sn>]`. Dizin hazır olunca şunları ölçer, JSON yazar ve çıkar:
  - hazır olma süresi
  - pencere açıkken bellek (çalışma kümesi, özel bellek, yönetilen yığın)
  - boşta işlemci
  - pencere kapatıldıktan sonra tepsideki bellek

  Betik: `araclar/olcum.ps1`; deneme kasası: `araclar/kasa-uret.ps1`.
- `Memory.TrimForTray()`: ana pencere kapanınca (tepside kalınacaksa) yığın sıkıştırılır ve `SetProcessWorkingSetSize(-1, -1)` ile çalışma kümesi kırpılır.
- `IplikSettings.SoftwareRendering` ("Düşük bellek kipi"): açılışta `RenderOptions.ProcessRenderMode = SoftwareOnly`. Ölçümde ~95 MB daha az bellek. Uygulama yeniden başlatılınca etkili olur. `IPLIK_YAZILIM_CIZIM=1` ortam değişkeni de aynı işi yapar.
- Simge: `Iplik.App/iplik.ico`, `araclar/ikon-uret.ps1` ile üretilir. `Dev\ikonlar\iplik.ico` varsa derlemede o kullanılır.
- Bütün `.ps1` betikleri UTF-8 **BOM'lu** kaydedilmelidir. Windows PowerShell 5.1 BOM'suz dosyaları ANSI okur ve Türkçe karakterleri bozar.
- SPEC bitiş ölçütlerinin satır satır durumu: `docs/PLAN.md` → "SPEC bitiş ölçütleri denetimi".

# 8. taş: canlı önizleme ve arayüz (v1.1)

- `Conceal.Line(line, inCode, inFrontmatter) → IReadOnlyList<Concealment>`: sıralı, çakışmasız gizleme aralıkları döner. Türler:
  - `Hide`: işaret gizlenir.
  - `Bullet`: liste işareti `•` olur.
  - `TaskOpen` / `TaskDone`: görev kutusu.
  - `Rule`: `---` çizgi olur.

  `Conceal.Render` görünen metni üretir (testler için).
- `LivePreviewGenerator(cache, isRawLine, toggleTask, palette)`: `TextView.ElementGenerators`'a eklenir. `Enabled = false` iken hiçbir şey gizlemez.
- `LineContextCache.Get(TextDocument)`: belge sürümü değişmedikçe aynı `LineContext`'i döner.
- `EditorText.CountWords(string)`: boşlukla ayrılan sözcük sayısı.
- `IplikSettings.LivePreview` (varsayılan `true`): Ayarlar → Genel → "Canlı önizleme (Obsidian gibi)".
- Tema kaynakları:
  - `EtiketZemin`: vurgu rengi, %14 saydam.
  - `Ikonlar`: yazı tipi.
  - Biçemler: `SeritButon`, `KucukIkon`, `IkonSekme`, `NotSekmesi`, `GorevKutusu`.
  - Örtük `ScrollBar` biçemi.
  - `Palette.Apply`, `SystemColors.Highlight*` anahtarlarını da vurgu rengine çevirir.
- `TitleBar.Apply(window, dark)`: DWM özniteliği 20. Bütün pencereler `Loaded` olayında temaya göre ayarlanır.
