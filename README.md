# ACTU v5.7.0 -- AI Creation Tool for the User

ACTU is a Windows desktop application built with WPF. Run `ACTU-Setup.exe` to install `ACTU.exe` and the Python trainer files. ACTU sets up the trainer when you first create a model.

## What's New in v5.7.0

- Prepares an ordinary local copy of the complete student checkpoint before starting the teacher. Existing readable weight blobs can be reused after verification.
- On NVIDIA, runs one training step and a GGUF export on the selected model before starting distillation.
- Retries can reuse saved training examples and continue export from finished adapter weights. Select **Reuse saved training examples for this model name** to use a curriculum produced by an older ACTU version.

## What's New in v5.6.3

- Validates student configuration and tokenizer files in a separate ACTU cache. Training weights continue to use the existing Hugging Face cache.
- Repairs trainer environments that still have the optional kernels package from an older version.

## What's New in v5.6.2

- Verifies and repairs the trainer's Python dependencies before starting the teacher, then checks that the selected student tokenizer and GGUF exporter work.
- Upgrades ACTU in place, keeping the local trainer cache, models, and knowledge files.
- Builds the app with `installer/compile_actu.ps1` and the full installer with Inno Setup (`ISCC.exe installer/ACTU.iss`).

## What's New in v5.6.1
* **02 Massive 10-Source Timed Knowledge Harvester (Saves to `<AppDir>\knowledge`):**
  * Choose a broad topic (`coding`, `pc hardware`, `cybersecurity`, etc.), set your **Scrape Time Budget (1–180 min)**, **Storage Cap (50–5000 MB)**, and **Min Accuracy Threshold (50%–95%)**.
  * Scrapes **10 free zero-API-key sources** simultaneously: Live Web Articles, Wikipedia Full Articles, Stack Overflow Accepted Answers, GitHub Starred Repo READMEs, arXiv Papers, Hacker News, Reddit Public JSON, Dev.to Tech Articles, Wikibooks Textbooks, and Crossref Academic Abstracts.
  * Saves every verified document directly inside the application's own **`knowledge`** folder and displays live gauges for **Scraped So Far (files & MB)**, **Verified Facts**, **Auto Deep-Dives**, **Time Remaining**, **Capacity Remaining**, and **Drive Free GB**.
* **01 Deeply Expanded Real Neural Weight Trainer:** 10 Persona Archetypes, Blueprint Save/Load, 9 skill/personality sliders (including Humor, Jargon Density, Refusal Guard), `<think>` reasoning tags toggle, LoRA target modules (`all` vs `attn`), Stop Sequences, Fixed Seed, Max Tokens, **STOP Training** button, Qwen3 models, and responsive `Viewbox` Live Loss Curve.
* **03 Streaming Workbench + Tool Belt:** Real-time SSE token streaming + **Stop** button, Slash Tool Belt (`/calc`, `/sysinfo`, `/tree`, `/fetch`, `/scrape`, `/write`, `/search`, `/run`, `/git`), **+ Attach File**, Quick Prompts, Inline Local Code Sandbox (**Run / Copy / Save**), and Windows TTS Voice Read-Aloud.
* **12 Local OpenAI-Compatible API Gateway:** Serve all of your trained ACTU AIs on `http://127.0.0.1:11440/v1` for VS Code, Cursor, or Python.
* **13 Multi-Agent Crew & Debate Studio:** Run 3 trained AIs in collaborative or head-to-head debate rounds with final synthesis.
* **14 Utility Toolbox:** Live Token Counter, GPU VRAM Calculator, Binary GGUF Header/Metadata Inspector, and Local Python/PowerShell Scratchpad.

### Train on your own examples

In **Train New AI**, select **JSONL** next to the local folder field, choose a student preset, and leave **Reuse saved training examples for this model name** unchecked to read the file. Use a new model name if you want to keep an earlier curriculum and adapter.

Each line must be a JSON object with an `instruction` and its desired `output`. Include at least two examples. ACTU trains on those pairs directly and skips teacher generation.

```jsonl
{"instruction":"How should a status update start?","output":"Start with the current status in one sentence."}
{"instruction":"What should a status update include next?","output":"List any blockers and identify the next action."}
```

### Mine a coding curriculum from The Stack v2

In **Dataset Studio → Mine The Stack v2**, select languages and optionally enter
comma-separated terms such as pytest, refactoring, or data validation. A term
matches the file path or source text. The miner uses a bounded sample of the
deduplicated dataset, filters generated and vendored files, and records each
completion example's repository, revision, file path, and license. Preserve the
export alongside any trained adapter for provenance. Run the tool again when
refreshing your dataset for new upstream data or validated removals.

Accept the [Hugging Face dataset terms](https://huggingface.co/datasets/bigcode/the-stack-v2-dedup)
and sign in with Hugging Face in your Windows account. Configure the AWS credentials
issued for your approved Software Heritage bucket access in the same account.
The dataset metadata and source code require separate access.

The default cap is 240 code examples plus up to 10 bundled general examples.
Supply your own general-purpose JSONL to mix in one general example per three
coding examples while general examples remain. In **Train New AI**, choose the
export with **JSONL** and leave saved-curriculum reuse off. The 1.5B QLoRA student
is the starting point for an RTX 3070 with 8 GB of VRAM.

### Focused web research in 02 Knowledge Scraper

Choose **Focused Web Search (full-page passages)** under **Scraper strategy** for this workflow. **Classic crawler (pre-5.8.5)** is the default and uses the individual source switches. Enter a topic such
as **build a complete website with HTML, CSS, and JavaScript**, or supply public
documentation URLs. ACTU builds a plan of up to 1,000 searches, opens public
results, and queues readable passages with source links. Use **+ Queue** to
steer a running search, and **Verify Pending With AI** to start checking a
separate batch while continuous scraping continues.

For a student with random initial weights, choose **Random-weight student** in
**Train New AI** and keep **Include All Verified Live Research Knowledge**
enabled. The student requires at least 256 distinct usable examples and keeps
the checkpoint with the best held-out answer loss. Workbench can show indexed
scraper sources and withhold generated answers when the held-out score is poor.
Collecting new sources updates the index when those sources are verified; train
again to incorporate them into student weights.

## ACTU 5.9 training workflow

1. Open **02 Knowledge Scraper** and choose **Public training datasets (no login)**.
   Leave topics blank for a general mix, or filter for topics and exact Rosetta
   language names. Each import adds unique examples to the public corpus.
2. In **01 Train New AI**, expand **Training data and custom architecture settings**.
   To build a standalone model with no pretrained weights, choose **Custom
   random-weight AI**. Keep public training pairs enabled. Turn teacher examples
   off to use public and local data alone; English warmup uses the curriculum
   and runs before instruction training.
3. Set the curriculum limit, width, layers, context, vocabulary, batch size,
   English warmup and learning rate. Start with a smaller profile to verify the
   workflow before scaling the training run. The held-out checkpoint score
   measures loss on the chosen examples and does not establish real-world fluency.
4. Select the trained model in **03 Workbench** and choose **Export selected model
   for Ollama**. The folder contains a Modelfile and the standalone GGUF, or the
   matching base and adapter for a QLoRA model. The included Import.txt has
   the local Ollama commands.

Public training pairs have separate provenance from AI-verified web passages.
Sources are [CodeAlpaca](https://huggingface.co/datasets/HuggingFaceH4/CodeAlpaca_20K),
[Databricks Dolly](https://huggingface.co/datasets/databricks/databricks-dolly-15k),
and [Rosetta Code](https://huggingface.co/datasets/christopher/rosetta-code).
Review their source and license fields when reusing or sharing the data.

**Settings & Updates** controls the single launch-time check and the default
public download size. Manual release checks and user-approved installation are
available in the same panel.

### Add models directly to Ollama Chat

With the Ollama desktop app running, keep **Add trained model to local
Ollama Chat** enabled in the training settings. ACTU registers compatible
models after training and shows the name to select in Ollama's model picker.
For a model that is already trained, select it in **03 Workbench** and
click **Add to Ollama Chat**. If the name is taken, ACTU chooses a distinct
name. Use **Save Ollama export files** for a portable package instead.

## ACTU 6: ACTU Native

Choose **ACTU Native** in **Train New AI**. This student starts with random
weights and writes an ACTU model file with the extension **.actumodel**.
Use **03 Workbench** to chat or import one of these files. Choose a GGUF
training mode when you want an Ollama export.

Set the number of teacher questions and the number to run concurrently in
the training settings. Enter subject priorities in **Extra Quick Web Topics**
and a role in **Primary Purpose**. The teacher receives concrete questions
about writing, coding, websites, and other subjects. Some questions request
a new example based on an earlier answer. The training console shows each
question and the selected model's folder stores a full question and answer
record in **teacher_questions.jsonl**.

The desktop app verifies GPU offload for the teacher and requires CUDA for
the ACTU Native student. Use a smaller teacher or fewer slots if the selected
parent does not fit in GPU memory. The student can combine teacher answers,
verified web research, public training pairs, and your own JSONL curriculum.

Setup has an optional ACTU Native training preference. **Settings & Updates**
can change the preference later. The separate GGUF and QLoRA training paths
remain available.

ACTU 6.0.1 supports an ACTU Native budget of up to 2,000,000,000 questions and
1–12 simultaneous requests. Increase slots only while the GPU can fit the
teacher and its per-request context. The question log is cumulative, while
the trainer retains a bounded sample. Use **Train on answers collected**
to finish the current batch and move on to training before reaching the budget.

## ACTU 6.1 collections and runtime

Use **02 Knowledge Scraper → Public training datasets (no login)** for
Wikipedia, bulk code examples, or image workflow guides. The bulk size cap
limits stored JSONL, and the new-pair limit controls each collection run.
A source or topic filter may yield less than the selected cap. Image guides
teach text explanations and prompting workflows.

In **01 Train New AI**, select a downloaded collection or all collections,
include verified scraper knowledge independently, set a per-corpus read
limit, or use teacher examples only. The **General-purpose** preset combines
writing, everyday reasoning, reference questions and coding.

Native students can use the persistent ACTU runtime in Workbench. It loads
the student once and reuses that worker for later messages. Compatibility
inference is still available, and non-Native GGUF chat uses llama.cpp.
For ACTU Native training, select a qualified .actumodel file as the parent
to use the ACTU runtime instead of llama.cpp. Its requests use the same
resident CUDA model one at a time.

Use **Open trained models folder** in Workbench to find the files. ACTU
starts hardware polling on a three-second schedule, with a switch in
Hardware. Closing the main window stops polling and exits the app.

Sources: [Wikipedia](https://huggingface.co/datasets/wikimedia/wikipedia),
[CodeParrot](https://huggingface.co/datasets/codeparrot/github-code-clean),
and the [Diffusers documentation](https://huggingface.co/docs/diffusers).

### Using saved knowledge in Workbench

Workbench searches verified scraper passages and the public collection enabled for the selected model. It checks the question's main terms in the passage, skips weak matches, and supplies numbered excerpts to chat models as evidence. ACTU Native scratch chat displays matching excerpts directly.

In **02 Knowledge Scraper**, select **Public training datasets (no login)** and choose a source. Imports save directly to the knowledge folder as training pairs and select the collection in the Trainer. Web verification controls are available in the web crawler modes. Workbench searches the first 25,000 pairs within the first 64 MiB of each public collection. The full saved collection is available to the Trainer, subject to its configured limits.

### Sorted knowledge and record counts

ACTU stores web, public, and imported knowledge under `knowledge/sorted-knowledge`. Setup keeps existing knowledge by default. Its Knowledge storage page can clear the current and legacy ACTU knowledge folders. The first launch moves legacy collections into the new layout. If two legacy copies share a destination, ACTU keeps the extra copy in `legacy-recovery` for manual review.

`knowledge.actufile` stores counts for the active corpus. The dashboard total includes verified web pairs, pending web records, and all downloaded public packs. Dataset Studio previews only verified web pairs and labels that preview separately. Training reads verified web pairs and selected public packs directly from their sorted folders.

Open a `.actufile` in Windows Explorer to view the Knowledge Scraper dashboard or a `.actumodel` to open the model in Workbench. New Ollama imports and exports carry the ACTU model name and purpose in their system prompt.
