# ACTU v1.1.0 -- AI Creation Tool for the User

A pure native Windows desktop application (`ACTU.exe`) for **real local Teacher-to-Student neural weight training** -- completely free forever, with zero accounts, zero Ollama requirement, and zero browser wrappers.

## What's New in v1.1.0
* **Real Neural Weight Training (Not Just Renaming):**
  * **Mode 1 -- Teacher-to-Student 4-bit QLoRA (`train_student.py`):** Your local Teacher AI scrapes web/local knowledge and generates a synthetic dataset (including identity training pairs so the neural weights themselves learn the AI's custom name, purpose, strengths, and strict bans). ACTU then runs real PyTorch CUDA 4-bit NF4 backpropagation via `transformers` + `peft` + `bitsandbytes`, converts the freshly trained LoRA weights into a native `<YourAI>-lora.gguf` adapter using `convert_lora_to_gguf.py`, and loads it directly via `llama-server.exe --lora`.
  * **Mode 2 -- True From-Scratch Baby Transformer:** Initializes a brand-new random-weight PyTorch Transformer (0 pretrained weights), trains it on the Teacher AI's curriculum, and runs local inference via `infer_scratch.py`.
* **Live Pre-Training Estimate & Real-Time Countdown ETA:** Dynamically estimates Teacher Distillation, Backpropagation Training, and GGUF Export durations for your exact GPU/CPU before you click Start, then displays live Phase, Step X/Y, Training Loss, Elapsed Time, and Countdown ETA during training.
* **Clean, DPI-Safe Responsive UI:** Rebuilt every module with Per-Monitor V2 DPI awareness, 100% responsive `TableLayoutPanel` grids (zero overlapping coordinates at 100%/125%/150%/200% scaling), custom sleek `FlatSlider` hardware controls, and a spacious 4-subtab Trainer layout.
* **Auto-Updater & Inno Setup Installer:** Pre-wired for `the-decrypter/ACTU` GitHub Releases.
