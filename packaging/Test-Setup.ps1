# Run only on a clean Windows CI machine.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'CI only' }
$name = 'Korsar-Regattaberichte'
$setup = (Resolve-Path "dist\$name-Setup.exe").Path
$folder = Join-Path $env:RUNNER_TEMP 'Korsar Installation'
$app = Join-Path $folder "$name.exe"
$key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Maxl13116.$($name)_is1"
$links = @('DesktopDirectory','Programs') | ForEach-Object {
    Join-Path ([Environment]::GetFolderPath($_)) "$name.lnk"
}
if ((Test-Path $folder) -or (Test-Path $key) -or ($links | Where-Object { Test-Path $_ })) { throw 'Existing installation' }
function Invoke-SetupTest([string]$Path, [string]$Extra = '') {
    $result = Start-Process -FilePath $Path -WindowStyle Hidden -Wait -PassThru -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $Extra"
    if ($result.ExitCode -ne 0) { throw "$Path exited with $($result.ExitCode)" }
}
$shell = New-Object -ComObject WScript.Shell
foreach ($pass in 1,2) {
    Invoke-SetupTest $setup ('/DIR="' + $folder + '"')
    if ((Get-FileHash $app).Hash -ne (Get-FileHash "dist\$name.exe").Hash) { throw 'Installed binary mismatch' }
    foreach ($link in $links) {
        if (!(Test-Path $link) -or $shell.CreateShortcut($link).TargetPath -ne $app) { throw "Shortcut missing or invalid at $link" }
    }
    $entry = Get-ItemProperty $key
    if ($entry.DisplayVersion -ne "1.0.$env:GITHUB_RUN_NUMBER" -or $entry.DisplayName -ne $name) { throw 'Invalid uninstall entry' }
    Write-Host "OK  Setup pass $pass - desktop, Start menu and uninstall registration"
}
Invoke-SetupTest (Join-Path $folder 'unins000.exe')
if ((Test-Path $app) -or (Test-Path $key) -or ($links | Where-Object { Test-Path $_ })) { throw 'Uninstall incomplete' }
Write-Host 'OK  Uninstall removed app, shortcuts and registration'
