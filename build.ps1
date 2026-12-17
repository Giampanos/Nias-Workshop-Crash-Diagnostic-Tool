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
$signingCert = Join-Path $root 'signing\NiasWorkshop-CodeSigning.cer'
if (Test-Path $signingCert) {
    $args += ('/resource:"' + $signingCert + '",NiasDiagnostic.signing.cer')
}
$args += $sources

Write-Host 'Compiling the Nias Workshop Diagnostic Tool...'
& $csc $args
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }

$signCert = Get-ChildItem Cert:\CurrentUser\My -ErrorAction SilentlyContinue |
    Where-Object {
        $_.Subject -eq 'CN=Nias Workshop' -and $_.HasPrivateKey -and
        ($_.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' })
    } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1
if ($signCert) {
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $signtool) {
        $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        if (Test-Path $kits) {
            $signtool = Get-ChildItem -Path $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1
        }
    }
    if (-not $signtool) { throw 'signtool.exe was not found. Install the Windows SDK to sign the build.' }
    $signtoolPath = if ($signtool.FullName) { $signtool.FullName } else { $signtool.Source }
    & $signtoolPath sign /fd SHA256 /sha1 $signCert.Thumbprint /tr http://timestamp.digicert.com /td SHA256 $out
    if ($LASTEXITCODE -ne 0) { throw "Code signing failed with exit code $LASTEXITCODE" }
    $signature = Get-AuthenticodeSignature -LiteralPath $out
    if ($signature.Status -ne 'Valid') { throw "Signature verification failed: $($signature.Status)" }
    Write-Host "Signed as Nias Workshop ($($signCert.Thumbprint))"
} else {
    Write-Host 'No Nias Workshop code-signing certificate is installed; build is unsigned.'
}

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
