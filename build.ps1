# Builds dist\Deskhop.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No Visual Studio, SDK or NuGet needed.
# -Version 1.2.3 stamps that version into the program; without it, the one in the source is used.
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "C# compiler not found. Deskhop needs the .NET Framework 4.x that comes with Windows 10 and 11." }

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

$source = "$root\src\Deskhop.cs"
if ($Version) {
    $code = [IO.File]::ReadAllText($source) -replace '(Assembly(?:File)?Version)\("[^"]*"\)', "`$1(`"$Version.0`")"
    $source = Join-Path ([IO.Path]::GetTempPath()) 'Deskhop.versioned.cs'
    [IO.File]::WriteAllText($source, $code, (New-Object Text.UTF8Encoding $true))
}

& $csc /nologo /target:winexe /optimize /platform:anycpu `
    "/out:$dist\Deskhop.exe" `
    "/win32icon:$root\assets\deskhop.ico" `
    "/resource:$root\assets\deskhop-512.png,Deskhop.logo.png" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    $source
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

Write-Host "Built $dist\Deskhop.exe"
