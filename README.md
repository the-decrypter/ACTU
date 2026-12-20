# ACTU — AI Creation Tool for the User

A 100% pure native Windows desktop application (`ACTU.exe`) for building, raising, benchmarking, and running custom local AI models on **any Windows 10/11 PC** — completely free forever, with **zero accounts, zero cloud subscriptions, zero Ollama requirement, and zero HTML/browser wrappers**.

## Highlights
* **Pure Native Windows Desktop Executable (`ACTU.exe`):** Written in native C# with a matte industrial graphite interface (`DwmSetWindowAttribute` dark titlebar, custom binary icon, System Tray integration, keyboard shortcuts `Ctrl+1` through `Ctrl+9`).
* **100% Free Forever Local Engine (`llama.cpp`):** Auto-detects NVIDIA (CUDA), AMD/Intel (Vulkan), or CPU hardware and downloads prebuilt `ggml-org/llama.cpp` binaries + free non-gated GGUF models directly from Hugging Face with zero login.
* **True Child AI Architect (`01 Forge`):**
  * Choose exact **Build & Training Duration (1–60 minutes)** controlling autonomous web scraping, Parent-to-Child synthetic curriculum rounds, and QLoRA dataset generation.
  * **6 Model Quality Tiers** (Apex 8B Uncensored, Reasoner DeepSeek-R1 7B, Core Qwen 2.5 7B, Coder Qwen 2.5 Coder 7B, Swift 3B, Nano 1B) + custom local `.gguf` or Hugging Face URL support.
  * **Permanent Self-Identity Binding:** Every AI knows its exact name, creator, tier, parameters, strengths, strict bans, and host hardware.
  * **Good At vs. Bad At Matrix**, Alignment modes (Uncensored / Direct Technical / Roleplay / Formal), 6 skill sliders (1–10), and `.actu.json` package export.
* **Autonomous Agent Workbench (`02 Workbench`):** Multi-session saved chats, live `tok/s`, **Persistent Long-Term Memory** (editable per AI), live Internet search + URL reader, Local Storage access (list/read/`/write`/`/search`), Offline Knowledge RAG, and optional `/run` PowerShell execution.
* **Side-by-Side Model Arena (`03 Arena`), Free GGUF & HuggingFace Vault (`04`), Offline RAG (`05`), Identity & Compliance Test Lab (`06`), Universal Hardware & Skip-If-Installed Dependency Manager (`07`).**
* **End-to-End RTX / Ampere GPU Unlock Hub (`08 GPU Unlock`):** Full PCI ID / VBIOS / Secure Boot / BitLocker / ESP GUID diagnostics, 1-click BitLocker suspension, automated FAT32 USB staging (`GPU-Tensor-Unlock-Universal` or original `Windows-GPU-UNLOCK`), and Clean Cold Shutdown.
* **Professional Inno Setup Installer + GitHub Releases Auto-Updater (`09 Updates`):** Includes `installer/ACTU.iss` (skips already-installed prerequisites) and `.github/workflows/release.yml` so pushing any `v*` tag compiles and publishes `ACTU-Setup.exe` automatically.

## Quick Start (Build & Install Locally)
1. Extract this repository folder.
2. Double-click **`BUILD_AND_INSTALL_ACTU.bat`**.
3. It compiles `build\ACTU.exe`, builds `dist\ACTU-Setup.exe` with Inno Setup, and launches the installer.

## Publish to GitHub & Enable Auto-Updates
1. Double-click **`PUBLISH_TO_GITHUB.bat`** and paste your new GitHub repository URL.
2. GitHub Actions automatically builds `ACTU-Setup.exe` and publishes it under **Releases**.
3. Inside ACTU (`09 GitHub Updates`), enter `YourUsername/ACTU` — every installed copy will now check GitHub Releases automatically and upgrade with 1 click.
