<div align="center">

<img src="docs/gorseller/simge.png" width="72" alt="İplik simgesi">

# İplik

**Windows için hafif, yerel ve bağlantılı not uygulaması**

![C#](https://img.shields.io/badge/C%23-.NET%208-512BD4)
![WPF](https://img.shields.io/badge/aray%C3%BCz-WPF-0078D4)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![Testler](https://img.shields.io/badge/otomatik%20test-345-2EA44F)

</div>

![İplik ana penceresi: solda not ağacı, ortada canlı önizleme, sağda geri bağlantılar](docs/gorseller/ana-pencere.png)

İplik, notları seçtiğiniz klasörde düz Markdown (`.md`) dosyaları olarak saklar ve `[[bağlantı]]` yazımıyla birbirine bağlar. Hesap veya internet gerektirmez. Var olan bir Obsidian kasasını da açabilir.

İsteğe bağlı MCP sunucusu sayesinde Claude gibi yapay zekâ asistanları, sizin izin verdiğiniz notlarda arama yapabilir.

## Özellikler

- **Canlı önizleme:** Markdown işaretleri yalnız imlecin olduğu satırda görünür, diğer satırlar biçimlenmiş durur.
- **Geri bağlantılar:** Bir nota nerelerden bağlanıldığını ve adının bağlantısız geçtiği yerleri gösterir.
- **Kozmos:** Notları ve aralarındaki bağlantıları harita olarak çizer.
- **Hızlı arama:** Türkçe karakterlere duyarsız tam metin arama. 5.000 notluk denemede aramaların %95'i yaklaşık 11 ms içinde bitti.
- **Güvenli yeniden adlandırma:** Not adı değişince bütün bağlantılar güncellenir. Önce önizleme gösterilir, işlem geri alınabilir.
- **Hızlı yakalama:** `Ctrl+Alt+I` ile her yerden bugünün notuna satır eklenir.
- **Veri güvenliği:** Otomatik ve atomik kayıt, çöp klasörü, işlem günlüğü ve geri alma.
- **Günlük notlar, şablonlar, etiketler, açık ve koyu tema.**

### Kozmos

![Kozmos penceresi: notlar düğüm, bağlantılar çizgi olarak görünüyor](docs/gorseller/kozmos.png)

## Kurulum

Gerekenler: Windows 10 veya 11 ve [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/VENESS20/iplik.git
cd iplik
dotnet run -c Release --project Iplik.App
```

İlk açılışta notların duracağı klasör sorulur. Pencere kapatılınca uygulama sistem tepsisinde çalışmaya devam eder.

## Kısayollar

| Kısayol | İşlev |
|---|---|
| `Ctrl+N` | Yeni not |
| `Ctrl+O` | Not adına göre hızlı geçiş |
| `Ctrl+Shift+F` | Bütün notlarda arama |
| `Ctrl+E` | Düzenleme ve okuma görünümü arasında geçiş |
| `Ctrl+T` | Bugünün notu |
| `Ctrl+G` | Kozmos |
| `Ctrl+Tık` | Bağlantıyı aç, not yoksa oluştur |
| `F2` | Yeniden adlandır veya taşı |
| `Ctrl+Alt+Z` | Son dosya işlemini geri al |
| `Ctrl+Alt+I` | Hızlı yakalama (her yerden) |

## Yapay zekâ asistanıyla kullanım

`Iplik.Mcp`, yerelde çalışan bir [MCP](https://modelcontextprotocol.io) sunucusudur ve kendisi ağa bağlanmaz. Asistanın okuduğu notlar, kullandığınız yapay zekâ hizmetine iletilir.

- Yazma ve düzenleme izinleri varsayılan olarak kapalıdır.
- `Özel/` klasörü ve ön bilgisinde `claude: kapali` yazan notlar asistana görünmez.
- Asistanın yaptığı değişiklikler kayda geçer ve geri alınabilir. Kalıcı silme aracı yoktur.

Kurulum adımları ve araç listesi: [docs/MCP.md](docs/MCP.md)

## Mimari

| Proje | Görev |
|---|---|
| `Iplik.Core` | Markdown ayrıştırma, dizin, arama, bağlantı grafiği ve güvenli yazma. Arayüzden bağımsızdır. |
| `Iplik.App` | WPF arayüzü (MVVM, AvalonEdit, Markdig) |
| `Iplik.Mcp` | MCP sunucusu |
| `Iplik.Tests` | Çekirdek ve MCP testleri |
| `Iplik.App.Tests` | Arayüz testleri |

Arayüz ve MCP sunucusu aynı çekirdeği kullanır, bu yüzden arama ve bağlantı kuralları ikisinde de aynıdır.

```powershell
dotnet test
```

## Bilinen eksikler

- Okuma görünümünde tablolar ve resimler düz metin olarak görünür.
- Kozmos penceresindeki bazı düğmeler koyu temada açık renk kalır.
- 5.000 notla pencere açıkken bellek kullanımı 291 MB ölçüldü, hedef 150 MB'tı. Tepsideyken 8,7 MB'a iner.

## Belgeler

[Şartname](docs/SPEC.md) · [Plan](docs/PLAN.md) · [Çekirdek ve MCP API](docs/CONTRACT.md) · [Ölçümler](docs/OLCUMLER.md) · [Tasarım kararları](docs/KARARLAR.md) · [Elle test listesi](docs/MANUEL-TEST.md)

## Geliştirme süreci

Bu proje yapay zekâ kodlama ajanlarının yardımıyla geliştirildi. Gereksinimler ve kararlar `docs/` altında, davranışlar otomatik testlerle kayıt altındadır.
