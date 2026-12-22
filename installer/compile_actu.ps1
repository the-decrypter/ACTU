param([switch]$Preview)
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$BuildDir = Join-Path $Root "build"
New-Item -ItemType Directory -Force -Path $BuildDir | Out-Null

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "Windows .NET 4.x compiler not found at $csc" }
$fx  = Split-Path -Parent $csc
$wpf = Join-Path $fx "WPF"

$sources = Get-ChildItem -Path (Join-Path $Root "src") -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
$exeName = if ($Preview) { "ACTU-v7-preview.exe" } else { "ACTU.exe" }
$exeOut  = Join-Path $BuildDir $exeName
$icoPath = Join-Path $Root "assets\actu.ico"

$argsList = @(
    "/nologo",
    "/optimize",
    "/platform:x64",
    "/target:winexe",
    "/out:$exeOut",
    "/win32icon:$icoPath",
    "/reference:$fx\System.dll",
    "/reference:$fx\System.Core.dll",
    "/reference:$fx\System.Data.dll",
    "/reference:$fx\System.Drawing.dll",
    "/reference:$fx\System.Windows.Forms.dll",
    "/reference:$fx\System.Web.Extensions.dll",
    "/reference:$fx\System.Xaml.dll",
    "/reference:$wpf\WindowsBase.dll",
    "/reference:$wpf\PresentationCore.dll",
    "/reference:$wpf\PresentationFramework.dll"
) + $sources

$coverResources = Get-ChildItem -LiteralPath (Join-Path $Root "assets\covers") -Filter "*.jpg" |
    ForEach-Object { "/resource:$($_.FullName),ACTU.Cover.$($_.Name)" }
$argsList += $coverResources
if ($Preview) { $argsList += "/define:ACTU_DESIGN_PREVIEW" }

Write-Host "[Compile] Building the ACTU Windows desktop app..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "[OK] Compiled standalone native desktop app: $exeOut"
