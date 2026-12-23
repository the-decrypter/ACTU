param(
    [string]$AppDir = "",
    [int]$PinTaskbar = 1
)

$ErrorActionPreference = "Continue"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$LogPath = Join-Path $env:LOCALAPPDATA "ACTU\installer_bootstrap.log"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogPath) | Out-Null

function Log($msg) {
    $line = "[" + (Get-Date -Format "HH:mm:ss") + "] " + $msg
    Add-Content -Path $LogPath -Value $line -Encoding ASCII
}

Log "=== ACTU UNIVERSAL HARDWARE BOOTSTRAPPER (SKIP-IF-INSTALLED) ==="

# 1. Pin to Taskbar if requested
if ($PinTaskbar -eq 1 -and -not [string]::IsNullOrEmpty($AppDir)) {
    try {
        $shell = New-Object -ComObject Shell.Application
        $item = $shell.Namespace($AppDir).ParseName("ACTU.exe")
        if ($item) { $item.InvokeVerb("taskbarpin"); Log "Pinned ACTU.exe to Taskbar." }
    } catch {}
}

# 2. Detect GPU Vendor
$vendor = "CPU"
$backend = "cpu"
$gpus = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue
foreach ($g in $gpus) {
    $n = ($g.Name + "").ToLowerInvariant()
    if ($n -match "nvidia|geforce|rtx|gtx") { $vendor = "NVIDIA"; $backend = "cuda"; break }
    elseif ($n -match "amd|radeon") { $vendor = "AMD"; $backend = "vulkan" }
    elseif ($vendor -eq "CPU" -and $n -match "intel") { $vendor = "INTEL"; $backend = "vulkan" }
}
Log "Detected GPU Vendor: $vendor -> Selected llama.cpp Backend: $backend"

$hasWinget = [bool](Get-Command winget -ErrorAction SilentlyContinue)

# 3. Skip-if-installed VC++ Redistributable
if (Test-Path "C:\Windows\System32\vcruntime140_1.dll") {
    Log "[SKIPPED] Visual C++ Redistributable already installed."
} elseif ($hasWinget) {
    Log "[INSTALLING] Visual C++ 2015-2022 Redistributable..."
    & winget install -e --id Microsoft.VCRedist.2015+.x64 --accept-package-agreements --accept-source-agreements --silent | Out-Null
}

# 4. Skip-if-installed llama.cpp (100% Free Forever, Zero Account)
$engineDir = Join-Path $env:LOCALAPPDATA "ACTU\llama-engine"
New-Item -ItemType Directory -Force -Path $engineDir | Out-Null
$existingServer = Get-ChildItem -Path $engineDir -Filter "llama-server.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1

function Test-EngineServer([string]$Path) {
    try {
        $check = Start-Process -FilePath $Path -ArgumentList "--version" -WindowStyle Hidden -PassThru -ErrorAction Stop
        if (-not $check.WaitForExit(10000)) { $check.Kill(); return $false }
        return ($check.ExitCode -eq 0)
    } catch {
        return $false
    }
}

if ($existingServer -and (Test-EngineServer $existingServer.FullName)) {
    Log "[SKIPPED] A working local chat engine is already installed."
} else {
    try {
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/ggml-org/llama.cpp/releases/latest" -Headers @{ "User-Agent" = "ACTU-Setup/7.0" } -TimeoutSec 30
        $assets = @($rel.assets | Where-Object { $_.name -match 'win.*x64.*\.zip$' })
        $choices = @($backend) + @("cpu")
        $installed = $false
        foreach ($choice in ($choices | Select-Object -Unique)) {
            $runtime = $null
            if ($choice -eq "cuda") {
                $main = $assets | Where-Object { $_.name -match 'bin-win-cuda-12\.\d+-x64' } | Select-Object -First 1
                if ($main -and $main.name -match 'cuda-(12\.\d+)-x64') {
                    $version = [regex]::Escape($Matches[1])
                    $runtime = $assets | Where-Object { $_.name -match "cudart.*cuda-$version(-|\.)" -or $_.name -match "cudart.*-$version(-|\.)" } | Select-Object -First 1
                }
                if (-not $runtime) { $main = $null }
            } else {
                $main = $assets | Where-Object { $_.name -match "bin-win-$choice-x64\.zip$" } | Select-Object -First 1
            }
            if (-not $main) { Log "[SKIPPED] No matching $choice engine archive."; continue }

            $stage = Join-Path $env:TEMP ("ACTU-engine-" + [guid]::NewGuid().ToString("N"))
            New-Item -ItemType Directory -Path $stage -ErrorAction Stop | Out-Null
            $unpacked = Join-Path $stage "engine"
            try {
                foreach ($asset in @($main, $runtime) | Where-Object { $_ }) {
                    $zip = Join-Path $stage ([IO.Path]::GetFileName($asset.name))
                    Log "[DOWNLOAD] $($asset.name)"
                    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zip -UseBasicParsing -TimeoutSec 300 -ErrorAction Stop
                    Expand-Archive -LiteralPath $zip -DestinationPath $unpacked -Force -ErrorAction Stop
                }
                $server = Get-ChildItem -LiteralPath $unpacked -Filter "llama-server.exe" -Recurse | Select-Object -First 1
                if (-not $server -or -not (Test-EngineServer $server.FullName)) {
                    throw "The downloaded $choice engine could not start."
                }
                $target = Join-Path $engineDir ("setup-" + $choice + "-" + [guid]::NewGuid().ToString("N"))
                Move-Item -LiteralPath $server.Directory.FullName -Destination $target -ErrorAction Stop
                Set-Content -LiteralPath (Join-Path $engineDir "setup-engine.txt") -Value (Split-Path -Leaf $target) -Encoding ASCII -ErrorAction Stop
                Log "[OK] Local chat engine ready with $choice."
                $installed = $true
                break
            } catch {
                Log "[FAILED] $choice setup: $($_.Exception.Message)"
            } finally {
                $resolved = [IO.Path]::GetFullPath($stage)
                $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
                if ($resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
                    (Split-Path -Leaf $resolved) -match '^ACTU-engine-[0-9a-f]{32}$') {
                    Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction SilentlyContinue
                }
            }
        }
        if (-not $installed) { Log "[UNAVAILABLE] Open ACTU > Hardware to retry engine setup." }
    } catch {
        Log "[FAILED] Engine setup: $($_.Exception.Message)"
    }
}

Log "=== BOOTSTRAP COMPLETE ==="
exit 0
