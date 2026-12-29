param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "The .NET Framework compiler was not found at $csc" }

$dist = Join-Path $root 'dist'
if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Force -Path $dist | Out-Null }
$out = Join-Path $dist 'ParserTests.exe'

$args = @(
    '/nologo',
    '/target:exe',
    '/langversion:5',
    '/codepage:65001',
    '/main:NiasDiagnostic.ParserTests',
    ('/out:"' + $out + '"'),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Management.dll',
    '/reference:System.Xml.dll',
    '/reference:System.Web.Extensions.dll',
    (Join-Path $root 'Models.cs'),
    (Join-Path $root 'ServiceLookup.cs'),
    (Join-Path $root 'DeviceLookup.cs'),
    (Join-Path $root 'EventDetails.cs'),
    (Join-Path $root 'CrashParser.cs'),
    (Join-Path $root 'EventRules.cs'),
    (Join-Path $root 'ProviderMessageFormatter.cs'),
    (Join-Path $root 'EventLogImporter.cs'),
    (Join-Path $root 'Scanner.cs'),
    (Join-Path $root 'EventSearch.cs'),
    (Join-Path $root 'IncidentBuilder.cs'),
    (Join-Path $root 'Guidance.cs'),
    (Join-Path $root 'DiagnosisText.cs'),
    (Join-Path $root 'ReportBuilder.cs'),
    (Join-Path $root 'ToolCatalog.cs'),
    (Join-Path $root 'ProbeHelpers.cs'),
    (Join-Path $root 'SpecProbe.cs'),
    (Join-Path $root 'AboutInfo.cs'),
    (Join-Path $root 'UpdateChecker.cs'),
    (Join-Path $root 'UpdateInstaller.cs'),
    (Join-Path $root 'tests\ParserTests.cs')
)

& $csc $args
if ($LASTEXITCODE -ne 0) { throw "Test build failed with exit code $LASTEXITCODE" }

& $out
exit $LASTEXITCODE
