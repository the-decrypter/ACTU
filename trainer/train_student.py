#!/usr/bin/env python3
"""
ACTU v5.6.1 - Production Local Neural Weight Trainer (Windows + CUDA RTX 3070/40xx/50xx)
Features:
  - Auto-heals trainer-venv (tiktoken, sentencepiece, protobuf, blobfile, gguf, pyyaml)
  - 3-tier bulletproof tokenizer loader (works on transformers 4.x and 5.x)
  - Assistant-Only Loss Masking (-100 on prompt tokens so weights learn answers, not system prompts)
  - PagedAdamW8bit for 4-bit QLoRA (75% lower optimizer VRAM on 8GB GPUs) + Fused AdamW for micro bf16
  - Cosine LR schedule with 10% warmup + TF32 Ampere Tensor Core acceleration
  - Downloads BOTH convert_lora_to_gguf.py AND convert_hf_to_gguf.py from ggml-org/llama.cpp
  - Verifies the exported <Agent>-lora.gguf header before finishing
"""
import argparse
import json
import math
import os
import random
import subprocess
import sys
import time
import urllib.request


def emit(phase, step, total, loss, eta_sec, msg=""):
    line = f"PROGRESS|phase={phase}|step={step}|total={total}|loss={loss:.4f}|eta_sec={int(max(0, eta_sec))}|msg={msg}"
    print(line, flush=True)


def ensure_runtime_packages():
    """Auto-heals trainer-venv by installing any missing tokenizer or GGUF export packages."""
    checks = [
        ("tiktoken", "tiktoken"),
        ("sentencepiece", "sentencepiece"),
        ("google.protobuf", "protobuf"),
        ("blobfile", "blobfile"),
        ("gguf", "gguf"),
        ("yaml", "pyyaml"),
    ]
    missing = []
    for mod, pkg in checks:
        try:
            __import__(mod)
        except Exception:
            missing.append(pkg)
    if missing:
        print(f"[TRAINER] Auto-installing missing tokenizer/GGUF packages: {', '.join(missing)}...", flush=True)
        res = subprocess.run([sys.executable, "-m", "pip", "install", "--quiet"] + missing, capture_output=True, text=True)
        if res.returncode != 0:
            print(f"[TRAINER] pip note: {res.stderr[-400:]}", flush=True)
        else:
            print("[TRAINER] All tokenizer & GGUF export dependencies verified.", flush=True)


def load_tokenizer_safe(model_id):
    """3-tier bulletproof tokenizer loader immune to transformers 5.x fast-conversion crashes."""
    from transformers import AutoTokenizer, PreTrainedTokenizerFast
    from huggingface_hub import hf_hub_download

    # Tier 1: Standard AutoTokenizer
    try:
        tok = AutoTokenizer.from_pretrained(model_id, trust_remote_code=True)
        if tok.pad_token is None:
            tok.pad_token = tok.eos_token
        return tok
    except Exception as e1:
        print(f"[TRAINER] AutoTokenizer fast path note ({e1}); trying direct tokenizer.json loader...", flush=True)

    # Tier 2: Direct tokenizer.json -> PreTrainedTokenizerFast
    try:
        tok_json = hf_hub_download(repo_id=model_id, filename="tokenizer.json")
        cfg_json = {}
        try:
            cfg_path = hf_hub_download(repo_id=model_id, filename="tokenizer_config.json")
            with open(cfg_path, "r", encoding="utf-8") as cf:
                cfg_json = json.load(cf)
        except Exception:
            cfg_json = {}

        def _tok_str(val):
            if isinstance(val, dict):
                return val.get("content")
            return val if isinstance(val, str) else None

        kwargs = {"tokenizer_file": tok_json}
        for k in ("bos_token", "eos_token", "unk_token", "pad_token"):
            v = _tok_str(cfg_json.get(k))
            if v:
                kwargs[k] = v
        if cfg_json.get("chat_template"):
            kwargs["chat_template"] = cfg_json["chat_template"]

        tok = PreTrainedTokenizerFast(**kwargs)
        if tok.eos_token is None:
            for cand in ("<|im_end|>", "<|eot_id|>", "</s>", "<|endoftext|>"):
                if cand in tok.get_vocab():
                    tok.eos_token = cand
                    break
        if tok.pad_token is None:
            tok.pad_token = tok.eos_token or "<|endoftext|>"
        print(f"[TRAINER] Loaded tokenizer cleanly via direct tokenizer.json ({model_id}).", flush=True)
        return tok
    except Exception as e2:
        print(f"[TRAINER] Direct tokenizer.json note ({e2}); trying slow tokenizer...", flush=True)

    # Tier 3: Slow tokenizer fallback
    tok = AutoTokenizer.from_pretrained(model_id, use_fast=False, trust_remote_code=True)
    if tok.pad_token is None:
        tok.pad_token = tok.eos_token
    return tok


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


def load_jsonl(path):
    rows = []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
                if "instruction" in obj and "output" in obj:
                    rows.append(obj)
            except Exception:
                continue
    return rows


def ensure_llama_cpp_converters():
    """Downloads BOTH convert_lora_to_gguf.py AND its required sibling convert_hf_to_gguf.py!"""
    cache_dir = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "ACTU", "trainer-cache")
    os.makedirs(cache_dir, exist_ok=True)
    base_raw = "https://raw.githubusercontent.com/ggml-org/llama.cpp/master/"
    for fn in ("convert_hf_to_gguf.py", "convert_lora_to_gguf.py"):
        dest = os.path.join(cache_dir, fn)
        if not os.path.exists(dest) or os.path.getsize(dest) < 4000:
            print(f"[EXPORT] Downloading official ggml-org/llama.cpp {fn}...", flush=True)
            urllib.request.urlretrieve(base_raw + fn, dest)
    return cache_dir, os.path.join(cache_dir, "convert_lora_to_gguf.py")


def build_interleaved_curriculum(rows):
    """Keeps identity + teacher anchor pairs interleaved throughout so even short runs learn both identity & knowledge."""
    if len(rows) <= 60:
        return rows
    anchors = rows[:60]
    pool = rows[60:]
    if len(pool) > 1940:
        print(f"[TRAINER] Massive knowledge set ({len(rows):,} pairs) -- sampling 1,940 diverse pairs + all 60 identity/teacher anchors!", flush=True)
        pool = random.sample(pool, 1940)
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
    f_enc = tokenizer(full_txt, truncation=True, max_length=max_seq_len, return_tensors="pt")
    input_ids = f_enc["input_ids"]
    seq_len = input_ids.shape[1]
    if seq_len < 6:
        return None

    labels = input_ids.clone()
    mask_len = min(len(p_ids), seq_len - 2)
    if mask_len > 0:
        labels[:, :mask_len] = -100
    return input_ids, labels


def run_qlora_training(args):
    ensure_runtime_packages()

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

    rows = load_jsonl(args.dataset)
    if len(rows) < 2:
        raise RuntimeError("Dataset has fewer than 2 valid Q&A pairs.")
    rows = build_interleaved_curriculum(rows)
    print(f"[TRAINER] Prepared {len(rows)} interleaved English examples (Assistant-Only Loss Masking ON).", flush=True)

    emit("LOADING_BASE", 0, 1, 0.0, 45, f"Loading Student weights & tokenizer: {args.base_model_id}")
    tokenizer = load_tokenizer_safe(args.base_model_id)

    is_micro = ("360m" in args.base_model_id.lower()) or ("0.5b" in args.base_model_id.lower())
    used_4bit = False
    model = None
    compute_dtype = torch.bfloat16 if (device == "cuda" and torch.cuda.is_bf16_supported()) else torch.float16

    if device == "cuda" and not is_micro:
        try:
            bnb_cfg = BitsAndBytesConfig(
                load_in_4bit=True,
                bnb_4bit_quant_type="nf4",
                bnb_4bit_use_double_quant=True,
                bnb_4bit_compute_dtype=compute_dtype,
            )
            model = AutoModelForCausalLM.from_pretrained(
                args.base_model_id,
                quantization_config=bnb_cfg,
                device_map="auto",
                trust_remote_code=True,
            )
            model = prepare_model_for_kbit_training(model, use_gradient_checkpointing=True)
            used_4bit = True
        except Exception as e_bnb:
            print(f"[TRAINER] 4-bit QLoRA note ({e_bnb}); falling back to native GPU {compute_dtype} LoRA...", flush=True)
            model = None

    if model is None and device == "cuda":
        print(f"[TRAINER] Loading {args.base_model_id} in native GPU {compute_dtype}...", flush=True)
        model = AutoModelForCausalLM.from_pretrained(
            args.base_model_id,
            torch_dtype=compute_dtype,
            device_map="auto",
            trust_remote_code=True,
        )
        try:
            model.gradient_checkpointing_enable()
        except Exception:
            pass
    elif model is None:
        print("[TRAINER] CUDA not active -- training in CPU float32 LoRA mode.", flush=True)
        model = AutoModelForCausalLM.from_pretrained(
            args.base_model_id,
            torch_dtype=torch.float32,
            trust_remote_code=True,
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
    optimizer = None
    opt_name = "AdamW"
    if device == "cuda" and used_4bit:
        try:
            import bitsandbytes as bnb
            optimizer = bnb.optim.PagedAdamW8bit(trainable_params, lr=args.learning_rate, weight_decay=0.01)
            opt_name = "PagedAdamW8bit (75% less VRAM)"
        except Exception:
            optimizer = None
    if optimizer is None:
        try:
            optimizer = torch.optim.AdamW(trainable_params, lr=args.learning_rate, weight_decay=0.01, fused=(device == "cuda"))
            opt_name = "Fused CUDA AdamW" if device == "cuda" else "AdamW"
        except Exception:
            optimizer = torch.optim.AdamW(trainable_params, lr=args.learning_rate, weight_decay=0.01)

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
            loss.backward()
            running_loss += float(outputs.loss.item())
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

    peft_dir = os.path.join(args.output_dir, "peft_adapter")
    os.makedirs(peft_dir, exist_ok=True)
    model.save_pretrained(peft_dir)
    try:
        tokenizer.save_pretrained(peft_dir)
    except Exception:
        pass
    print(f"[TRAINER] Saved trained PEFT neural weights to: {peft_dir}", flush=True)

    del model
    if torch.cuda.is_available():
        torch.cuda.empty_cache()

    emit("CONVERTING_GGUF", total_steps, total_steps, 0.0, 20, "Converting trained LoRA weights to native GGUF...")
    cache_dir, conv_py = ensure_llama_cpp_converters()
    gguf_out = os.path.join(args.output_dir, f"{args.agent_name}-lora.gguf")
    cmd = [
        sys.executable, conv_py, peft_dir,
        "--base-model-id", args.base_model_id,
        "--outfile", gguf_out,
        "--outtype", "f16",
    ]
    env = os.environ.copy()
    env["PYTHONPATH"] = cache_dir + (os.pathsep + env["PYTHONPATH"] if env.get("PYTHONPATH") else "")
    print(f"[EXPORT] Running: {' '.join(cmd)}", flush=True)
    res = subprocess.run(cmd, capture_output=True, text=True, cwd=cache_dir, env=env)
    if res.stdout:
        print(res.stdout[-1500:], flush=True)
    if res.returncode != 0:
        print(res.stderr[-2000:], flush=True)
        raise RuntimeError(f"convert_lora_to_gguf.py failed with code {res.returncode}")

    # Verify exported GGUF header magic bytes before reporting DONE
    if not os.path.exists(gguf_out) or os.path.getsize(gguf_out) < 1024:
        raise RuntimeError(f"Exported LoRA GGUF missing or empty: {gguf_out}")
    with open(gguf_out, "rb") as gf:
        if gf.read(4) != b"GGUF":
            raise RuntimeError(f"Exported file does not have a valid GGUF header: {gguf_out}")
    print(f"[EXPORT] Verified valid GGUF LoRA ({os.path.getsize(gguf_out) / (1024*1024):.2f} MB): {gguf_out}", flush=True)

    emit("DONE", total_steps, total_steps, 0.0, 0, f"REAL TRAINED WEIGHTS READY: {gguf_out}")
    print(f"LORA_GGUF_OUTPUT={gguf_out}", flush=True)


def run_scratch_baby_gpt(args):
    import torch
    import torch.nn as nn
    import torch.nn.functional as F

    device = "cuda" if torch.cuda.is_available() else "cpu"
    if device == "cuda":
        torch.backends.cuda.matmul.allow_tf32 = True
        torch.backends.cudnn.allow_tf32 = True
    print(f"[SCRATCH GPT] Training random-init Transformer on {device}...", flush=True)

    rows = load_jsonl(args.dataset)
    if len(rows) > 2000:
        rows = rows[:40] + random.sample(rows[40:], 1960)
    corpus = "\n\n".join(f"User: {r['instruction']}\n{args.agent_name}: {r['output']}" for r in rows)
    if len(corpus) < 200:
        corpus = (corpus + "\n") * 20

    chars = sorted(list(set(corpus)))
    vocab_size = len(chars)
    stoi = {ch: i for i, ch in enumerate(chars)}
    itos = {i: ch for i, ch in enumerate(chars)}
    data = torch.tensor([stoi[c] for c in corpus], dtype=torch.long)

    block_size, n_embd, n_head, n_layer = 128, 192, 6, 4

    class BabyGPT(nn.Module):
        def __init__(self):
            super().__init__()
            self.tok_emb = nn.Embedding(vocab_size, n_embd)
            self.pos_emb = nn.Embedding(block_size, n_embd)
            enc_layer = nn.TransformerEncoderLayer(
                d_model=n_embd, nhead=n_head, dim_feedforward=n_embd * 4,
                dropout=0.1, batch_first=True, norm_first=True
            )
            self.blocks = nn.TransformerEncoder(enc_layer, num_layers=n_layer)
            self.ln_f = nn.LayerNorm(n_embd)
            self.head = nn.Linear(n_embd, vocab_size)

        def forward(self, idx, targets=None):
            B, T = idx.shape
            pos = torch.arange(0, T, device=idx.device)
            x = self.tok_emb(idx) + self.pos_emb(pos)
            mask = nn.Transformer.generate_square_subsequent_mask(T, device=idx.device)
            x = self.blocks(x, mask=mask)
            logits = self.head(self.ln_f(x))
            loss = F.cross_entropy(logits.view(-1, vocab_size), targets.view(-1)) if targets is not None else None
            return logits, loss

    model = BabyGPT().to(device)
    total_params = sum(p.numel() for p in model.parameters())
    opt = torch.optim.AdamW(model.parameters(), lr=3e-3)
    steps = max(100, args.max_steps if args.max_steps > 0 else 400)
    batch_size = 16
    start_t = time.time()

    for step in range(1, steps + 1):
        ix = torch.randint(0, max(1, len(data) - block_size - 1), (batch_size,))
        x = torch.stack([data[i:i + block_size] for i in ix]).to(device)
        y = torch.stack([data[i + 1:i + 1 + block_size] for i in ix]).to(device)
        _, loss = model(x, y)
        opt.zero_grad()
        loss.backward()
        opt.step()
        if step == 1 or step % 10 == 0 or step == steps:
            el = time.time() - start_t
            eta = (el / step) * (steps - step)
            emit("TRAINING_SCRATCH", step, steps, float(loss.item()), eta,
                 f"Scratch Step {step}/{steps} | Loss {loss.item():.4f} | Params {total_params:,}")

    ckpt = {
        "state_dict": model.state_dict(), "stoi": stoi, "itos": itos,
        "block_size": block_size, "n_embd": n_embd, "n_head": n_head, "n_layer": n_layer,
        "agent_name": args.agent_name,
    }
    out_pt = os.path.join(args.output_dir, f"{args.agent_name}-scratch.pt")
    torch.save(ckpt, out_pt)
    emit("DONE", steps, steps, 0.0, 0, f"FROM-SCRATCH TRANSFORMER SAVED: {out_pt}")
    print(f"SCRATCH_PT_OUTPUT={out_pt}", flush=True)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--mode", choices=["qlora", "scratch"], default="qlora")
    p.add_argument("--agent-name", required=True)
    p.add_argument("--base-model-id", default="Qwen/Qwen2.5-1.5B-Instruct")
    p.add_argument("--dataset", required=True)
    p.add_argument("--output-dir", required=True)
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

    os.makedirs(args.output_dir, exist_ok=True)
    if args.mode == "scratch":
        run_scratch_baby_gpt(args)
    else:
        run_qlora_training(args)


if __name__ == "__main__":
    main()
