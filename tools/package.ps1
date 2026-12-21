<#
.SYNOPSIS
    Publishes the manager as one self-contained exe, zips it as dist\MindOverMagicModManager-<version>.zip
    (the portable download, also used by self-update) and, when Inno Setup 6 is installed, builds
    dist\MindOverMagicModManager-Setup-<version>.exe from installer\MindOverMagicModManager.iss.

.DESCRIPTION
    The version comes from <Version> in Directory.Build.props. Runs the tests first.
    Scans the app's own assemblies for personal information before packaging (the bundled .NET
    runtime is not scanned: its compression dictionary contains ordinary English words and names).
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw 'No <Version> found in Directory.Build.props.' }

dotnet test (Join-Path $root 'tests\ModManager.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

$app = Join-Path $root 'src\ModManager.App\ModManager.App.csproj'
$out = Join-Path $root 'dist\publish'
if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }
dotnet publish $app -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$own = @(
    (Join-Path $root 'src\ModManager.App\bin\Release\net8.0-windows\win-x64\MindOverMagicModManager.dll'),
    (Join-Path $root 'src\ModManager.Core\bin\Release\net8.0\ModManager.Core.dll')
)
$patterns = @(':\Users\', ':\Coding\', '@gmail.')
$private = Join-Path $PSScriptRoot 'scan-patterns.txt'
if (Test-Path $private) { $patterns += Get-Content $private | Where-Object { $_.Trim() } }
foreach ($file in $own) {
    $bytes = [IO.File]::ReadAllBytes($file)
    $text = [Text.Encoding]::ASCII.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
    foreach ($pattern in $patterns) {
        if ($text.Contains($pattern)) { throw "$file contains '$pattern'; refusing to package it." }
    }
}

$exe = Join-Path $out 'MindOverMagicModManager.exe'
$zip = Join-Path $root "dist\MindOverMagicModManager-$version.zip"
if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path $exe, (Join-Path $root 'LICENSE') -DestinationPath $zip
Write-Host "Packaged $zip"

$iscc = @(
    (Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if ($iscc) {
    & $iscc "/DAppVersion=$version" "/DSourceExe=$exe" "/DOutputDir=$(Join-Path $root 'dist')" (Join-Path $root 'installer\MindOverMagicModManager.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
    Write-Host "Built dist\MindOverMagicModManager-Setup-$version.exe"
} else {
    Write-Warning 'Inno Setup 6 not found; skipped the installer. Install it from jrsoftware.org or winget (JRSoftware.InnoSetup).'
}
