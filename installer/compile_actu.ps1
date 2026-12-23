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
$exeName = if ($Preview) { "LMT-7.1-preview.exe" } else { "LMT.exe" }
$exeOut  = Join-Path $BuildDir $exeName
$icoPath = Join-Path $Root "assets\actu.ico"

# Draw the three-bar LMT application mark at native icon sizes.
Add-Type -AssemblyName System.Drawing
$icoPath = Join-Path $BuildDir "actu.ico"
$bitmap = New-Object System.Drawing.Bitmap 64,64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.Clear([System.Drawing.Color]::FromArgb(13,15,18))
$brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(121,180,255))
$graphics.FillRectangle($brush,10,33,10,19)
$graphics.FillRectangle($brush,27,10,10,42)
$graphics.FillRectangle($brush,44,21,10,31)
$icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$stream = [System.IO.File]::Create($icoPath)
try { $icon.Save($stream) } finally { $stream.Dispose();$icon.Dispose();$brush.Dispose();$graphics.Dispose();$bitmap.Dispose() }
$argsList = @(
    "/nologo", "/codepage:65001",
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

if ($Preview) { $argsList += "/define:ACTU_DESIGN_PREVIEW" }

Write-Host "[Compile] Building the LMT Windows desktop app..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "[OK] Compiled standalone native desktop app: $exeOut"
