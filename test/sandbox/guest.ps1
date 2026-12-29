# run.ps1's second step, as Windows Sandbox's user (Windows PowerShell 5.1):
# installs App Installer from microsoft/winget-cli's latest release, then the
# package in C:\manifests, then uninstalls it. C:\out\result.txt says what
# each step added to, or left in, Windows' list of installed programs.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:DO_NOT_TRACK = '1'

function Note($line) { Add-Content C:\out\result.txt $line }

function Get-Installed {
    $keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
    'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object DisplayName |
        ForEach-Object { "$($_.DisplayName) | $($_.DisplayVersion) | $($_.Publisher) | $($_.PSChildName)" }
}

try {
    $release = 'https://github.com/microsoft/winget-cli/releases/latest/download'
    Invoke-WebRequest "$release/DesktopAppInstaller_Dependencies.zip" -OutFile "$env:TEMP\deps.zip" -UseBasicParsing
    Invoke-WebRequest "$release/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle" -OutFile "$env:TEMP\winget.msixbundle" -UseBasicParsing
    Expand-Archive "$env:TEMP\deps.zip" "$env:TEMP\deps" -Force
    Add-AppxPackage -Path "$env:TEMP\winget.msixbundle" -DependencyPath (Get-ChildItem "$env:TEMP\deps\x64\*.appx").FullName
    $winget = "$env:LOCALAPPDATA\Microsoft\WindowsApps\winget.exe"
    Note "winget $(& $winget --version)"
    # winget writes to stderr as it goes, which is no error of this script's.
    $ErrorActionPreference = 'Continue'
    & $winget settings --enable LocalManifestFiles 2>&1 | Out-File C:\out\winget.txt

    $before = @(Get-Installed)
    & $winget install --manifest C:\manifests --silent --accept-package-agreements --accept-source-agreements --disable-interactivity 2>&1 |
        Out-File C:\out\winget.txt -Append
    Note "install: exit $LASTEXITCODE"
    Get-Installed | Where-Object { $_ -notin $before } | ForEach-Object { Note "added: $_" }

    # The package goes, and what it depends on stays. An install with no
    # dependencies reads no source, so their agreements may still be unaccepted.
    & $winget uninstall --manifest C:\manifests --silent --accept-source-agreements --disable-interactivity 2>&1 |
        Out-File C:\out\winget.txt -Append
    Note "uninstall: exit $LASTEXITCODE"
    Get-Installed | Where-Object { $_ -notin $before } | ForEach-Object { Note "left: $_" }
} catch {
    Note "FAILED $_"
}
Set-Content C:\out\done ok
