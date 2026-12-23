# LMT — Local Model Trainer (formerly ACTU)

Train a small language model on Windows, compare its answers and export supported checkpoints for Ollama. The installer keeps the existing ACTU data location for upgrades.

**[Download LMT for Windows x64](https://github.com/the-decrypter/LMT-Local-Model-Trainer-/releases/latest)** · [Changes in 7.1.1](RELEASE.md) · [Report a problem](https://github.com/the-decrypter/LMT-Local-Model-Trainer-/issues)

![Training setup with a low-memory CPU profile](docs/training.png)

## First run

1. Close ACTU, including its tray icon. Back up important models, training data and settings before upgrading.
2. Run the LMT setup executable. Choose Basic and Auto for a first run. You can change both under **Tools → Options**. Keep the existing knowledge folder unless you intend to erase it.
3. Review the teacher, starting model, purpose and step limit. The teacher writes examples. The starting model receives the training. The time estimate excludes initial downloads.
4. Review **Data and access** and choose **Start**. The training monitor shows progress. The Output pane keeps the log visible when you switch tools.
5. In Explorer, open **Local models** to reopen a checkpoint or **Chat** to try it.

## Windows shortcuts

Drag the dividers to size Explorer and Output. Reopen either pane from the View menu.

| Keys | Action |
| --- | --- |
| Ctrl+O / Ctrl+Shift+S | Open a training setup / Save as |
| Ctrl+1 | Show model properties |
| F5 / Shift+F5 | Start / Stop training |
| Ctrl+B / Ctrl+J | Toggle Explorer / Output |
| Ctrl+K | Find a command |
| Ctrl+, / F1 | Options / Help |

## Compatibility

The desktop application targets Windows 10/11 x64 with .NET Framework 4.8. Setup is per user. Windows may request administrator approval for prerequisites. This installer is unsigned. Download the executable and checksum together from Releases and compare the SHA-256 using Get-FileHash.

| Computer | Starting point |
| --- | --- |
| CPU or limited memory | Basic with Low memory. Use a small checkpoint and short context. Close memory-intensive programs. |
| NVIDIA with CUDA support | Auto selects Performance at 16 GB usable RAM and 7500 MB reported NVIDIA VRAM. Reduce context or rank if training runs out of memory. |
| AMD or Intel graphics | Use the CPU trainer. GPU acceleration depends on the installed inference backend. |
| Offline | Cached local files can be reused. Initial setup, model downloads, web data and update checks need the internet. |

The installer does not bundle weights or PyTorch. The trainer looks for Python 3.10–3.12 x64 and can try installing 3.12 through Windows Package Manager. If that fails, install Python 3.12 x64 for the current user, reopen LMT and retry. Model size, data, disk space and drivers determine which jobs fit. The training interface can open on a machine that cannot fit a particular model.

## Models and exports

Advanced adds architecture settings, LoRA controls, teacher concurrency and experimental features. Under **Models → Model catalog**, search public text generators on Hugging Face or enter a repository ID. Custom fine-tuning requires matching local GGUF base weights for chat. A valid header does not prove a match. Gated, incompatible or oversized models can fail preflight.

New .lmt checkpoints use the versioned lmt-llama-v1 format. Scratch training needs 256 usable examples and at least 1,200 steps. Small training runs can produce incorrect answers. A native teacher requires CUDA. CPU users can choose a GGUF teacher or saved examples. Supported legacy .actumodel and .act2 files open through their original architecture. Do not rename legacy files to convert them.

Use **Chat → Model settings** to save an Ollama package with model.gguf, Modelfile and Import.txt. The desktop export flow asks for a noncommercial commitment. A local prompt cannot control copied weights. The software retains its MIT license. Check the original model and dataset terms separately. The optional commercial request service is unconfigured by default. See [maintainer notes](MAINTAINERS.md).

## Updates

The Options screen can check stable releases at startup and every six hours. Checks can be disabled. LMT checks the version, repository, installer filename, byte length and GitHub SHA-256 digest. It asks before launching the installer. No model upload is required.

## Build

Run `installer/compile_actu.ps1` from PowerShell on Windows x64, then compile `installer/ACTU.iss` with Inno Setup. Outputs are `build/LMT.exe` and the installer in `dist`. Use the installer to include trainer scripts. Run `smoke.ps1` for WPF and update checks. In the trainer environment, run `python -m unittest test_student_files` and `python check_lmt.py` from the trainer directory.
