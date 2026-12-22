# Claude ile kullanım (MCP)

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
| `bolum_degistir` ** | Bir başlığın altındaki bölümü değiştirir; önceki hâli yedeklenir |
| `cope_tasi` ** | Notu İplik'in çöpüne taşır; kalıcı silmez |

\* Yalnız **yazma izni** açıkken görünür. \*\* Yalnız yazma izniyle birlikte **düzenleme izni** de açıkken görünür. İki izin de varsayılan olarak kapalıdır. Kalıcı silme ve yeniden adlandırma aracı **yoktur**. Claude'un her yazması İplik'in işlem günlüğüne `claude` kaynağıyla girer ve geri alınabilir.

**Gizlilik**
- Ön bilgisinde `claude: kapali` olan notlar ve kapalı klasörlerdeki notlar (varsayılan: `Özel/`) Claude'a hiç görünmez. Bu notlar aramada, listede ve bağlantılarda yer almaz. Adıyla istense bile, var olmayan bir not gibi "bulunamadı" yanıtı döner.
- `%LocalAppData%\Iplik\mcp.log` dosyasına yalnız zaman, araç adı, not yolu ve sonuç yazılır. Not içeriği ve arama metni yazılmaz.

### Kurulum

1. Derleyin: `dotnet build -c Release`. Sunucu şurada oluşur: `Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe`.
2. Sınayın. Bu komut kasa özetini ve araç listesini yazdırır:

   ```powershell
   & "C:\iplik\Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe" --kasa "C:\Users\<siz>\Documents\Notlar" --sina
   ```

3. **Claude Code'a ekleyin.** `--scope user` ile bütün projelerde kullanılabilir:

   ```powershell
   claude mcp add --scope user iplik -- "C:\iplik\Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe" --kasa "C:\Users\<siz>\Documents\Notlar"
   ```

4. **Claude Desktop** için `claude_desktop_config.json` dosyasına şunu ekleyin:

   ```json
   {
     "mcpServers": {
       "iplik": {
         "command": "C:\\iplik\\Iplik.Mcp\\bin\\Release\\net8.0\\Iplik.Mcp.exe",
         "args": ["--kasa", "C:\\Users\\<siz>\\Documents\\Notlar"]
       }
     }
   }
   ```

5. **Yazma ve düzenleme izni** (isteğe bağlı): İplik'te **Ayarlar → Claude** sekmesinden açılır. Aynı sekmede kapalı klasörler, kopyalanabilir kurulum komutları ve "Bağlantıyı sına" düğmesi var. Elle düzenlemek isterseniz `%AppData%\Iplik\settings.json`:

   ```json
   { "Claude": { "AllowWrite": true, "AllowEdit": false, "HiddenFolders": ["Özel"] } }
   ```

   Yazma araçlarının listelenmesi için Claude oturumunu yeniden başlatın. İzni kapatmak çalışan sunucuda hemen etkili olur.

Seçenekler: `--kasa <klasör>` (verilmezse ayarlardaki kasa kullanılır), `--ayarlar <settings.json>`, `--yedek <klasör>`, `--gunluk <mcp.log>`, `--sina`.

### Projelerde önerilen düzen

- `Projeler/<ad>/Bağlam.md`: amaç, kararlar, açık sorular.
- `Projeler/<ad>/Oturumlar/`: Claude'un oturum özetleri.
- Projenin `CLAUDE.md` dosyasına şu satır eklenir: "Oturum başında `proje_baglami("<ad>")` çağır; sonunda yapılanları `not_olustur` ile `Projeler/<ad>/Oturumlar/` altına yaz."

Böylece Claude her oturumda kaldığı yerden devam eder.
