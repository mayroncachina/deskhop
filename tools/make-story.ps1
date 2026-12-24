# Exports the Instagram Story promo (tools\story\story.html) to dist\deskhop-story.mp4.
# Edge or Chrome, running hidden, draws and encodes it; nothing else needs to be installed.
#   .\tools\make-story.ps1                        full video, 1080x1920
#   .\tools\make-story.ps1 -Sheet 0.5,3,6.2       only dist\story-sheet.png with those moments
#   .\tools\make-story.ps1 -Sheet 0.5,3 -FromVideo   same, read back from the finished mp4
#   .\tools\make-story.ps1 -Gif                   docs\demo.pt.gif and docs\demo.gif (English) for the READMEs
param([double[]]$Sheet, [switch]$FromVideo, [switch]$Gif)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

$browser = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw 'Edge or Chrome is needed to render the video.' }

$port = 8931
$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("http://localhost:$port/")
$listener.Start()

$query = 'export'
if ($Gif) { $query = "gif" }
if ($Sheet) {
    $inv = [Globalization.CultureInfo]::InvariantCulture
    $query = 'sheet=' + (($Sheet | ForEach-Object { $_.ToString($inv) }) -join ',')
    if ($FromVideo) { $query += '&video' }
}
$userData = Join-Path ([IO.Path]::GetTempPath()) ('deskhop-story-' + [guid]::NewGuid().ToString('N'))
$proc = Start-Process $browser -PassThru -ArgumentList '--headless=new', '--no-first-run', '--disable-background-timer-throttling', "--user-data-dir=`"$userData`"", "`"http://localhost:$port/?$query`""

# The page may only fetch these two, and save these names.
$readable = @{ '/' = @("$PSScriptRoot\story\story.html", 'text/html; charset=utf-8'); '/dist/deskhop-story.mp4' = @("$dist\deskhop-story.mp4", 'video/mp4') }
$writable = @{ "deskhop-story.mp4" = $dist; "story-sheet.png" = $dist; "demo.gif" = "$root\docs"; "demo.pt.gif" = "$root\docs"; "gif-pt.png" = $dist; "gif-en.png" = $dist }
$result = $null
$deadline = (Get-Date).AddMinutes(9)
try {
    while (-not $result) {
        $wait = $listener.BeginGetContext($null, $null)
        while (-not $wait.AsyncWaitHandle.WaitOne(1000)) { if ((Get-Date) -gt $deadline) { throw 'Timed out.' } }
        $ctx = $listener.EndGetContext($wait)
        $path = $ctx.Request.Url.AbsolutePath
        $name = $ctx.Request.QueryString['name']
        if ($ctx.Request.HttpMethod -eq 'POST' -and $path -eq '/save') {
            if ($name -eq 'done') { $result = (New-Object IO.StreamReader($ctx.Request.InputStream, [Text.Encoding]::UTF8)).ReadToEnd() }
            elseif ($name -and $writable.ContainsKey($name)) {
                $file = [IO.File]::Create((Join-Path $writable[$name] $name))
                $ctx.Request.InputStream.CopyTo($file); $file.Close()
                Write-Host "Saved $name"
            }
        }
        elseif ($readable.ContainsKey($path) -and (Test-Path $readable[$path][0])) {
            $bytes = [IO.File]::ReadAllBytes($readable[$path][0])
            $ctx.Response.ContentType = $readable[$path][1]
            $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
        }
        else { $ctx.Response.StatusCode = 404 }
        $ctx.Response.Close()
    }
}
finally {
    $listener.Stop()
    if (-not $proc.HasExited) { cmd.exe /c "taskkill /PID $($proc.Id) /T /F >nul 2>&1" }
    Start-Sleep -Milliseconds 500
    Remove-Item -Recurse -Force $userData -ErrorAction SilentlyContinue
}
if ($result -like 'ERROR*') { throw $result }
Write-Host $result
