# Fetches what the builder needs that isn't a NuGet package into third_party/,
# each pinned, as CI does (.github/workflows/build.yml) and a local build
# needs:
#
# - WinGetSourceCreator's sources, from winget-cli at $WingetCliCommit, into
#   third_party/winget-cli (a sparse, blobless checkout of src/WinGetSourceCreator
#   alone), which src/WingetRegulad compiles. The release they come from is
#   the one whose WinGetUtil the builder takes from NuGet
#   (Microsoft.WindowsPackageManager.Utils in WingetRegulad.csproj): bump the
#   two together.
# - Komac, the x64 Windows binary of $KomacVersion, into
#   third_party/komac/komac.exe, checked by its SHA-256. The builder asks it
#   for the versions of a community package, in winget's own order
#   (AGENTS.md, "Dependencies").
#
# Each step is skipped where what it fetches is already there, at its pin.
$ErrorActionPreference = 'Stop'

# winget-cli's tag v1.30.320, read through GitHub's API on 2026-12-20.
$WingetCliCommit = 'e83fda9e19f52f1fc302935f7338bb6f0444d4d1'
# Komac isn't known to follow SemVer, so it's pinned to one release: GitHub's
# digest of komac-2.17.2-x86_64-pc-windows-msvc.exe, read through its API on
# 2026-12-20 (the release isn't marked immutable).
$KomacVersion = '2.17.2'
$KomacSha256 = '38a5a53b2291e959157a46a9ed2f20c1c66e9e238666780519650fcc8d37ad58'

$Root = Split-Path -Parent $PSScriptRoot
$ThirdParty = Join-Path $Root 'third_party'

$WingetCli = Join-Path $ThirdParty 'winget-cli'
$Head = if (Test-Path (Join-Path $WingetCli '.git')) { git -C $WingetCli rev-parse HEAD 2>$null }
if ($Head -ne $WingetCliCommit) {
    if (Test-Path $WingetCli) { Remove-Item -Recurse -Force $WingetCli }
    git init --quiet $WingetCli
    git -C $WingetCli remote add origin https://github.com/microsoft/winget-cli.git
    git -C $WingetCli sparse-checkout set --no-cone /src/WinGetSourceCreator/
    git -C $WingetCli fetch --quiet --depth 1 --filter=blob:none origin $WingetCliCommit
    if ($LASTEXITCODE) { throw "fetching winget-cli $WingetCliCommit failed" }
    git -C $WingetCli checkout --quiet FETCH_HEAD
    if ($LASTEXITCODE) { throw "checking out winget-cli $WingetCliCommit failed" }
    Write-Host "winget-cli: WinGetSourceCreator at $WingetCliCommit"
}

$Komac = Join-Path $ThirdParty 'komac\komac.exe'
if (-not (Test-Path $Komac) -or (Get-FileHash $Komac -Algorithm SHA256).Hash -ne $KomacSha256) {
    New-Item -ItemType Directory -Force (Split-Path $Komac) | Out-Null
    $Url = "https://github.com/russellbanks/Komac/releases/download/v$KomacVersion/komac-$KomacVersion-x86_64-pc-windows-msvc.exe"
    Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $Komac
    $Hash = (Get-FileHash $Komac -Algorithm SHA256).Hash
    if ($Hash -ne $KomacSha256) {
        Remove-Item $Komac
        throw "$Url has SHA-256 $Hash, not the pinned $KomacSha256"
    }
    Write-Host "komac: $KomacVersion"
}
