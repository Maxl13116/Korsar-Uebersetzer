param([switch]$Live)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$null = New-Item -ItemType Directory -Force -Path 'dist','build'
$number = if ($env:GITHUB_RUN_NUMBER) { [int]$env:GITHUB_RUN_NUMBER } else { 0 }
$version = "1.0.$number.0"
"[assembly: System.Reflection.AssemblyVersion(`"$version`")]" | Set-Content -Encoding ascii -LiteralPath 'build\Version.cs'
& $compiler /nologo /target:exe /r:System.Drawing.dll /out:build\MakeIcon.exe packaging\MakeIcon.cs
if ($LASTEXITCODE) { throw 'Icon-Compiler fehlgeschlagen' }
& .\build\MakeIcon.exe
if ($LASTEXITCODE) { throw 'Icon fehlt' }
$sources = (Get-ChildItem -LiteralPath 'src' -Filter '*.cs').FullName
$options = @('/r:System.Security.dll','/nologo','/optimize+','/codepage:65001','/platform:x64','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Xml.Linq.dll')
$options += '/win32icon:build\Korsar.ico'
& $compiler @options /target:winexe /out:dist\Korsar-Regattaberichte.exe build\Version.cs @sources
if ($LASTEXITCODE) { throw 'Build fehlgeschlagen' }
& $compiler @options /target:exe /main:Korsar.Tests /out:build\Tests.exe build\Version.cs @sources tests\Tests.cs
if ($LASTEXITCODE) { throw 'Test-Build fehlgeschlagen' }
Push-Location build
try {
    & .\Tests.exe
    if ($LASTEXITCODE) { throw 'Tests fehlgeschlagen' }
    if ($Live) {
        & .\Tests.exe --live
        if ($LASTEXITCODE) { throw 'Online-Test fehlgeschlagen' }
    }
} finally { Pop-Location }
Get-FileHash -Algorithm SHA256 dist\Korsar-Regattaberichte.exe
