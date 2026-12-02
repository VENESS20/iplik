# İplik elle test listesi

Otomatik testlerin kapsamadığı veya gerçek Windows davranışı gerektiren durumlar. Her sürümden önce bir deneme kasasıyla çalıştırın; gerçek ayarlarınıza dokunmamak için:

```powershell
$env:IPLIK_DATA_DIRECTORY = "$env:TEMP\iplik-deneme"; dotnet run -c Release --project Iplik.App -- --kasa "C:\Deneme\Notlar"
```

İşaretler: ✅ geçti · ❌ kaldı · — denenmedi. Son sütun, Claude'un 2 Aralık 2026'da geçici kasa kopyasıyla yaptığı denemeyi gösterir.

## 1. Açılış ve kasa

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 1.1 | Ayar dosyası yokken uygulamayı aç | Kasa klasörü seçme penceresi çıkar; seçilen klasör ayara yazılır | — |
| 1.2 | Var olan bir Obsidian kasasını seç | `.obsidian` klasörü yok sayılır, notlar ve bağlantılar görünür; `.obsidian` içine hiçbir şey yazılmaz | — |
| 1.3 | Uygulamayı ikinci kez çalıştır | Yeni pencere açılmaz, ilk pencere öne gelir | — |
| 1.4 | Pencereyi kapat | Uygulama tepside kalır; tepsi simgesine sol tık pencereyi geri açar, sekmeler yerinde | ✅ |
| 1.5 | Tepsi menüsü → Çıkış | Bekleyen kayıtlar yazılır, süreç kapanır | — |

## 2. Yazma ve kayıt

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 2.1 | Bir nota yaz, 1 sn bekle, dosyayı Not Defteri'nde aç | Değişiklik diskte; sekmede ● işareti kaybolur | — |
| 2.2 | BOM'lu ve CRLF'li bir notu düzenle (örn. Not Defteri ile kaydedilmiş) | Kayıttan sonra BOM ve CRLF korunur | ✅ (testle) |
| 2.3 | Not açıkken onu Not Defteri'nde değiştir ve kaydet (İplik'te değişiklik yokken) | İplik sessizce yeni içeriği gösterir | — |
| 2.4 | İplik'te kaydetmeden yaz, aynı anda Not Defteri'nde değiştir | Sarı şerit: "Dosya dışarıda değişti"; "Farkı göster" iki sürümü gösterir; hiçbir sürüm sessizce ezilmez | — |
| 2.5 | Pencereyi bir not açıkken kapat | Not boşalmaz (4. taşta bulunan hatanın gerilemesi) | ✅ |

## 3. Bağlantılar ve gezinme

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 3.1 | `[[` yaz | Not önerileri açılır; Türkçe duyarsız (`cay` → Çay); Enter `[[Ad]]` yazar | — |
| 3.2 | `#` yaz (kelime başında) | Etiket önerileri | — |
| 3.3 | `Ctrl+Tık` var olan / olmayan bağlantı | Not açılır / not oluşturulup açılır | — |
| 3.4 | `Ctrl+O`, "zet" yaz, Enter | Zettelkasten açılır | ✅ |
| 3.5 | `Ctrl+E` | Okuma görünümü; görev kutusuna tıklamak `[ ]` ↔ `[x]` çevirir | ✅ (görünüm) |
| 3.6 | Sağ panel → Bağlanmamış anmalar → "Bağla" | Kaynak notta ad `[[Ad]]` olur | — |
| 3.7 | `Ctrl+Shift+F`, `etiket:proje -taslak` | Sonuçlar ve eşleşen satırlar; satıra tıklamak o satırı açar | — |

## 4. Not işlemleri

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 4.1 | Bir notu `F2` ile yeniden adlandır | "N dosyada M bağlantı" onayı; sonra bütün bağlantılar yeni ada döner | — |
| 4.2 | `Ctrl+Alt+Z` | Yeniden adlandırma tümüyle geri alınır | — |
| 4.3 | Ağaçta bir not seç, `Del` | Not `.iplik/cop/` altına gider; Çöp ve geçmiş → Geri yükle ile döner | — |
| 4.4 | Çöp ve geçmiş → Kalıcı sil | Onay sorulur; sonra dosya silinir | — |
| 4.5 | Sağ tık → Yeni not burada / Şablondan yeni not | Klasörde "Adsız" notu; şablon yer tutucuları dolu | — |

## 5. Günlük not ve hızlı yakalama

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 5.1 | `Ctrl+T` | Bugünün notu açılır (yoksa şablondan oluşur); ◀ ▶ günlük notlar arasında gezinir | ✅ |
| 5.2 | Pencere kapalıyken genel kısayol (varsayılan `Ctrl+Alt+I`), metin, Enter | Bugünün notuna `- SS:dd metin` eklenir | ✅ (`Ctrl+Alt+F9` ile) |
| 5.3 | Shift+Enter ile iki satır yaz | İkinci satır girintili devam eder | — |
| 5.4 | **Tam ekran bir oyun açıkken** kısayola bas | Kutu oyunun üstüne açılmaz; tepside bildirim çıkar (ayardan kapatılabilir) | — |
| 5.5 | Ayarlar'da kısayolu başka bir programın kullandığı bir kısayola çevir | Kayıttan sonra tepside uyarı | — |

## 6. Ayarlar ve Claude

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 6.1 | Ayarlar → Tema → koyu, Kaydet | Bütün pencere anında koyu olur; yazılar okunur | ✅ |
| 6.2 | Ayarlar → Claude → "Bağlantıyı sına" | Not sayısı, kapalı not sayısı ve araç listesi görünür | ✅ (testle) |
| 6.3 | "Kopyala" ile Claude Code komutunu al, PowerShell'de çalıştır, Claude Code'da "notlarımda X'i ara" de | Claude `notlari_ara` aracını kullanır; `Özel/` notları görünmez | — |
| 6.4 | Yazma iznini aç, Claude oturumunu yeniden başlat, "bugünün notuna şunu ekle" de | Satır `(Claude)` önekiyle eklenir; Çöp ve geçmiş → "Yalnız Claude" listesinde görünür ve geri alınabilir | — |
| 6.5 | Windows ile başlat'ı aç, oturumu kapatıp aç | İplik tepside başlar (pencere açılmaz) | — |
| 6.6 | Düşük bellek kipini aç, yeniden başlat | Pencere açıkken bellek ~95 MB daha az | ✅ (ölçümle) |

## 7. Kozmos

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 7.1 | Bir not açıkken `Ctrl+G` | Yerel harita; merkez halkalı, hayaletler içi boş daire | ✅ |
| 7.2 | Tüm kasa, hayaletleri gizle, etiket süzgeci | Sayılar durum satırında güncellenir | ✅ |
| 7.3 | Tekerlek, boş alanı sürükle, düğümü sürükle, düğüme tıkla | Yakınlaştırır, kaydırır, taşır, notu açar | — |

## 8. Hafiflik

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 8.1 | `araclar\olcum.ps1` | README'deki tablo yeniden üretilir | ✅ |
| 8.2 | Pencere kapalıyken bir oyunu 10 dakika oyna, Görev Yöneticisi'nde İplik'e bak | İşlemci ≈ %0, bellek (çalışma kümesi) < 60 MB | — |
| 8.3 | Oyun açıkken kasada dışarıdan bir notu değiştir | Dizin yenilemesi oyun kapanana kadar ertelenir; sonra değişiklik görünür | — |

## 9. Canlı önizleme ve arayüz (v1.1)

| # | Adım | Beklenen | Claude |
|---|---|---|---|
| 9.1 | `**kalın**`, `*italik*`, `~~çizili~~`, `` `kod` ``, `[[Not\|takma]]`, `[site](https://…)` içeren bir satır yaz, başka satıra geç | İşaretler kaybolur, biçim kalır; bağlantılarda yalnız görünen metin kalır | ✅ |
| 9.2 | İmleci o satıra geri getir | Bütün işaretler yeniden görünür ve düzenlenebilir | ✅ |
| 9.3 | `- [ ] görev` satırında, imleç başka satırdayken kutuya tıkla | Kutu işaretlenir; dosyada `[x]` olur; metin soluk ve üstü çizili | — |
| 9.4 | Ok tuşlarıyla gizli işaretlerin olduğu bir satırın üstünden geç | İmleç gizli işaretin içinde takılmaz; satıra girince işaretler açılır | — |
| 9.5 | Ayarlar → Genel → "Canlı önizleme"yi kapat | Bütün işaretler her satırda görünür | — |
| 9.6 | Açık ve koyu temayı değiştir | Şerit, sekmeler, etiket hapları, durum çubuğu ve Windows başlık çubuğu temayı izler | ✅ |
| 9.7 | Şeritteki her simgenin üstünde bekle, tıkla | İpucu çıkar; komut çalışır (yeni not, hızlı geçiş, arama, Kozmos, bugün, şablon, geçmiş, ayarlar) | — |
