# Ölçümler

Yöntem: `araclar\olcum.ps1`. Betik `araclar\kasa-uret.ps1` ile 5.000 notluk belirlenimci bir kasa üretir (7,6 MB; Türkçe metin, bağlantılar, etiketler, görevler, kod blokları). Uygulamayı ölçüm kipinde (`--olcum`) önce önbelleksiz, sonra önbellekli çalıştırır; her seferinde 60 sn dokunmadan bekler. Yeni derlenmiş programın virüs tarayıcısınca ilk taranması ayrı bir ısınma çalıştırmasıyla ölçüm dışında bırakılır (bu makinede ~10 sn sürüyordu). Arama, MCP çağrısı ve Kozmos süreleri birim testlerinde ölçülür (`dotnet test --logger "console;verbosity=detailed"`).

Makine: 20 mantıksal çekirdek, Windows 11, NVIDIA ekran kartı; .NET 8.0.428, Release. Tarih: 2 Aralık 2026.

| Ölçüm | Sonuç | SPEC hedefi |
|---|---|---|
| Açılış, önbelleksiz (süreç başlangıcından dizin hazır olana) | 1,37 sn | ≤ 3 sn ✅ |
| Açılış, önbellekli | 1,06 sn | ≤ 1 sn ❌ (60 ms üstünde) |
| Tam metin arama, p95 (5.000 not, 200 sorgu) | ~11 ms | < 50 ms ✅ |
| Boşta işlemci, pencere açık, 60 sn | tek çekirdeğin %0,05'i (tüm işlemcinin %0,003'ü) | < %0,5 ✅ |
| Tepside çalışma kümesi (pencere kapatıldıktan sonra) | 8,7 MB | ≤ 60 MB ✅ |
| Pencere açıkken çalışma kümesi | 291 MB (özel bellek 242 MB, .NET yığını 61 MB) | ≤ 150 MB ❌ |
| Pencere açıkken, düşük bellek kipi (yazılımla çizim) | 208 MB (özel bellek 149 MB) | ≤ 150 MB ❌ |
| MCP çağrısı (ara/oku/bağlantılar/liste/etiketler) | ortalama 18–25 ms, en kötü < 50 ms | ≤ 200 ms ✅ |
| MCP sunucusu açılışı + `--sina` | 0,54 sn | — |
| Kozmos yerleşimi, 2.000 düğüm (yoğun yapay grafik) | ısınmış 0,24–0,67 sn; süreçteki ilk çağrı 0,8–1,6 sn | ≤ 1 sn (ısınmış ✅, ilk ❌) |

**Pencere açıkken bellek neden yüksek?** .NET yığını yalnız ~60 MB; 5.000 notun dizini de bunun içinde. Kalanın ~95 MB'ı WPF'nin ekran kartıyla çizim yükü. Ayarlar → Genel → "Düşük bellek kipi" bunu kapatır, karşılığında çizimi işlemci yapar. Geri kalanı .NET çalışma zamanı ile WPF/AvalonEdit'in kendi yükü. Pencere kapatılınca yığın sıkıştırılır ve kullanılmayan sayfalar Windows'a geri verilir. Oyun sırasında asıl önemli olan bu tepsi durumu: 8,7 MB.
