# Builds dist\Deskhop.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No Visual Studio, SDK or NuGet needed.
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "C# compiler not found. Deskhop needs the .NET Framework 4.x that comes with Windows 10 and 11." }

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

& $csc /nologo /target:winexe /optimize /platform:anycpu `
    "/out:$dist\Deskhop.exe" `
    "/win32icon:$root\assets\deskhop.ico" `
    "/resource:$root\assets\deskhop-512.png,Deskhop.logo.png" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$root\src\Deskhop.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

Write-Host "Built $dist\Deskhop.exe"
