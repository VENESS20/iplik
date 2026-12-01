# Çekirdek (Core) sözleşmesi — 1. taş

`Iplik.Core` ve `Iplik.Tests` Claude tarafından yazıldı ve **derlenip test edildi** (.NET SDK 8.0.428, Release, 0 uyarı / 0 hata, 89/89 test). Core WPF/Win32'ye bağımlı değildir. Bütün türler değişmezdir veya saf işlevdir; `VaultSnapshot` iş parçacıkları arasında paylaşılabilir.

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
| `snapshot.Apply(...)`, `WithoutHidden`, yazma API'leri | henüz yok | 2. taş |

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
