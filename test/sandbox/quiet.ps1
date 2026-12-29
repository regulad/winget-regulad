# run.ps1's first step, as SYSTEM in Windows Sandbox (Windows PowerShell 5.1),
# before anything installs: sets DO_NOT_TRACK, so that a release's installer
# reports nothing from a test, as ChronoTV's test/sandbox/setup.ps1 does.
Stop-Service msiserver
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\msiserver' -Name Environment -Value @('DO_NOT_TRACK=1') -Type MultiString
[Environment]::SetEnvironmentVariable('DO_NOT_TRACK', '1', 'Machine')
Set-Content C:\out\quiet.done ok
