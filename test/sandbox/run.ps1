# Installs a package from its winget manifests in a fresh Windows Sandbox, and
# uninstalls it, before the manifests are submitted to microsoft/winget-pkgs.
# In PowerShell 7, on an x86-64 host:
#
#   pwsh test/sandbox/run.ps1 -Manifests <folder> [-Out <folder>]
#
# The sandbox has neither winget nor the package's dependencies, which winget
# takes from its community source, so a package that depends on one that isn't
# there yet, as Koala does on Warlock, fails. It prints what each step added
# to, or left in, Windows' installed programs, keeps winget's output in -Out,
# and exits 1 unless both steps succeed.
#
# It runs out of sight. The desktop that nothing shows, and the sandbox's
# window and cleanup, are ChronoTV's test/sandbox/host.ps1 and
# hidden-desktop.ps1, fetched into third_party/ at the commit below. They
# refuse to run while Windows Sandbox does, and any wsb command, `wsb list`
# included, starts it.
param(
    [Parameter(Mandatory)] [string] $Manifests,
    [string] $Out
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# https://github.com/regulad/ChronoTV, master on 2026-12-29.
$commit = 'd067a335c44544d06f8e7352c5af11412d94fa8a'
$harness = Join-Path $PSScriptRoot "..\..\third_party\chronotv-$($commit.Substring(0, 8))\test\sandbox"
New-Item -ItemType Directory -Force $harness | Out-Null
foreach ($name in 'host.ps1', 'hidden-desktop.ps1') {
    if (Test-Path "$harness\$name") { continue }
    # A download that's cut short must not be left where it would be run.
    Invoke-WebRequest "https://raw.githubusercontent.com/regulad/ChronoTV/$commit/test/sandbox/$name" -OutFile "$harness\$name.part"
    Move-Item "$harness\$name.part" "$harness\$name"
}
. "$harness\host.ps1"

# The run on the hidden desktop takes these as its parameters.
$Manifests = (Resolve-Path $Manifests).Path
if (-not $Out) { $Out = [IO.Directory]::CreateTempSubdirectory('winget-sandbox-').FullName }
$Out = (Resolve-Path $Out).Path
$PSBoundParameters['Manifests'] = $Manifests
$PSBoundParameters['Out'] = $Out
Enter-HiddenDesktop $PSCommandPath $PSBoundParameters

$folders = (@(
        @($PSScriptRoot, 'C:\kit', 'true'),
        @($Manifests, 'C:\manifests', 'true'),
        @($Out, 'C:\out', 'false')
    ) | ForEach-Object {
        "<MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($_[0]))</HostFolder><SandboxFolder>$($_[1])</SandboxFolder><ReadOnly>$($_[2])</ReadOnly></MappedFolder>"
    }) -join ''
$xml = "<Configuration><Networking>Enable</Networking><MemoryInMB>8192</MemoryInMB><MappedFolders>$folders</MappedFolders></Configuration>"

$id = (wsb start --config $xml --raw | ConvertFrom-Json).Id
# For host.ps1's cleanup, if this script can't stop the sandbox.
Add-Content $record $id
try {
    wsb exec --id $id -r System -c 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\kit\quiet.ps1' | Out-Null
    if (-not (Wait-File "$Out\quiet.done" 3)) { throw 'The SYSTEM step never finished.' }
    Connect-Sandbox $id
    wsb exec --id $id -r ExistingLogin -c 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\kit\guest.ps1' | Out-Null
    if (-not (Wait-File "$Out\done" 20)) { throw 'The install never finished.' }
} finally {
    Stop-Sandbox $id
}

$result = Get-Content "$Out\result.txt"
$result
"Output: $Out"
if (($result -match '^FAILED') -or -not ($result -contains 'install: exit 0') -or -not ($result -contains 'uninstall: exit 0')) { exit 1 }
exit 0
