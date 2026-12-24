# Works out the next version from the commits and writes, with git-cliff (settings in cliff.toml):
#   dist\version.txt    next version, for example 1.1.0; empty when nothing needs a release
#   dist\notes.md       notes for that version
#   dist\CHANGELOG.md   notes for every version
# Used by .github\workflows\release.yml. It downloads git-cliff to the temp folder and checks its hash.
$ErrorActionPreference = 'Stop'

$cliffVersion = '2.14.2'
$sha256 = '6ece2112b3f4af462190ecbea4aeb1315fff6af415629b597f84319073c31131'

$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

$folder = Join-Path ([IO.Path]::GetTempPath()) "git-cliff-$cliffVersion"
if (-not (Test-Path $folder)) {
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $zip = "$folder.zip"
    Invoke-WebRequest -UseBasicParsing -OutFile $zip "https://github.com/orhun/git-cliff/releases/download/v$cliffVersion/git-cliff-$cliffVersion-x86_64-pc-windows-msvc.zip"
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $sha256) { Remove-Item $zip; throw 'git-cliff: the download does not match the expected hash.' }
    Expand-Archive $zip $folder
}
$cliff = (Get-ChildItem $folder -Recurse -Filter git-cliff.exe | Select-Object -First 1).FullName
if (-not $cliff) { throw 'git-cliff.exe not found in the download.' }

Push-Location $root
try {
    $next = (& $cliff --bumped-version | Select-Object -Last 1)
    if ($LASTEXITCODE -ne 0 -or $next -notmatch '^v?(\d+\.\d+\.\d+)$') { throw "git-cliff did not return a version: '$next'" }
    $version = $Matches[1]
    if (git tag --list "v$version") {
        # only docs, ci and similar since the last release
        [IO.File]::WriteAllText("$dist\version.txt", '')
        Write-Host "Nothing to release since v$version."
        return
    }
    & $cliff --tag "v$version" --unreleased --strip all --output "$dist\notes.md"
    if ($LASTEXITCODE -ne 0) { throw 'git-cliff could not write the notes.' }
    & $cliff --tag "v$version" --output "$dist\CHANGELOG.md"
    if ($LASTEXITCODE -ne 0) { throw 'git-cliff could not write the changelog.' }
    [IO.File]::WriteAllText("$dist\version.txt", $version)
    Write-Host "Next version: $version"
}
finally { Pop-Location }
