# İplik 🧵

Windows için hafif, tamamen yerel ve bağlantılı not uygulaması.
Notlar seçtiğiniz bir klasörde düz Markdown (`.md`) dosyaları olarak durur ve birbirine `[[bağlantı]]` ile bağlanır. Yanındaki **İplik MCP sunucusu** sayesinde Claude aynı notlarda arama yapabilir, okuyabilir ve izin verirseniz not yazabilir.

> **Durum:** Geliştirme aşamasında. Çekirdek tamam (1. ve 2. taş), 201 test geçiyor. Çekirdekte şunlar var:
> - ayrıştırıcı, dizin, bağlantı çözümü, arama, hızlı geçiş
> - güvenli yazma, bağlantıları güncelleyen yeniden adlandırma, çöp, geri alma
> - artımlı güncelleme, önbellek, ayarlar
>
> Arayüz ve MCP sunucusu henüz yok. Ayrıntılar: [Şartname](docs/SPEC.md) · [Plan](docs/PLAN.md) · [Çekirdek API](docs/CONTRACT.md)

## Planlanan özellikler (v1)

- **Düz dosya, Obsidian uyumlu:** Notlar sıradan `.md` dosyalarıdır. `[[Not]]`, `[[Not|metin]]`, `[[Not#Başlık]]` bağlantıları, `#etiket`ler ve ön bilgi (frontmatter) desteklenir. Var olan bir Obsidian kasası da açılabilir.
- **Geri bağlantılar:** Bir nota kimlerin bağlandığı ve adının bağlantısız geçtiği yerler görünür. Bağlantısız anma tek tıkla bağlantıya çevrilir.
- **Hızlı yakalama:** `Ctrl+Alt+I` ile uygulama kapalıyken bile küçük bir kutu açılır, yazdığınız bugünün notuna eklenir.
- **Bugünün notu, şablonlar, hızlı geçiş (`Ctrl+O`), Türkçe duyarsız tam metin arama (`Ctrl+Shift+F`).**
- **Güvenli yeniden adlandırma:** Bir notun adı değişince bütün kasadaki bağlantılar güncellenir. Önce önizleme gösterilir, sonra tek adımda geri alınabilir.
- **Kozmos:** Notların ve bağlantılarının harita görünümü. Açık notun çevresini ya da bütün kasayı gösterir.
- **Asla veri kaybı yok:** Atomik kayıt, çöp klasörü, işlem günlüğü ve geri alma. Dışarıda değişen dosyalar algılanır.
- **Oyun dostu hafiflik:** Boştayken CPU ≈ %0, sürekli zamanlayıcı yok. Tam ekran oyun sırasında hiçbir pencere üste çıkmaz.

## Claude ile kullanım

`Iplik.Mcp.exe` yerelde çalışan bir MCP sunucusudur. Ağa çıkmaz ve uygulamanın açık olmasını gerektirmez.

- **Varsayılan salt okunur:** `notlari_ara`, `notu_oku`, `not_listesi`, `baglantilar`, `etiketler`, `bugunun_notu`, `proje_baglami`.
- **Yazma isteğe bağlı:** Ayarlar → Claude bölümünden açılır. Açılınca `not_olustur`, `nota_ekle`, `gunluge_ekle` araçları gelir. Silme ve üzerine yazma aracı yoktur.
- **Gizli notlar:** Ön bilgisinde `claude: kapali` olan notlar ve `Özel/` gibi kapalı klasörler Claude'a hiç görünmez.

Kurulum (Claude Code):

```powershell
claude mcp add iplik -- "C:\yol\Iplik.Mcp.exe" --kasa "C:\Users\<siz>\Documents\Iplik"
```

Projelerde önerilen düzen: `Projeler/<ad>/Bağlam.md` dosyasına amaç, kararlar ve açık sorular yazılır. Projenin `CLAUDE.md` dosyasına da şu satır eklenir: "Oturum başında `proje_baglami(<ad>)` çağır, sonunda yapılanları `Projeler/<ad>/Oturumlar/` altına yaz." Böylece Claude her oturumda kaldığı yerden devam eder.

## Gereksinimler

- Windows 10 / 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Derleme ve test

```powershell
dotnet build -c Release
dotnet test
```

veya `kur.bat`.

## Proje yapısı

| Proje | Görev |
|---|---|
| `Iplik.Core` | Ayrıştırma, dizin, arama, bağlantı grafiği, güvenli yazma (WPF'ye bağımlı değil) |
| `Iplik.Tests` | Core ve MCP testleri |
| `Iplik.App` | WPF arayüzü *(henüz yok)* |
| `Iplik.Mcp` | Claude için stdio MCP sunucusu *(henüz yok)* |
| `Iplik.App.Tests` | Arayüz testleri *(henüz yok)* |
