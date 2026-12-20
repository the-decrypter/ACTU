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

if ($existingServer) {
    Log "[SKIPPED] llama-server.exe already installed at $($existingServer.FullName)"
} else {
    try {
        Log "[INSTALLING] Downloading latest ggml-org/llama.cpp ($backend) from GitHub Releases..."
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/ggml-org/llama.cpp/releases/latest" -Headers @{ "User-Agent" = "ACTU-Setup/1.0" }
        $mainAsset = $null
        $cudartAsset = $null

        foreach ($a in $rel.assets) {
            $ln = ($a.name + "").ToLowerInvariant()
            if (-not ($ln.EndsWith(".zip") -and $ln.Contains("win") -and $ln.Contains("x64"))) { continue }
            if ($backend -eq "cuda") {
                if ($ln.Contains("cudart") -and ($ln -match "cuda-1[23]\.\d+")) { $cudartAsset = $a }
                if (($ln -match "bin-win-cuda-1[23]\.\d+") -and -not $ln.Contains("cudart")) { $mainAsset = $a }
            } elseif ($backend -eq "vulkan") {
                if ($ln.Contains("bin-win-vulkan")) { $mainAsset = $a }
            } else {
                if ($ln.Contains("bin-win-cpu")) { $mainAsset = $a }
            }
        }
        if (-not $mainAsset) {
            $mainAsset = $rel.assets | Where-Object { $_.name -match "bin-win-vulkan-x64\.zip|bin-win-cpu-x64\.zip" } | Select-Object -First 1
        }
        if ($mainAsset) {
            $z1 = Join-Path $env:TEMP $mainAsset.name
            Invoke-WebRequest -Uri $mainAsset.browser_download_url -OutFile $z1 -UseBasicParsing
            Expand-Archive -Path $z1 -DestinationPath $engineDir -Force
            Remove-Item $z1 -Force -ErrorAction SilentlyContinue
            Log "[OK] Extracted $($mainAsset.name)"
        }
        if ($cudartAsset) {
            $z2 = Join-Path $env:TEMP $cudartAsset.name
            Invoke-WebRequest -Uri $cudartAsset.browser_download_url -OutFile $z2 -UseBasicParsing
            Expand-Archive -Path $z2 -DestinationPath $engineDir -Force
            Remove-Item $z2 -Force -ErrorAction SilentlyContinue
            Log "[OK] Extracted $($cudartAsset.name)"
        }
    } catch {
        Log "llama.cpp download note: $($_.Exception.Message)"
    }
}

Log "=== BOOTSTRAP COMPLETE ==="
exit 0
