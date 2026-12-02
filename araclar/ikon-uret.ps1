<#
.SYNOPSIS
  İplik'in özgün simgesini (makara ve iplik) çok boyutlu .ico olarak üretir: Iplik.App\iplik.ico.
  Tasarım, tepsi simgesini çizen Iplik.App/Services/Shell.cs içindeki AppIcon ile aynıdır.
#>
param([string]$Hedef = (Join-Path $PSScriptRoot '..\Iplik.App\iplik.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Ciz([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $zemin = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 31, 58, 95))
    $g.FillEllipse($zemin, $s * 0.04, $s * 0.04, $s * 0.92, $s * 0.92)
    $makara = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 242, 201, 76))
    $g.FillRectangle($makara, $s * 0.30, $s * 0.26, $s * 0.40, $s * 0.48)
    $kenar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 236, 240, 245))
    $g.FillRectangle($kenar, $s * 0.24, $s * 0.20, $s * 0.52, $s * 0.08)
    $g.FillRectangle($kenar, $s * 0.24, $s * 0.72, $s * 0.52, $s * 0.08)
    $kalem = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 242, 201, 76)), ([Math]::Max(1.5, $s * 0.06))
    $g.DrawBezier($kalem, $s * 0.70, $s * 0.50, $s * 0.95, $s * 0.55, $s * 0.75, $s * 0.95, $s * 0.95, $s * 0.92)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$boyutlar = 16, 24, 32, 48, 64, 128, 256
$resimler = foreach ($b in $boyutlar) { , (Ciz $b) }

# ICO: başlık (6) + giriş başına 16 bayt + PNG verileri
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$boyutlar.Count)
$offset = 6 + 16 * $boyutlar.Count
for ($i = 0; $i -lt $boyutlar.Count; $i++) {
    $b = $boyutlar[$i]
    $w.Write([byte]($(if ($b -ge 256) { 0 } else { $b })))
    $w.Write([byte]($(if ($b -ge 256) { 0 } else { $b })))
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$resimler[$i].Length)
    $w.Write([uint32]$offset)
    $offset += $resimler[$i].Length
}
foreach ($r in $resimler) { $w.Write($r) }
$w.Flush()
[System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($Hedef), $out.ToArray())
Write-Output ("Simge yazıldı: {0} ({1} boyut, {2:N0} bayt)" -f [System.IO.Path]::GetFullPath($Hedef), $boyutlar.Count, $out.Length)
