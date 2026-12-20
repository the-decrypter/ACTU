# ACTU v5.6.1 -- AI Creation Tool for the User

A **100% pure native DirectX WPF Windows desktop application (`ACTU.exe`)** with **14 workstation modules**, **zero HTML/browser wrappers**, **zero accounts**, and an **auto-uninstalling Inno Setup Windows installer** (`ACTU-Setup.exe`).

## What's New in v5.6.1
* **02 Massive 10-Source Timed Knowledge Harvester (Saves to `<AppDir>\knowledge\`):**
  * Choose a broad topic (`coding`, `pc hardware`, `cybersecurity`, etc.), set your **Scrape Time Budget (1–180 min)**, **Storage Cap (50–5000 MB)**, and **Min Accuracy Threshold (50%–95%)**.
  * Scrapes **10 free zero-API-key sources** simultaneously: Live Web Articles, Wikipedia Full Articles, Stack Overflow Accepted Answers, GitHub Starred Repo READMEs, arXiv Papers, Hacker News, Reddit Public JSON, Dev.to Tech Articles, Wikibooks Textbooks, and Crossref Academic Abstracts.
  * Saves every verified document directly inside the application's own **`knowledge\`** folder and displays live gauges for **Scraped So Far (files & MB)**, **Verified Facts**, **Auto Deep-Dives**, **Time Remaining**, **Capacity Remaining**, and **Drive Free GB**.
* **01 Deeply Expanded Real Neural Weight Trainer:** 10 Persona Archetypes, Blueprint Save/Load, 9 skill/personality sliders (including Humor, Jargon Density, Refusal Guard), `<think>` reasoning tags toggle, LoRA target modules (`all` vs `attn`), Stop Sequences, Fixed Seed, Max Tokens, **STOP Training** button, Qwen3 models, and responsive `Viewbox` Live Loss Curve.
* **03 Streaming Workbench + Tool Belt:** Real-time SSE token streaming + **Stop** button, Slash Tool Belt (`/calc`, `/sysinfo`, `/tree`, `/fetch`, `/scrape`, `/write`, `/search`, `/run`, `/git`), **+ Attach File**, Quick Prompts, Inline Local Code Sandbox (**Run / Copy / Save**), and Windows TTS Voice Read-Aloud.
* **12 Local OpenAI-Compatible API Gateway:** Serve all of your trained ACTU AIs on `http://127.0.0.1:11440/v1` for VS Code, Cursor, or Python.
* **13 Multi-Agent Crew & Debate Studio:** Run 3 trained AIs in collaborative or head-to-head debate rounds with final synthesis.
* **14 Utility Toolbox:** Live Token Counter, GPU VRAM Calculator, Binary GGUF Header/Metadata Inspector, and Local Python/PowerShell Scratchpad.
* **Bulletproof Auto-Uninstaller:** `ACTU-Setup.exe` cleanly uninstalls all older ACTU and legacy AI Forge Studio versions automatically (waiting for Inno's `_iu*` clone to exit) while preserving your models, trained AIs, chats, and `knowledge\` data.
