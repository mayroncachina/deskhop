# Builds the app icon (assets\deskhop.ico) and the PNGs from the logo, assets\deskhop.svg.
# Run it only when the logo changes; the outputs are committed to the repo.
# Renders the SVG with Edge (or Chrome) in headless mode, which every Windows 11 machine has.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'assets'
$svg = Join-Path $assets 'deskhop.svg'
$sizes = 16, 20, 24, 32, 40, 48, 64, 256

$browser = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw "Edge or Chrome is needed to render the SVG." }

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("deskhop-icon-" + [guid]::NewGuid())
New-Item -ItemType Directory $tmp | Out-Null

function Render-Svg([string]$svgText, [int]$px, [string]$outPng) {
    $page = Join-Path $tmp ("page-" + [guid]::NewGuid() + ".html")
    $html = "<!DOCTYPE html><html><head><style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block;width:${px}px;height:${px}px}</style></head><body>$svgText</body></html>"
    [IO.File]::WriteAllText($page, $html)
    $profile = Join-Path $tmp ("profile-" + [guid]::NewGuid())
    $args = @('--headless=new', '--disable-gpu', '--hide-scrollbars', "--user-data-dir=$profile",
              '--default-background-color=00000000', "--window-size=$px,$px", "--screenshot=$outPng", ([Uri]$page).AbsoluteUri)
    $p = Start-Process -FilePath $browser -ArgumentList $args -Wait -PassThru -WindowStyle Hidden
    if (-not (Test-Path $outPng)) { throw "Rendering failed ($browser exited with $($p.ExitCode))." }
}

$full = [IO.File]::ReadAllText($svg)
$full = $full -replace '<\?xml[^>]*\?>', ''
# Icons: trim the logo's outer margin so it reads well at 16 px.
$tight = $full -replace 'viewBox="[^"]*"', 'viewBox="35 56 1185 1185"'

$bigPng = Join-Path $tmp 'tight-1024.png'
Render-Svg $tight 1024 $bigPng
Render-Svg $full 512 (Join-Path $assets 'deskhop-512.png')   # README and About window

$src = [System.Drawing.Image]::FromFile($bigPng)
$entries = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($src, 0, 0, $s, $s)
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    if ($s -ge 256) {
        # PNG only for the big size; older readers expect classic DIB entries for the small ones
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    } else {
        $bw = New-Object System.IO.BinaryWriter $ms
        $bw.Write([uint32]40); $bw.Write([int32]$s); $bw.Write([int32]($s * 2))
        $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]0)
        $maskStride = [int]([Math]::Ceiling($s / 32.0) * 4)
        $bw.Write([uint32]($s * $s * 4 + $maskStride * $s))
        $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
        for ($y = $s - 1; $y -ge 0; $y--) {          # bottom-up BGRA
            for ($x = 0; $x -lt $s; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
            }
        }
        $bw.Write((New-Object byte[] ($maskStride * $s)))  # empty AND mask: alpha does the work
        $bw.Flush()
    }
    $entries += , $ms.ToArray()
    $bmp.Dispose()
}
$src.Dispose()

# ICO container
$fs = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $entries[$i].Length
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($e in $entries) { $w.Write($e) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'deskhop.ico'), $fs.ToArray())

Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
Write-Host "Saved assets\deskhop.ico and assets\deskhop-512.png"
