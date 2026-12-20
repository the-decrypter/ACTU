#!/usr/bin/env python3


"""


ACTU v1.1.0 - Real Local Neural Weight Trainer


Trains actual new neural weights from the Teacher AI's distilled dataset:


  1) qlora   : Real 4-bit NF4 QLoRA backpropagation (PyTorch CUDA + PEFT + Transformers)


               followed by native GGUF LoRA conversion for llama-server.exe --lora!


  2) scratch : Real From-Scratch Baby Transformer trained from random weights.


Zero accounts, zero API keys, 100% free local execution.


"""


import argparse


import json


import math


import os


import subprocess


import sys


import time


import urllib.request








def emit(phase, step, total, loss, eta_sec, msg=""):


    line = f"PROGRESS|phase={phase}|step={step}|total={total}|loss={loss:.4f}|eta_sec={int(max(0, eta_sec))}|msg={msg}"


    print(line, flush=True)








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








def ensure_convert_script(work_dir):


    script_path = os.path.join(work_dir, "convert_lora_to_gguf.py")


    if not os.path.exists(script_path):


        print("[EXPORT] Downloading official ggml-org/llama.cpp convert_lora_to_gguf.py...", flush=True)


        url = "https://raw.githubusercontent.com/ggml-org/llama.cpp/master/convert_lora_to_gguf.py"


        urllib.request.urlretrieve(url, script_path)


    return script_path








def run_qlora_training(args):


    import torch


    from transformers import AutoModelForCausalLM, AutoTokenizer, BitsAndBytesConfig


    from peft import LoraConfig, get_peft_model, prepare_model_for_kbit_training





    device = "cuda" if torch.cuda.is_available() else "cpu"


    print(f"[TRAINER] PyTorch {torch.__version__} | Device: {device}", flush=True)


    if device == "cuda":


        props = torch.cuda.get_device_properties(0)


        print(f"[TRAINER] GPU: {props.name} ({props.total_memory / (1024**3):.1f} GB VRAM)", flush=True)





    rows = load_jsonl(args.dataset)


    if len(rows) < 2:


        raise RuntimeError("Dataset has fewer than 2 valid Q&A pairs.")


    print(f"[TRAINER] Loaded {len(rows)} Teacher-distilled training examples.", flush=True)





    emit("LOADING_BASE", 0, 1, 0.0, 45, f"Loading Student weights: {args.base_model_id}")


    tokenizer = AutoTokenizer.from_pretrained(args.base_model_id, trust_remote_code=True)


    if tokenizer.pad_token is None:


        tokenizer.pad_token = tokenizer.eos_token





    use_4bit = (device == "cuda")


    if use_4bit:


        bnb_cfg = BitsAndBytesConfig(


            load_in_4bit=True,


            bnb_4bit_quant_type="nf4",


            bnb_4bit_use_double_quant=True,


            bnb_4bit_compute_dtype=torch.float16,


        )


        model = AutoModelForCausalLM.from_pretrained(


            args.base_model_id,


            quantization_config=bnb_cfg,


            device_map="auto",


            trust_remote_code=True,


        )


        model = prepare_model_for_kbit_training(model, use_gradient_checkpointing=True)


    else:


        print("[TRAINER] CUDA not active -- training in CPU float32 LoRA mode.", flush=True)


        model = AutoModelForCausalLM.from_pretrained(


            args.base_model_id,


            torch_dtype=torch.float32,


            trust_remote_code=True,


        )





    lora_cfg = LoraConfig(


        r=args.lora_r,


        lora_alpha=args.lora_alpha,


        target_modules=(["q_proj", "k_proj", "v_proj", "o_proj"] if args.target_modules == "attn" else ["q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"]),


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





    # Pre-tokenize dataset using the model's real chat template


    samples = []


    for r in rows:


        msgs = [


            {"role": "system", "content": args.system_prompt},


            {"role": "user", "content": r["instruction"]},


            {"role": "assistant", "content": r["output"]},


        ]


        try:


            text = tokenizer.apply_chat_template(msgs, tokenize=False, add_generation_prompt=False)


        except Exception:


            text = f"System: {args.system_prompt}\nUser: {r['instruction']}\nAssistant: {r['output']}{tokenizer.eos_token}"


        enc = tokenizer(text, truncation=True, max_length=args.max_seq_len, return_tensors="pt")


        samples.append(enc["input_ids"])





    optimizer = torch.optim.AdamW(


        [p for p in model.parameters() if p.requires_grad],


        lr=args.learning_rate,


        weight_decay=0.01,


    )





    grad_accum = max(1, args.grad_accum)


    total_examples = len(samples) * args.epochs


    total_steps = max(1, math.ceil(total_examples / grad_accum))


    if args.max_steps > 0:


        total_steps = min(total_steps, args.max_steps)





    print(f"[TRAINER] Starting REAL backpropagation: {total_steps} optimizer steps ({args.epochs} epochs, lr={args.learning_rate})...", flush=True)


    start_t = time.time()


    step = 0


    running_loss = 0.0


    accum_count = 0


    optimizer.zero_grad()





    for epoch in range(args.epochs):


        for idx, input_ids in enumerate(samples):


            if step >= total_steps:


                break


            input_ids = input_ids.to(model.device)


            outputs = model(input_ids=input_ids, labels=input_ids)


            loss = outputs.loss / grad_accum


            loss.backward()


            running_loss += float(outputs.loss.item())


            accum_count += 1





            if accum_count >= grad_accum or (epoch == args.epochs - 1 and idx == len(samples) - 1):


                torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)


                optimizer.step()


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


    tokenizer.save_pretrained(peft_dir)


    print(f"[TRAINER] Saved trained PEFT neural weights to: {peft_dir}", flush=True)





    # Free GPU memory before GGUF conversion


    del model


    if torch.cuda.is_available():


        torch.cuda.empty_cache()





    emit("CONVERTING_GGUF", total_steps, total_steps, 0.0, 20, "Converting trained LoRA weights to native GGUF...")


    conv_py = ensure_convert_script(os.path.dirname(os.path.abspath(__file__)))


    gguf_out = os.path.join(args.output_dir, f"{args.agent_name}-lora.gguf")


    cmd = [


        sys.executable, conv_py, peft_dir,


        "--base-model-id", args.base_model_id,


        "--outfile", gguf_out,


        "--outtype", "f16",


    ]


    print(f"[EXPORT] Running: {' '.join(cmd)}", flush=True)


    res = subprocess.run(cmd, capture_output=True, text=True)


    if res.stdout:


        print(res.stdout[-1500:], flush=True)


    if res.returncode != 0:


        print(res.stderr[-1500:], flush=True)


        raise RuntimeError(f"convert_lora_to_gguf.py failed with code {res.returncode}")





    emit("DONE", total_steps, total_steps, 0.0, 0, f"REAL TRAINED WEIGHTS READY: {gguf_out}")


    print(f"LORA_GGUF_OUTPUT={gguf_out}", flush=True)








def run_scratch_baby_gpt(args):


    """Builds and trains a brand-new Transformer from random weights (0 pretrained weights)."""


    import torch


    import torch.nn as nn


    import torch.nn.functional as F





    device = "cuda" if torch.cuda.is_available() else "cpu"


    print(f"[SCRATCH GPT] Training brand-new random-init Transformer on {device}...", flush=True)





    rows = load_jsonl(args.dataset)


    corpus = "\n\n".join(f"User: {r['instruction']}\n{args.agent_name}: {r['output']}" for r in rows)


    if len(corpus) < 200:


        corpus = (corpus + "\n") * 20





    chars = sorted(list(set(corpus)))


    vocab_size = len(chars)


    stoi = {ch: i for i, ch in enumerate(chars)}


    itos = {i: ch for i, ch in enumerate(chars)}


    data = torch.tensor([stoi[c] for c in corpus], dtype=torch.long)





    block_size = 128


    n_embd = 192


    n_head = 6


    n_layer = 4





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


            loss = None


            if targets is not None:


                loss = F.cross_entropy(logits.view(-1, vocab_size), targets.view(-1))


            return logits, loss





    model = BabyGPT().to(device)


    total_params = sum(p.numel() for p in model.parameters())


    print(f"[SCRATCH GPT] Random-init Transformer created: {total_params:,} parameters, vocab={vocab_size}", flush=True)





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


        "state_dict": model.state_dict(),


        "stoi": stoi, "itos": itos,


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


