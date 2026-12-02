<#
.SYNOPSIS
  README'deki uygulama ölçümlerini üretir: soğuk ve sıcak açılış, pencere açıkken ve tepsideyken bellek,
  boşta işlemci kullanımı, MCP sunucusu açılışı.
.DESCRIPTION
  Release derler, work\olcum-kasa yoksa 5.000 notluk kasayı üretir ve uygulamayı ölçüm kipinde iki kez çalıştırır
  (önbelleksiz ve önbellekli). Gerçek ayarlarınıza dokunmaz: veri klasörü work\olcum-veri'dir. Arama ve MCP çağrı
  süreleri birim testlerinde ölçülür (dotnet test --logger "console;verbosity=detailed").
#>
param(
    [int]$BostaSaniye = 60,
    [switch]$KasayiYenidenUret
)

$ErrorActionPreference = 'Stop'
$kok = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$work = Join-Path $kok 'work'
$kasa = Join-Path $work 'olcum-kasa'
$veri = Join-Path $work 'olcum-veri'
New-Item -ItemType Directory -Force $work | Out-Null

if ($KasayiYenidenUret -or -not (Test-Path $kasa)) { & (Join-Path $PSScriptRoot 'kasa-uret.ps1') -Hedef $kasa }

Write-Output 'Release derleniyor…'
dotnet build (Join-Path $kok 'Iplik.sln') -c Release -v q -nologo | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız.' }
$exe = Join-Path $kok 'Iplik.App\bin\Release\net8.0-windows\Iplik.exe'
$mcp = Join-Path $kok 'Iplik.Mcp\bin\Release\net8.0\Iplik.Mcp.exe'

if (Get-Process -Name Iplik -ErrorAction SilentlyContinue) { throw 'İplik çalışıyor; ölçümden önce kapatın (tek örnek kuralı).' }

function Calistir([string]$ad) {
    $cikti = Join-Path $work "olcum-$ad.json"
    Remove-Item $cikti -ErrorAction SilentlyContinue
    $env:IPLIK_DATA_DIRECTORY = $veri
    $p = Start-Process -FilePath $exe -ArgumentList @('--kasa', "`"$kasa`"", '--olcum', "`"$cikti`"", '--olcum-sure', $BostaSaniye) -PassThru
    if (-not $p.WaitForExit(($BostaSaniye + 120) * 1000)) { $p.Kill(); throw "$ad ölçümü zaman aşımına uğradı." }
    Remove-Item Env:\IPLIK_DATA_DIRECTORY
    return Get-Content $cikti -Raw | ConvertFrom-Json
}

# Isınma: yeni derlenmiş programlar ilk çalıştırmada virüs tarayıcısınca taranabilir (bu makinede ~10 sn).
# Bu süre uygulamaya ait olmadığından ölçüme katılmaz.
Write-Output 'Isınma çalıştırması…'
$isinmaVeri = Join-Path $work 'olcum-isinma'
$env:IPLIK_DATA_DIRECTORY = $isinmaVeri
$p = Start-Process -FilePath $exe -ArgumentList @('--kasa', "`"$kasa`"", '--olcum', "`"$(Join-Path $work 'olcum-isinma.json')`"", '--olcum-sure', 5) -PassThru
$p.WaitForExit(180000) | Out-Null
Remove-Item Env:\IPLIK_DATA_DIRECTORY
& $mcp --kasa $kasa --sina --ayarlar (Join-Path $work 'yok.json') --gunluk (Join-Path $work 'olcum-mcp.log') | Out-Null

if (Test-Path $veri) { Remove-Item $veri -Recurse -Force }
Write-Output "Soğuk açılış (önbellek yok), $BostaSaniye sn boşta bekleme…"
$soguk = Calistir 'soguk'
Write-Output "Sıcak açılış (önbellekle), $BostaSaniye sn boşta bekleme…"
$sicak = Calistir 'sicak'

$sw = [System.Diagnostics.Stopwatch]::StartNew()
& $mcp --kasa $kasa --ayarlar (Join-Path $veri 'yok.json') --gunluk (Join-Path $work 'olcum-mcp.log') --sina | Out-Null
$mcpMs = $sw.ElapsedMilliseconds

$tablo = @(
    [pscustomobject]@{ Olcum = 'Not sayısı'; Deger = $soguk.Notlar }
    [pscustomobject]@{ Olcum = 'Açılış, önbelleksiz (süreç başlangıcından dizin hazır olana)'; Deger = "$($soguk.HazirOlmaMs) ms ($($soguk.DiskOkunan) not diskten)" }
    [pscustomobject]@{ Olcum = 'Açılış, önbellekli'; Deger = "$($sicak.HazirOlmaMs) ms ($($sicak.OnbellektenGelen) not önbellekten)" }
    [pscustomobject]@{ Olcum = 'Pencere açıkken çalışma kümesi / özel bellek / yönetilen yığın'; Deger = "$($sicak.PencereAcik.WorkingSetMb) / $($sicak.PencereAcik.PrivateMb) / $($sicak.PencereAcik.ManagedHeapMb) MB" }
    [pscustomobject]@{ Olcum = "Boşta işlemci ($BostaSaniye sn, tek çekirdeğe göre)"; Deger = "%$($sicak.BostaCpuYuzdeTekCekirdek)" }
    [pscustomobject]@{ Olcum = 'Tepside çalışma kümesi / özel bellek / yönetilen yığın'; Deger = "$($sicak.Tepside.WorkingSetMb) / $($sicak.Tepside.PrivateMb) / $($sicak.Tepside.ManagedHeapMb) MB" }
    [pscustomobject]@{ Olcum = 'MCP sunucusu açılışı + --sina'; Deger = "$mcpMs ms" }
)
$tablo | Format-Table -AutoSize | Out-String -Width 200
$tablo | ConvertTo-Json | Out-File -Encoding utf8 (Join-Path $work 'olcum-ozet.json')
