<#
.SYNOPSIS
  Ölçüm için belirlenimci bir deneme kasası üretir (varsayılan: work\olcum-kasa, 5.000 not).
.DESCRIPTION
  Notlar Türkçe kelimeler, [[bağlantılar]], #etiketler, ön bilgi, görevler ve kod blokları içerir.
  Aynı tohumla her zaman aynı kasa üretilir. Yalnız hedef klasöre yazar; hedef varsa önce silinir.
#>
param(
    [string]$Hedef = (Join-Path $PSScriptRoot '..\work\olcum-kasa'),
    [int]$Sayi = 5000,
    [int]$Tohum = 20261202
)

$ErrorActionPreference = 'Stop'
$Hedef = [System.IO.Path]::GetFullPath($Hedef)
if (-not $Hedef.Contains('work')) { throw "Güvenlik: hedef 'work' klasörü altında olmalı: $Hedef" }
if (Test-Path $Hedef) { Remove-Item $Hedef -Recurse -Force }
New-Item -ItemType Directory -Force $Hedef | Out-Null

$rng = [System.Random]::new($Tohum)
$kelimeler = 'proje','karar','toplantı','çay','kahve','şartname','yazılım','ağaç','dizin','bağlantı','öneri','güncelleme',
    'İstanbul','Iğdır','ışık','gölge','kod','test','ölçüm','hız','fikir','zaman','günlük','rapor','müşteri','sunucu',
    'istemci','arayüz','çekirdek','okuma','yazma','not','kasa','iplik','harita','düğüm','kenar','etiket','şablon','çöp'
$klasorler = 'Projeler/İplik','Projeler/OyunPort','Kavramlar','Kişiler','Okumalar','Arşiv','Günlük',''
$utf8 = [System.Text.UTF8Encoding]::new($false)

function Ad([int]$i) {
    $k = $klasorler[$i % $klasorler.Count]
    if ($k -eq 'Günlük') { return 'Günlük/' + ([datetime]'2020-01-01').AddDays($i).ToString('yyyy-MM-dd') }
    $isim = "Not $i " + $kelimeler[$i % $kelimeler.Count]
    if ($k -eq '') { return $isim } else { return "$k/$isim" }
}

for ($i = 0; $i -lt $Sayi; $i++) {
    $yol = Ad $i
    $sb = [System.Text.StringBuilder]::new()
    if ($i % 5 -eq 0) {
        [void]$sb.Append("---`ntags: [$($kelimeler[$rng.Next($kelimeler.Count)]), deneme$($i % 7)]`n---`n")
    }
    [void]$sb.Append("# $([System.IO.Path]::GetFileName($yol))`n`n")
    $satir = 8 + $rng.Next(16)
    for ($s = 0; $s -lt $satir; $s++) {
        if ($s % 6 -eq 3) { [void]$sb.Append("- [ ] $($kelimeler[$rng.Next($kelimeler.Count)]) işi`n"); continue }
        $kelime = 8 + $rng.Next(14)
        for ($w = 0; $w -lt $kelime; $w++) {
            [void]$sb.Append($kelimeler[$rng.Next($kelimeler.Count)]).Append(' ')
            if ($rng.Next(30) -eq 0) {
                $hedefNot = $rng.Next([int]($Sayi * 1.02))   # ~%2 hayalet
                $ad = if ($hedefNot -lt $Sayi) { [System.IO.Path]::GetFileName((Ad $hedefNot)) } else { "Yazılmamış $hedefNot" }
                [void]$sb.Append("[[$ad]] ")
            }
            if ($rng.Next(90) -eq 0) { [void]$sb.Append("#etiket$($rng.Next(40)) ") }
        }
        [void]$sb.Append("`n")
    }
    if ($i % 25 -eq 0) { [void]$sb.Append("`n``````csharp`nvar x = ""[[kod içinde]]"";`n```````n") }
    $dosya = Join-Path $Hedef ($yol.Replace('/', '\') + '.md')
    [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($dosya)) | Out-Null
    [System.IO.File]::WriteAllText($dosya, $sb.ToString(), $utf8)
}

$boyut = (Get-ChildItem $Hedef -Recurse -File | Measure-Object Length -Sum).Sum
Write-Output ("{0} not üretildi ({1:N1} MB): {2}" -f $Sayi, ($boyut / 1MB), $Hedef)
