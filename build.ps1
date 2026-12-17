$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "The Windows .NET Framework compiler was not found: $csc" }

$dist = Join-Path $root 'dist'
if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Force -Path $dist | Out-Null }
$out = Join-Path $dist 'Nias Workshop Diagnostic Tool.exe'
$sources = @(Get-ChildItem -Path $root -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw 'No C# source files found.' }

$args = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/langversion:5',
    '/codepage:65001',
    '/optimize+',
    '/warn:4',
    ('/win32manifest:"' + (Join-Path $root 'app.manifest') + '"'),
    ('/out:"' + $out + '"'),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Management.dll',
    '/reference:System.Xml.dll'
)
$icon = Join-Path $root 'app.ico'
if (Test-Path $icon) {
    $args += ('/win32icon:"' + $icon + '"')
    $args += ('/resource:"' + $icon + '",NiasDiagnostic.app.ico')
}
$logo = Join-Path $root 'brand-logo.png'
if (Test-Path $logo) { $args += ('/resource:"' + $logo + '",NiasDiagnostic.brand-logo.png') }
$args += $sources

Write-Host 'Compiling the Nias Workshop Diagnostic Tool...'
& $csc $args
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }

$desktop = [Environment]::GetFolderPath('Desktop')
if ($desktop -and (Test-Path $desktop)) {
    $desktopExe = Join-Path $desktop 'Nias Workshop Diagnostic Tool.exe'
    Copy-Item -LiteralPath $out -Destination $desktopExe -Force
    Write-Host "Copied to Desktop: $desktopExe"
} else {
    Write-Host 'Desktop folder not available; skipped the Desktop copy.'
}
$repoExe = Join-Path $root 'Nias Workshop Diagnostic Tool.exe'
Copy-Item -LiteralPath $out -Destination $repoExe -Force
Write-Host "Built: $out"
Write-Host "Updated repository copy: $repoExe"
