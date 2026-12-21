#!/usr/bin/env python3
"""ACTU local QLoRA and from-scratch neural weight trainer."""
import argparse
from fnmatch import fnmatchcase
import gc
import hashlib
import json
from importlib.metadata import PackageNotFoundError, version
from pathlib import Path
import math
import os
import random
import shutil
import stat
import subprocess
import sys
from tempfile import TemporaryDirectory
import time
import urllib.request


def emit(phase, step, total, loss, eta_sec, msg=""):
    line = f"PROGRESS|phase={phase}|step={step}|total={total}|loss={loss:.4f}|eta_sec={int(max(0, eta_sec))}|msg={msg}"
    print(line, flush=True)


def check_environment(mode, require_bitsandbytes=False):
    import torch

    if mode == "scratch":
        import tokenizers
        import gguf
        from transformers import LlamaForCausalLM
        return

    requirements = Path(__file__).with_name("requirements.txt").read_text(encoding="utf-8").splitlines()
    if require_bitsandbytes:
        requirements.append("bitsandbytes==0.46.1")
    for line in requirements:
        if not line or line.startswith("#"):
            continue
        package, expected = line.split("==")
        try:
            installed = version(package)
        except PackageNotFoundError:
            installed = "missing"
        if installed != expected:
            raise RuntimeError(f"{package} must be {expected} (found {installed}).")

    try:
        version("kernels")
    except PackageNotFoundError:
        pass
    else:
        raise RuntimeError("The optional kernels package from the previous trainer conflicts with this environment.")

    from gguf.vocab import MistralTokenizerType
    from peft import get_peft_model
    from transformers import AutoModelForCausalLM, AutoTokenizer


def trainer_cache_dir():
    return Path(os.environ.get("LOCALAPPDATA", Path.home())) / "ACTU" / "trainer-cache"


def load_metadata_files(folder):
    from transformers import AutoConfig, AutoTokenizer

    with (folder / "config.json").open(encoding="utf-8") as config_file:
        metadata = json.load(config_file)
    if not isinstance(metadata, dict) or not metadata.get("model_type"):
        raise ValueError("config.json is missing model_type")
    config = AutoConfig.from_pretrained(folder, local_files_only=True)
    tokenizer = AutoTokenizer.from_pretrained(folder, config=config, use_fast=True, local_files_only=True)
    if tokenizer.eos_token is None:
        raise ValueError("The tokenizer is missing its end-of-sequence token.")
    if tokenizer.pad_token is None:
        tokenizer.pad_token = tokenizer.eos_token
    # An embedding table can be padded beyond the last tokenizer ID (Phi-4-mini).
    # That padding is part of the original checkpoint, not a resized tokenizer.
    vocab_size = getattr(config, "vocab_size", None)
    if vocab_size is not None and max(tokenizer.get_vocab().values(), default=-1) >= vocab_size:
        raise ValueError("The tokenizer contains IDs outside the base model's embedding table.")
    return config, tokenizer


def has_regular_file(path, size=None):
    try:
        info = path.lstat()
    except OSError:
        return False
    return (
        stat.S_ISREG(info.st_mode)
        and not (getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)
        and (size is None or info.st_size == size)
    )


def validate_weights(folder):
    from safetensors import safe_open

    index = folder / "model.safetensors.index.json"
    if has_regular_file(index):
        shards = set(json.loads(index.read_text(encoding="utf-8"))["weight_map"].values())
    else:
        shards = {"model.safetensors"}
    if not shards:
        raise ValueError("The student checkpoint contains no weight shards.")
    for filename in sorted(shards):
        path = folder / filename
        if Path(filename).name != filename or not has_regular_file(path):
            raise ValueError(f"The student checkpoint is missing a regular file: {filename}")
        with safe_open(path, framework="np") as shard:
            if not shard.keys():
                raise ValueError(f"The student checkpoint is empty: {filename}")


def copy_cached_weights(repo_id, item, destination):
    from huggingface_hub.constants import HF_HUB_CACHE

    if not item.lfs or not item.rfilename.endswith(".safetensors"):
        return False
    digest = item.lfs.sha256
    blob = Path(HF_HUB_CACHE) / ("models--" + repo_id.replace("/", "--")) / "blobs" / digest
    if not has_regular_file(blob, item.size):
        return False
    partial = destination.with_suffix(".copying")
    try:
        with blob.open("rb") as src, partial.open("wb") as dst:
            checksum = hashlib.sha256()
            for chunk in iter(lambda: src.read(8 * 1024 * 1024), b""):
                checksum.update(chunk)
                dst.write(chunk)
        if checksum.hexdigest() != digest:
            return False
        partial.replace(destination)
        print(f"[TRAINER] Reused verified cached bytes for {item.rfilename}.", flush=True)
        return True
    except OSError:
        return False
    finally:
        partial.unlink(missing_ok=True)


def prepare_student_model(model_id):
    from huggingface_hub import HfApi, snapshot_download
    from huggingface_hub.utils import validate_repo_id
    from safetensors import SafetensorError

    folder = Path(model_id)
    if folder.is_dir():
        validate_weights(folder)
        load_metadata_files(folder)
        return folder.resolve()

    validate_repo_id(model_id)
    root = trainer_cache_dir() / "students" / model_id.replace("/", "--")
    manifest_path = root / "prepared.json"
    try:
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        folder = root / manifest["revision"]
        if all(has_regular_file(folder / name, size) for name, size in manifest["files"].items()):
            validate_weights(folder)
            load_metadata_files(folder)
            return folder
    except (OSError, ValueError, KeyError, RuntimeError, SafetensorError) as error:
        if manifest_path.exists():
            print(f"[TRAINER] Rechecking the saved student files ({error}).", flush=True)

    info = HfApi().model_info(model_id, files_metadata=True)
    folder = root / info.sha
    folder.mkdir(parents=True, exist_ok=True)
    patterns = (
        "config.json", "generation_config.json", "tokenizer*", "vocab.*", "merges.txt", "spiece.model",
        "added_tokens.json", "special_tokens_map.json", "chat_template.jinja", "chat_templates/*",
        "model.safetensors", "model.safetensors.index.json", "model-*.safetensors",
    )
    files = [item for item in info.siblings if any(fnmatchcase(item.rfilename, mask) for mask in patterns)]
    if not any(item.rfilename.endswith(".safetensors") for item in files):
        raise ValueError(f"{model_id} has no supported safetensors checkpoint.")

    def download(names, force=False):
        if names:
            snapshot_download(
                model_id, revision=info.sha, local_dir=folder, allow_patterns=names,
                cache_dir=trainer_cache_dir() / "hub-downloads", force_download=force,
            )

    missing = []
    for item in files:
        destination = folder / item.rfilename
        if has_regular_file(destination, item.size):
            continue
        if not copy_cached_weights(model_id, item, destination):
            destination.unlink(missing_ok=True)
            missing.append(item.rfilename)
    download(missing)
    try:
        validate_weights(folder)
        load_metadata_files(folder)
    except (OSError, ValueError, SafetensorError) as error:
        print(f"[TRAINER] Replacing unreadable local student files ({error}).", flush=True)
        download([item.rfilename for item in files if item.rfilename not in missing], force=True)
        validate_weights(folder)
        load_metadata_files(folder)
    if not all(has_regular_file(folder / item.rfilename, item.size) for item in files):
        raise RuntimeError("The prepared student files failed the download size or regular-file check.")

    partial = manifest_path.with_suffix(".tmp")
    partial.write_text(json.dumps({"revision": info.sha, "files": {
        item.rfilename: item.size for item in files
    }}), encoding="utf-8")
    partial.replace(manifest_path)
    return folder


def detect_lora_target_modules(model, mode):
    """Auto-discovers valid linear projection layers across SmolLM2, Qwen2.5, Qwen3, Phi-4-mini, Llama-3."""
    attn_cands = {"q_proj", "k_proj", "v_proj", "o_proj", "qkv_proj"}
    mlp_cands = {"gate_proj", "up_proj", "down_proj", "gate_up_proj"}
    wanted = attn_cands if mode == "attn" else (attn_cands | mlp_cands)

    found = set()
    for name, _ in model.named_modules():
        leaf = name.split(".")[-1]
        if leaf in wanted:
            found.add(leaf)
    return sorted(found) if found else ["q_proj", "k_proj", "v_proj", "o_proj"]


def iter_jsonl(path, max_bytes=None):
    consumed = 0
    with open(path, "rb") as f:
        for raw in f:
            consumed += len(raw)
            if max_bytes is not None and consumed > max_bytes:
                break
            try:
                line = raw.decode("utf-8-sig")
            except UnicodeError:
                continue
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
                if isinstance(obj, dict) and "instruction" in obj and "output" in obj:
                    yield obj
            except Exception:
                continue


def load_jsonl(path):
    return list(iter_jsonl(path))


def public_rows(args):
    from itertools import zip_longest

    limit = args.knowledge_max_mib * 1024 ** 2
    packs = [iter_jsonl(path, limit) for path in args.public_dataset if Path(path).is_file()]
    for batch in zip_longest(*packs):
        yield from (row for row in batch if row is not None)


def verified_rows(args):
    if args.research_dataset and Path(args.research_dataset).is_file():
        yield from iter_jsonl(args.research_dataset, args.knowledge_max_mib * 1024 ** 2)


def ensure_llama_cpp_converters():
    release = "b6500"
    cache_dir = trainer_cache_dir() / release
    cache_dir.mkdir(parents=True, exist_ok=True)
    base_url = f"https://raw.githubusercontent.com/ggml-org/llama.cpp/{release}"
    for filename in ("convert_hf_to_gguf.py", "convert_lora_to_gguf.py"):
        dest = cache_dir / filename
        if not dest.is_file() or dest.stat().st_size < 4000:
            print(f"[EXPORT] Downloading llama.cpp {release} {filename}...", flush=True)
            partial = dest.with_suffix(".part")
            try:
                with urllib.request.urlopen(f"{base_url}/{filename}", timeout=30) as source:
                    partial.write_bytes(source.read())
                if partial.stat().st_size < 4000:
                    raise RuntimeError(f"Incomplete converter download: {filename}")
                partial.replace(dest)
            finally:
                partial.unlink(missing_ok=True)
    return cache_dir / "convert_lora_to_gguf.py"


def preflight(args):
    import torch

    if args.expect_cuda and not torch.cuda.is_available():
        raise RuntimeError("This PC has an NVIDIA GPU, but the trainer cannot start CUDA. Check the NVIDIA driver and PyTorch CUDA installation.")

    print(f"[TRAINER] Preparing verified local files for {args.base_model_id}...", flush=True)
    folder = prepare_student_model(args.base_model_id)
    ensure_llama_cpp_converters()
    if args.probe:
        print("[TRAINER] Testing one optimizer step and GGUF export before starting the teacher...", flush=True)
        with TemporaryDirectory(prefix="actu-probe-", dir=trainer_cache_dir()) as directory:
            probe = argparse.Namespace(**vars(args))
            probe.prepared_model = folder
            probe.output_dir = directory
            probe.agent_name = "probe"
            probe.epochs = 1
            probe.max_steps = 1
            probe.system_prompt = "Answer the question clearly."
            probe.dataset = str(Path(directory) / "probe.jsonl")
            row = {"instruction": "Give a simple explanation.", "output": "This is an example. " * args.max_seq_len}
            Path(probe.dataset).write_text((json.dumps(row) + "\n") * 2, encoding="utf-8")
            backend = run_qlora_training(probe)
            print(f"ACTU_BACKEND={backend}", flush=True)
    print(f"ACTU_PREPARED_MODEL={folder}", flush=True)
    print("[OK] Student model and GGUF exporter passed preflight.", flush=True)


def build_interleaved_curriculum(rows, limit=2000):
    """Keeps identity + teacher anchor pairs interleaved throughout so even short runs learn both identity & knowledge."""
    if len(rows) <= 60:
        return rows
    anchors = rows[:60]
    pool = rows[60:]
    if len(pool) > limit - 60:
        pool = random.Random(59).sample(pool, limit - 60)
    else:
        random.shuffle(pool)

    mixed = []
    ai, pi = 0, 0
    while ai < len(anchors) or pi < len(pool):
        if ai < len(anchors):
            mixed.append(anchors[ai])
            ai += 1
        for _ in range(2):
            if pi < len(pool):
                mixed.append(pool[pi])
                pi += 1
    return mixed


def build_masked_sample(tokenizer, system_prompt, instruction, output, max_seq_len):
    """
    Tokenizes a chat pair and masks system+user prompt tokens with -100 in labels
    so gradient backpropagation ONLY trains on the Assistant's English answer!
    """
    import torch

    prompt_msgs = [
        {"role": "system", "content": system_prompt},
        {"role": "user", "content": instruction},
    ]
    full_msgs = prompt_msgs + [{"role": "assistant", "content": output}]

    try:
        prompt_txt = tokenizer.apply_chat_template(prompt_msgs, tokenize=False, add_generation_prompt=True)
        full_txt = tokenizer.apply_chat_template(full_msgs, tokenize=False, add_generation_prompt=False)
    except Exception:
        prompt_txt = f"System: {system_prompt}\nUser: {instruction}\nAssistant: "
        full_txt = f"{prompt_txt}{output}{tokenizer.eos_token or ''}"

    p_ids = tokenizer(prompt_txt, truncation=True, max_length=max_seq_len, add_special_tokens=False)["input_ids"]
    f_enc = tokenizer(full_txt, truncation=True, max_length=max_seq_len, return_tensors="pt", add_special_tokens=False)
    input_ids = f_enc["input_ids"]
    seq_len = input_ids.shape[1]
    if seq_len < 6 or len(p_ids) >= seq_len:
        return None

    labels = input_ids.clone()
    labels[:, :len(p_ids)] = -100
    return input_ids, labels


def run_qlora_training(args):
    import torch
    from transformers import AutoModelForCausalLM, BitsAndBytesConfig
    from peft import LoraConfig, get_peft_model, prepare_model_for_kbit_training

    device = "cuda" if torch.cuda.is_available() else "cpu"
    if device == "cuda":
        torch.backends.cuda.matmul.allow_tf32 = True
        torch.backends.cudnn.allow_tf32 = True
    print(f"[TRAINER] PyTorch {torch.__version__} | Device: {device}", flush=True)
    if device == "cuda":
        props = torch.cuda.get_device_properties(0)
        print(f"[TRAINER] GPU: {props.name} ({props.total_memory / (1024**3):.1f} GB VRAM)", flush=True)

    from itertools import chain, islice, zip_longest

    sources = zip_longest(iter_jsonl(args.dataset), public_rows(args), verified_rows(args))
    rows = list(islice((row for row in chain.from_iterable(sources) if row is not None), args.curriculum_limit * 2))
    if len(rows) < 2:
        raise RuntimeError("Dataset has fewer than 2 valid Q&A pairs.")
    rows = build_interleaved_curriculum(rows, args.curriculum_limit)
    print(f"[TRAINER] Prepared {len(rows)} interleaved English examples (Assistant-Only Loss Masking ON).", flush=True)

    emit("LOADING_BASE", 0, 1, 0.0, 45, f"Loading Student weights & tokenizer: {args.base_model_id}")
    weights_path = Path(args.prepared_model) if args.prepared_model else prepare_student_model(args.base_model_id)
    config, tokenizer = load_metadata_files(weights_path)
    peft_dir = Path(args.output_dir).resolve() / "peft_adapter"
    completed_path = peft_dir / "training-complete.json"
    signature = training_signature(args, weights_path)
    try:
        completed = json.loads(completed_path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        completed = {}
    if completed.get("signature") == signature and all(
        has_regular_file(peft_dir / name) for name in ("adapter_model.safetensors", "adapter_config.json", "config.json")
    ):
        print("[TRAINER] Resuming GGUF export from saved trained weights.", flush=True)
        return export_adapter(args, peft_dir, completed["steps"], completed["loss"], completed["backend"])

    if args.expect_cuda and device != "cuda":
        raise RuntimeError("CUDA became unavailable after preflight.")

    is_micro = ("360m" in args.base_model_id.lower()) or ("0.5b" in args.base_model_id.lower())
    used_4bit = False
    model = None
    compute_dtype = torch.bfloat16 if (device == "cuda" and torch.cuda.is_bf16_supported(including_emulation=False)) else torch.float16

    if device == "cuda" and args.backend != "native" and (args.backend == "4bit" or not is_micro):
        try:
            bnb_cfg = BitsAndBytesConfig(
                load_in_4bit=True,
                bnb_4bit_quant_type="nf4",
                bnb_4bit_use_double_quant=True,
                bnb_4bit_compute_dtype=compute_dtype,
            )
            model = AutoModelForCausalLM.from_pretrained(
                weights_path,
                config=config,
                quantization_config=bnb_cfg,
                device_map={"": 0},
                use_safetensors=True,
            )
            model = prepare_model_for_kbit_training(
                model, use_gradient_checkpointing=True, gradient_checkpointing_kwargs={"use_reentrant": False},
            )
            used_4bit = True
        except Exception as e_bnb:
            if args.backend == "4bit":
                raise
            print(f"[TRAINER] 4-bit load did not work ({e_bnb}). Trying native GPU LoRA...", flush=True)
            model = None
        if model is None:
            gc.collect()
            torch.cuda.empty_cache()

    if model is None and device == "cuda":
        print(f"[TRAINER] Loading {args.base_model_id} in native GPU {compute_dtype}...", flush=True)
        model = AutoModelForCausalLM.from_pretrained(
            weights_path,
            config=config,
            dtype=compute_dtype,
            device_map={"": 0},
            use_safetensors=True,
        )
        model.gradient_checkpointing_enable(gradient_checkpointing_kwargs={"use_reentrant": False})
    elif model is None:
        print("[TRAINER] CUDA not active -- training in CPU float32 LoRA mode.", flush=True)
        model = AutoModelForCausalLM.from_pretrained(
            weights_path,
            config=config,
            dtype=torch.float32,
            use_safetensors=True,
        )

    if hasattr(model, "config"):
        model.config.use_cache = False

    targets = detect_lora_target_modules(model, args.target_modules)
    print(f"[TRAINER] Detected LoRA target modules: {targets}", flush=True)

    lora_cfg = LoraConfig(
        r=args.lora_r,
        lora_alpha=args.lora_alpha,
        target_modules=targets,
        lora_dropout=0.05,
        bias="none",
        task_type="CAUSAL_LM",
        use_rslora=False,
    )
    model = get_peft_model(model, lora_cfg)
    lora_cfg.base_model_name_or_path = args.base_model_id
    model.train()
    trainable = sum(p.numel() for p in model.parameters() if p.requires_grad)
    total_p = sum(p.numel() for p in model.parameters())
    print(f"[TRAINER] Trainable LoRA parameters: {trainable:,} / {total_p:,} ({100.0 * trainable / max(1, total_p):.3f}%)", flush=True)

    samples = []
    for r in rows:
        item = build_masked_sample(tokenizer, args.system_prompt, r["instruction"], r["output"], args.max_seq_len)
        if item is not None:
            samples.append(item)
    if len(samples) < 2:
        raise RuntimeError("Fewer than 2 tokenized samples survived max_seq_len filtering.")

    trainable_params = [p for p in model.parameters() if p.requires_grad]
    optimizer = torch.optim.AdamW(trainable_params, lr=args.learning_rate, weight_decay=0.01)
    opt_name = "AdamW"

    grad_accum = max(1, args.grad_accum)
    total_examples = len(samples) * args.epochs
    total_steps = max(1, math.ceil(total_examples / grad_accum))
    if args.max_steps > 0:
        total_steps = min(total_steps, args.max_steps)

    warmup_steps = max(2, int(total_steps * 0.10))
    def lr_lambda(cur_step):
        if cur_step < warmup_steps:
            return float(cur_step + 1) / float(max(1, warmup_steps))
        prog = float(cur_step - warmup_steps) / float(max(1, total_steps - warmup_steps))
        return max(0.08, 0.5 * (1.0 + math.cos(math.pi * min(1.0, prog))))
    scheduler = torch.optim.lr_scheduler.LambdaLR(optimizer, lr_lambda)

    print(f"[TRAINER] Starting REAL backpropagation: {total_steps} steps ({opt_name}, Cosine Warmup LR={args.learning_rate})...", flush=True)
    start_t = time.time()
    step = 0
    running_loss = 0.0
    accum_count = 0
    optimizer.zero_grad()

    for epoch in range(args.epochs):
        for idx, (input_ids, labels) in enumerate(samples):
            if step >= total_steps:
                break
            input_ids = input_ids.to(model.device)
            labels = labels.to(model.device)
            outputs = model(input_ids=input_ids, labels=labels)
            loss = outputs.loss / grad_accum
            loss_value = float(outputs.loss.item())
            if not math.isfinite(loss_value):
                raise RuntimeError(f"Training produced a non-finite loss at step {step + 1}.")
            loss.backward()
            running_loss += loss_value
            accum_count += 1

            if accum_count >= grad_accum or (epoch == args.epochs - 1 and idx == len(samples) - 1):
                torch.nn.utils.clip_grad_norm_(trainable_params, 1.0)
                optimizer.step()
                scheduler.step()
                optimizer.zero_grad()
                step += 1
                avg_loss = running_loss / max(1, accum_count)
                running_loss = 0.0
                accum_count = 0

                elapsed = time.time() - start_t
                sec_per_step = elapsed / max(1, step)
                eta = sec_per_step * max(0, total_steps - step)
                emit("TRAINING_WEIGHTS", step, total_steps, avg_loss, eta,
                     f"Epoch {epoch+1}/{args.epochs} | Step {step}/{total_steps} | Loss {avg_loss:.4f} | {sec_per_step:.2f}s/step")
        if step >= total_steps:
            break

    peft_dir.mkdir(parents=True, exist_ok=True)
    completed_path.unlink(missing_ok=True)
    # Only projection LoRA weights are trained. PEFT's automatic embedding
    # detection can mistake a padded base vocabulary for a resize; full embedding
    # tensors cannot be included in the projection-only GGUF LoRA format.
    model.save_pretrained(peft_dir, save_embedding_layers=False)
    model.config.save_pretrained(peft_dir)
    tokenizer.save_pretrained(peft_dir)
    backend = "4bit" if used_4bit else "native"
    completed_tmp = completed_path.with_suffix(".tmp")
    completed_tmp.write_text(json.dumps({
        "signature": signature, "steps": step, "loss": avg_loss, "backend": backend,
    }), encoding="utf-8")
    completed_tmp.replace(completed_path)
    print(f"[TRAINER] Saved trained PEFT neural weights to: {peft_dir}", flush=True)

    del model
    if device == "cuda":
        torch.cuda.empty_cache()
    return export_adapter(args, peft_dir, step, avg_loss, backend)


def training_signature(args, weights_path):
    with open(args.dataset, "rb") as dataset:
        dataset_id = hashlib.file_digest(dataset, "sha256").hexdigest()
    public_id = []
    for path in [args.research_dataset, *args.public_dataset]:
        if not path or not Path(path).is_file():
            continue
        digest = hashlib.sha256()
        remaining = args.knowledge_max_mib * 1024 ** 2
        with open(path, "rb") as dataset:
            while remaining:
                chunk = dataset.read(min(remaining, 1024 ** 2))
                if not chunk:
                    break
                digest.update(chunk)
                remaining -= len(chunk)
        public_id.append(digest.hexdigest())
    return [
        str(weights_path.resolve()), args.base_model_id, dataset_id, args.system_prompt, args.epochs,
        args.max_steps, args.lora_r, args.lora_alpha, args.learning_rate, args.grad_accum,
        args.max_seq_len, args.target_modules, args.backend, public_id, args.curriculum_limit, args.knowledge_max_mib,
    ]


def export_adapter(args, peft_dir, total_steps, loss, backend):
    from gguf import GGUFReader

    emit("CONVERTING_GGUF", total_steps, total_steps, loss, 20, "Converting trained LoRA weights to native GGUF...")
    conv_py = ensure_llama_cpp_converters()
    gguf_out = Path(args.output_dir).resolve() / f"{args.agent_name}-lora.gguf"
    partial = gguf_out.with_suffix(".gguf.part")
    cmd = [
        sys.executable, str(conv_py), str(Path(peft_dir).resolve()),
        "--base", str(Path(peft_dir).resolve()),
        "--outfile", str(partial),
        "--outtype", "f16",
    ]
    try:
        subprocess.run(cmd, cwd=conv_py.parent, check=True)
        if not partial.is_file() or partial.stat().st_size < 1024:
            raise RuntimeError(f"Exported LoRA GGUF missing or empty: {partial}")
        reader = GGUFReader(partial)
        if not reader.tensors:
            raise RuntimeError(f"Exported LoRA contains no tensors: {partial}")
        del reader
        partial.replace(gguf_out)
    finally:
        partial.unlink(missing_ok=True)
    print(f"[EXPORT] Verified valid GGUF LoRA ({os.path.getsize(gguf_out) / (1024*1024):.2f} MB): {gguf_out}", flush=True)

    (peft_dir / "training-complete.json").unlink(missing_ok=True)
    emit("DONE", total_steps, total_steps, loss, 0, f"REAL TRAINED WEIGHTS READY: {gguf_out}")
    print(f"LORA_GGUF_OUTPUT={gguf_out}", flush=True)
    return backend


def merge_for_ollama(args):
    import torch
    from gguf import GGUFReader
    from peft import PeftModel
    from transformers import AutoModelForCausalLM, AutoTokenizer

    original = prepare_student_model(args.base_model_id)
    adapter = Path(args.merge_ollama).resolve()
    destination = Path(args.merged_output).resolve()
    converter = ensure_llama_cpp_converters().with_name("convert_hf_to_gguf.py")
    print("[OLLAMA] Loading local base weights and merging the trained adapter on CPU.", flush=True)
    base = AutoModelForCausalLM.from_pretrained(
        original, dtype=torch.float16, low_cpu_mem_usage=True, local_files_only=True
    )
    model = PeftModel.from_pretrained(base, adapter, is_trainable=False, local_files_only=True)
    merged = model.merge_and_unload(safe_merge=True)
    tokenizer = AutoTokenizer.from_pretrained(original, local_files_only=True)
    with TemporaryDirectory(prefix="actu-ollama-merged-", dir=destination.parent) as temp:
        merged.save_pretrained(temp, safe_serialization=True)
        tokenizer.save_pretrained(temp)
        del model, base, merged
        gc.collect()
        subprocess.run([sys.executable, str(converter), temp, "--outfile", str(destination),
                        "--outtype", "f16"], cwd=converter.parent, check=True)
    reader = GGUFReader(destination)
    if not reader.tensors:
        raise RuntimeError("The merged Ollama GGUF contains no model weights.")
    print("[OLLAMA] Standalone merged GGUF is ready.", flush=True)


def run_scratch_baby_gpt(args):
    import torch
    from scratch_model import CustomStudent, ScratchStudent, answer_loss, build_tokenizer, export_custom_gguf, training_example

    device = "cuda" if torch.cuda.is_available() else "cpu"
    if args.expect_cuda and device != "cuda":
        raise RuntimeError("ACTU Native requires the CUDA GPU. No CPU training was started.")
    if device == "cuda":
        print("[SCRATCH] CUDA device: " + torch.cuda.get_device_name(), flush=True)
        torch.set_float32_matmul_precision("high")
    from itertools import chain, islice, zip_longest

    rows = {}
    extra = verified_rows(args)
    public = public_rows(args)
    public_english = []
    teacher_questions = []
    mixed = chain.from_iterable(zip_longest(iter_jsonl(args.dataset), public, extra))
    for row in islice((item for item in mixed if item is not None), args.curriculum_limit * 2):
        question, answer = row["instruction"], row["output"]
        if isinstance(question, str) and isinstance(answer, str) and len(question.strip()) >= 8 and len(answer.strip()) >= 32:
            key = question.strip().casefold()
            if key not in rows:
                rows[key] = (question.strip(), answer.strip())
                if row.get("dataset") == "actu-teacher":
                    teacher_questions.append(key)
                if row.get("dataset") == "databricks/databricks-dolly-15k":
                    public_english.append(key)
    if len(rows) < 256:
        raise RuntimeError(
            f"Random-weight training needs at least 256 distinct, usable examples; found {len(rows)}. "
            "Gather more verified knowledge in 02 and include it in training, or import a larger JSONL."
        )
    keys = list(rows)
    rng = random.Random(58)
    rng.shuffle(keys)
    if args.native_artifact and teacher_questions:
        priority = teacher_questions[:max(1, args.curriculum_limit // 2)]
        priority_keys = set(priority)
        keys = [key for key in keys if key not in priority_keys][:args.curriculum_limit - len(priority)] + priority
    else:
        keys = keys[:args.curriculum_limit]
    pairs = [rows[key] for key in keys]
    heldout = min(64, max(16, len(pairs) // 20))
    tokenizer = build_tokenizer(pairs[heldout:], args.scratch_vocab)
    config = {"vocab": tokenizer.get_vocab_size(), "context": args.scratch_context, "width": args.scratch_width,
              "heads": 8, "layers": args.scratch_layers}
    architecture = ScratchStudent if args.native_artifact else CustomStudent
    model = architecture(**config).to(device)
    examples = [training_example(tokenizer, q, a, config["context"]) for q, a in pairs]
    validation, training = examples[:heldout], examples[heldout:]
    steps = max(1200, args.max_steps)
    opt = torch.optim.AdamW(model.parameters(), lr=args.scratch_lr)
    schedule = torch.optim.lr_scheduler.CosineAnnealingLR(opt, steps, eta_min=args.scratch_lr / 10)
    training_keys = set(keys[heldout:])
    warmup = [training_example(tokenizer, "", rows[key][1], config["context"])
              for key in public_english if key in training_keys]
    if not warmup:
        warmup = [training_example(tokenizer, "", answer, config["context"]) for _, answer in pairs[heldout:]
                  if sum(c.isalpha() for c in answer) >= len(answer) * 0.55]
    english_steps = min(args.scratch_english_steps, steps // 3) if warmup else 0
    print(f"[SCRATCH] English-first warmup: {english_steps} steps; instruction training follows.", flush=True)
    best = float("inf")
    mode = "actu-native-v1" if args.native_artifact else "actu-custom-llama-v1"
    filename = f"{args.agent_name}.actumodel" if args.native_artifact else f"{args.agent_name}-scratch.pt"
    outfile = Path(args.output_dir) / filename
    start = time.time()
    for step in range(1, steps + 1):
        model.train()
        opt.zero_grad(set_to_none=True)
        examples = warmup if step <= english_steps else training
        batch_size = min(len(examples), args.scratch_batch if device == "cuda" else min(args.scratch_batch, 4))
        loss = answer_loss(model, rng.sample(examples, batch_size), device)
        if not torch.isfinite(loss):
            raise RuntimeError("Random-weight training diverged before completion.")
        loss.backward()
        torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        opt.step()
        schedule.step()
        if step == 1 or step % 20 == 0:
            eta = (time.time() - start) / step * (steps - step)
            emit("TRAINING_SCRATCH", step, steps, loss.item(), eta, f"Scratch step {step}/{steps} | loss {loss.item():.3f}")
        if (step > english_steps and step % 100 == 0) or step == steps:
            model.eval()
            with torch.no_grad():
                score = sum(answer_loss(model, validation[i:i + 4], device).item()
                            for i in range(0, len(validation), 4)) / ((len(validation) + 3) // 4)
            print(f"[SCRATCH] Held-out answer loss: {score:.3f}", flush=True)
            if score < best:
                best = score
                staging = outfile.with_suffix(".tmp")
                torch.save({"format": mode, "name": args.student_display_name or args.agent_name, "purpose": args.student_purpose, "config": config, "tokenizer": tokenizer.to_str(),
                            "state_dict": model.state_dict(), "validation_loss": best}, staging)
                staging.replace(outfile)
    if args.native_artifact:
        emit("DONE", steps, steps, best, 0, "ACTU Native model saved for Workbench.")
        print(f"SCRATCH_PT_OUTPUT={outfile}", flush=True)
        return
    checkpoint = torch.load(outfile, map_location=device, weights_only=True)
    model.load_state_dict(checkpoint["state_dict"])
    gguf_path = outfile.with_name(f"{args.agent_name}-scratch.gguf")
    emit("EXPORT", steps, steps, best, 0, "Writing standalone GGUF for Ollama and llama.cpp.")
    export_custom_gguf(model, tokenizer, gguf_path, args.agent_name)
    print(f"SCRATCH_GGUF_OUTPUT={gguf_path}", flush=True)
    emit("DONE", steps, steps, best, 0, "Random-weight student and standalone GGUF saved.")
    print(f"SCRATCH_PT_OUTPUT={outfile}", flush=True)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--native-artifact", action="store_true")
    p.add_argument("--student-purpose", default="")
    p.add_argument("--student-display-name", default="")
    p.add_argument("--mode", choices=["qlora", "scratch"], default="qlora")
    setup = p.add_mutually_exclusive_group()
    setup.add_argument("--check-environment", action="store_true")
    setup.add_argument("--preflight", action="store_true")
    setup.add_argument("--merge-ollama")
    p.add_argument("--merged-output")
    p.add_argument("--require-bitsandbytes", action="store_true")
    p.add_argument("--expect-cuda", action="store_true")
    p.add_argument("--probe", action="store_true")
    p.add_argument("--prepared-model")
    p.add_argument("--backend", choices=["auto", "4bit", "native"], default="auto")
    p.add_argument("--agent-name")
    p.add_argument("--base-model-id", default="Qwen/Qwen2.5-1.5B-Instruct")
    p.add_argument("--dataset")
    p.add_argument("--research-dataset")
    p.add_argument("--public-dataset", action="append", default=[])
    p.add_argument("--knowledge-max-mib", type=int, default=256)
    p.add_argument("--curriculum-limit", type=int, choices=range(256, 35001), metavar="256-35000", default=2000)
    p.add_argument("--scratch-width", type=int, choices=[128, 256, 384, 512], default=256)
    p.add_argument("--scratch-layers", type=int, choices=[4, 6, 8, 12], default=6)
    p.add_argument("--scratch-context", type=int, choices=[256, 384, 512, 768], default=384)
    p.add_argument("--scratch-vocab", type=int, choices=[2048, 4096, 8192, 16384], default=4096)
    p.add_argument("--scratch-batch", type=int, choices=[2, 4, 8, 12], default=8)
    p.add_argument("--scratch-english-steps", type=int, choices=[0, 100, 200, 400, 800], default=200)
    p.add_argument("--scratch-lr", type=float, choices=[0.0003, 0.0006, 0.001], default=0.0006)
    p.add_argument("--output-dir")
    p.add_argument("--system-prompt", default="You are a custom local AI.")
    p.add_argument("--epochs", type=int, default=3)
    p.add_argument("--max-steps", type=int, default=80)
    p.add_argument("--lora-r", type=int, default=16)
    p.add_argument("--lora-alpha", type=int, default=32)
    p.add_argument("--learning-rate", type=float, default=2e-4)
    p.add_argument("--grad-accum", type=int, default=2)
    p.add_argument("--max-seq-len", type=int, default=512)
    p.add_argument("--target-modules", choices=["all", "attn"], default="all")
    args = p.parse_args()

    if args.merge_ollama:
        if not args.merged_output:
            p.error("--merge-ollama requires --merged-output")
        merge_for_ollama(args)
        return
    if args.check_environment:
        check_environment(args.mode, args.require_bitsandbytes)
        print("ACTU_TRAINER_READY", flush=True)
        return
    if args.preflight:
        check_environment(args.mode)
        if args.mode == "qlora":
            preflight(args)
        return
    if not all((args.agent_name, args.dataset, args.output_dir)):
        p.error("training requires --agent-name, --dataset and --output-dir")

    os.makedirs(args.output_dir, exist_ok=True)
    if args.mode == "scratch":
        run_scratch_baby_gpt(args)
    else:
        run_qlora_training(args)


if __name__ == "__main__":
    main()
