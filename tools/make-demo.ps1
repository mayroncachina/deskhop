# Renders docs\demo.gif, the animation shown at the top of the README.
# It compiles the app's source together with tools\demo\MakeDemo.cs, so the monitors
# and the apps popup in the animation are drawn by the same code as the real app.
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$root = Split-Path $PSScriptRoot -Parent
$tmp = Join-Path ([IO.Path]::GetTempPath()) 'deskhop-demo'
New-Item -ItemType Directory -Force $tmp | Out-Null
$exe = Join-Path $tmp 'MakeDemo.exe'

& $csc /nologo /target:exe /optimize /main:DemoMaker "/out:$exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$root\src\Deskhop.cs" "$root\tools\demo\MakeDemo.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

& $exe (Join-Path $root 'docs\demo.gif')
if ($LASTEXITCODE -ne 0) { throw "Rendering failed." }
