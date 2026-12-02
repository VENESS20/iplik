# İplik 🧵

Windows için hafif, tamamen yerel ve bağlantılı not uygulaması.
Notlar seçtiğiniz bir klasörde düz Markdown (`.md`) dosyaları olarak durur ve birbirine `[[bağlantı]]` ile bağlanır. Yanındaki **İplik MCP sunucusu** sayesinde Claude aynı notlarda arama yapabilir, okuyabilir ve izin verirseniz not yazabilir.

> **Durum:** Geliştirme aşamasında. Hazır olanlar: çekirdek, Claude için MCP sunucusu, ana pencere, not işlemleri, bugünün notu, hızlı yakalama, ayarlar ve Kozmos bağlantı haritası (1.–6. taş). 298 test geçiyor. Kalan iş 7. taş: ölçüm, bellek, ikon, elle test listesi.
> Ayrıntılar: [Şartname](docs/SPEC.md) · [Plan](docs/PLAN.md) · [Çekirdek ve MCP API](docs/CONTRACT.md)

## Planlanan özellikler (v1)

- **Düz dosya, Obsidian uyumlu:** Notlar sıradan `.md` dosyalarıdır. `[[Not]]`, `[[Not|metin]]`, `[[Not#Başlık]]` bağlantıları, `#etiket`ler ve ön bilgi (frontmatter) desteklenir. Var olan bir Obsidian kasası da açılabilir.
- **Geri bağlantılar:** Bir nota kimlerin bağlandığı ve adının bağlantısız geçtiği yerler görünür. Bağlantısız anma tek tıkla bağlantıya çevrilir.
- **Hızlı yakalama:** `Ctrl+Alt+I` ile uygulama kapalıyken bile küçük bir kutu açılır, yazdığınız bugünün notuna eklenir.
- **Bugünün notu, şablonlar, hızlı geçiş (`Ctrl+O`), Türkçe duyarsız tam metin arama (`Ctrl+Shift+F`).**
- **Güvenli yeniden adlandırma:** Bir notun adı değişince bütün kasadaki bağlantılar güncellenir. Önce önizleme gösterilir, sonra tek adımda geri alınabilir.
- **Kozmos:** Notların ve bağlantılarının harita görünümü. Açık notun çevresini ya da bütün kasayı gösterir.
- **Asla veri kaybı yok:** Atomik kayıt, çöp klasörü, işlem günlüğü ve geri alma. Dışarıda değişen dosyalar algılanır.
- **Oyun dostu hafiflik:** Boştayken CPU ≈ %0, sürekli zamanlayıcı yok. Tam ekran oyun sırasında hiçbir pencere üste çıkmaz.

## Claude ile kullanım (MCP)

`Iplik.Mcp.exe` yerelde çalışan bir stdio MCP sunucusudur. Ağa çıkmaz ve İplik uygulamasının açık olmasını gerektirmez. Notları her çağrıda diskten güncel okur, yani uygulama, Obsidian veya Git ile yapılan değişiklikleri hemen görür.

| Araç | Ne yapar |
|---|---|
| `notlari_ara` | Türkçe duyarsız tam metin arama (`"ifade"`, `etiket:`, `yol:`, `-hariç`) |
| `notu_oku` | Notun tamamı veya bir başlığın bölümü (yol ya da adla) |
| `not_listesi` | Notlar, en yeni önce; klasör veya etiketle süzme |
| `baglantilar` | Giden bağlantılar, geri bağlantılar, henüz yazılmamış notlar |
| `etiketler` | Etiketler ve not sayıları |
| `bugunun_notu` | Bugünün günlük notu |
| `proje_baglami` | `Projeler/<ad>/Bağlam.md` + projedeki notların listesi |
| `not_olustur` * | Yeni not; var olanın üzerine **asla** yazmaz |
| `nota_ekle` * | Notun sonuna veya bir başlığın altına ekler; var olan metni değiştirmez |
| `gunluge_ekle` * | Bugünün notuna `- SS:dd (Claude) …` satırı |

\* Yazma araçları yalnız ayarlarda izin verilirse görünür. Silme, yeniden adlandırma ve üzerine yazma aracı **yoktur**. Claude'un her yazması İplik'in işlem günlüğüne `claude` kaynağıyla girer ve geri alınabilir.

**Gizlilik**
- Ön bilgisinde `claude: kapali` olan notlar ve kapalı klasörlerdeki notlar (varsayılan: `Özel/`) Claude'a hiç görünmez. Bu notlar aramada, listede ve bağlantılarda yer almaz. Adıyla istense bile, var olmayan bir not gibi "bulunamadı" yanıtı döner.
- `%LocalAppData%\Iplik\mcp.log` dosyasına yalnız zaman, araç adı, not yolu ve sonuç yazılır. Not içeriği ve arama metni yazılmaz.

### Kurulum

1. Derleyin: `dotnet build -c Release`. Sunucu şurada oluşur: `Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe`.
2. Sınayın. Bu komut kasa özetini ve araç listesini yazdırır:

   ```powershell
   & "C:\Users\<siz>\Desktop\Dev\iplik\Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe" --kasa "C:\Users\<siz>\Documents\Notlar" --sina
   ```

3. **Claude Code'a ekleyin.** `--scope user` ile bütün projelerde kullanılabilir:

   ```powershell
   claude mcp add --scope user iplik -- "C:\Users\<siz>\Desktop\Dev\iplik\Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe" --kasa "C:\Users\<siz>\Documents\Notlar"
   ```

4. **Claude Desktop** için `claude_desktop_config.json` dosyasına şunu ekleyin:

   ```json
   {
     "mcpServers": {
       "iplik": {
         "command": "C:\\Users\\<siz>\\Desktop\\Dev\\iplik\\Iplik.Mcp\\bin\\Release\\net8.0\\Iplik.Mcp.exe",
         "args": ["--kasa", "C:\\Users\\<siz>\\Documents\\Notlar"]
       }
     }
   }
   ```

5. **Yazma izni** (isteğe bağlı): İplik'te **Ayarlar → Claude** sekmesinden açılır. Aynı sekmede kapalı klasörler, kopyalanabilir kurulum komutları ve "Bağlantıyı sına" düğmesi var. Elle düzenlemek isterseniz `%AppData%\Iplik\settings.json`:

   ```json
   { "Claude": { "AllowWrite": true, "HiddenFolders": ["Özel"] } }
   ```

   Yazma araçlarının listelenmesi için Claude oturumunu yeniden başlatın. İzni kapatmak çalışan sunucuda hemen etkili olur.

Seçenekler: `--kasa <klasör>` (verilmezse ayarlardaki kasa kullanılır), `--ayarlar <settings.json>`, `--yedek <klasör>`, `--gunluk <mcp.log>`, `--sina`.

### Projelerde önerilen düzen

- `Projeler/<ad>/Bağlam.md`: amaç, kararlar, açık sorular.
- `Projeler/<ad>/Oturumlar/`: Claude'un oturum özetleri.
- Projenin `CLAUDE.md` dosyasına şu satır eklenir: "Oturum başında `proje_baglami("<ad>")` çağır; sonunda yapılanları `not_olustur` ile `Projeler/<ad>/Oturumlar/` altına yaz."

Böylece Claude her oturumda kaldığı yerden devam eder.

## Ölçümler

20 mantıksal çekirdekli geliştirme makinesi, Release, üretilmiş 5.000 not (≈ 8,4 MB):

| Ölçüm | Sonuç | Hedef |
|---|---|---|
| Dizinleme (bellekten) | ~250 ms | — |
| Tam metin arama p95 | ~11 ms | < 50 ms |
| MCP sunucusu açılışı (diskten) | ~0,5 sn | — |
| MCP çağrısı (ara/oku/bağlantılar/liste/etiketler) | ortalama 18–25 ms, en kötü < 50 ms | ≤ 200 ms |

Uygulama ölçümleri (açılış, boşta CPU, bellek) 7. taşta eklenecek.

## Uygulamayı çalıştırma (4. taş)

```powershell
dotnet run -c Release --project Iplik.App
```

İlk açılışta kasa klasörü sorulur; seçim `%AppData%\Iplik\settings.json` dosyasına yazılır. Pencereyi kapatınca uygulama tepside kalır; tepsi menüsünden açılır veya kapatılır. Deneme için gerçek ayarlarınıza dokunmadan:

```powershell
$env:IPLIK_DATA_DIRECTORY = "$env:TEMP\iplik-deneme"; dotnet run -c Release --project Iplik.App -- --kasa "C:\Deneme\Notlar"
```

| Kısayol | İşlev |
|---|---|
| `Ctrl+N` | Yeni not ("Adsız", "Adsız 2"…) |
| `Ctrl+O` | Hızlı geçiş (bulanık, Türkçe duyarsız; sonuç yoksa Enter yeni not oluşturur) |
| `Ctrl+Shift+F` | Tam metin arama paneli |
| `Ctrl+E` | Düzenleme ↔ okuma görünümü (görev kutuları tıklanabilir) |
| `Ctrl+Tık` | Bağlantıyı aç; henüz yoksa oluştur |
| `[[` / `#` | Not adı / etiket tamamlama |
| `Ctrl+S`, `Ctrl+W`, `Ctrl+Tab` | Hemen kaydet, sekmeyi kapat, sekmeler arası geç |
| `Ctrl+T` | Bugünün notu (yoksa şablondan oluşturulur); ◀ ▶ ile günlük notlar arasında gezinme |
| `Ctrl+Alt+I` (her yerde) | Hızlı yakalama kutusu: Enter bugünün notuna (veya gelen kutusuna) `- SS:dd metin` ekler |
| `F2` | Yeniden adlandır / taşı (bütün bağlantılar güncellenir, önce onay istenir) |
| `Del` (ağaçta) | Çöpe taşı (kalıcı silmez) |
| `Ctrl+Alt+Z` | Son dosya işlemini geri al (oluşturma, yeniden adlandırma, çöp, Claude'un yazdıkları…) |
| `Ctrl+G` | Kozmos: notların bağlantı haritası. Açık notun çevresi (1–3 adım) veya tüm kasa; etiket, klasör ve hayalet süzgeçleri |

Kaydet düğmesi yoktur: yazdıktan 1 sn sonra otomatik kaydedilir. Not dışarıda (Obsidian, Claude, Git) değişirse kaydedilmemiş değişiklik yoksa sessizce yenilenir, varsa sarı şerit çıkar: **Diskteki sürümü al / Benimkini koru / Farkı göster**.

## Gereksinimler

- Windows 10 / 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Derleme ve test

```powershell
dotnet build -c Release
dotnet test -c Release
```

veya `kur.bat`.

## Proje yapısı

| Proje | Görev |
|---|---|
| `Iplik.Core` | Ayrıştırma, dizin, arama, bağlantı grafiği, güvenli yazma, ayarlar (WPF'ye bağımlı değil) |
| `Iplik.Mcp` | Claude için stdio MCP sunucusu (ModelContextProtocol C# SDK 2.4.0) |
| `Iplik.Tests` | Core ve MCP testleri (uçtan uca stdio dahil) |
| `Iplik.App` | WPF arayüzü (AvalonEdit 6.3.1, Markdig 1.6.0) |
| `Iplik.App.Tests` | Arayüz testleri (ViewModel'ler, yardımcılar, ekran dışı gerçek pencere) |
