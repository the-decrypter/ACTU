"""Convert a confirmed LMT checkpoint using the same writer as scratch training."""
import argparse
from pathlib import Path

def convert(source, target):
    import torch
    from tokenizers import Tokenizer
    from scratch_model import CustomStudent, export_custom_gguf
    checkpoint = torch.load(source, map_location="cpu", weights_only=True)
    if checkpoint.get("format") != "lmt-llama-v1":
        raise ValueError("Legacy ACTU checkpoints use a different architecture. Open in Chat or retrain as LMT 7.1.")
    config = checkpoint["config"]
    if not (0 < config["width"] <= 512 and 0 < config["layers"] <= 12 and
            0 < config["context"] <= 768 and 0 < config["vocab"] <= 16384 and config["heads"] == 8):
        raise ValueError("Unsupported checkpoint dimensions")
    tokenizer = Tokenizer.from_str(checkpoint["tokenizer"])
    if tokenizer.get_vocab_size() != config["vocab"]:
        raise ValueError("Vocabulary size mismatch")
    model = CustomStudent(**config)
    model.load_state_dict(checkpoint["state_dict"], strict=True)
    model.eval()
    export_custom_gguf(model, tokenizer, target, checkpoint["name"])

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("--noncommercial", action="store_true", required=True)
    args = parser.parse_args()
    if args.target.suffix.lower() != ".gguf" or args.target.exists():
        parser.error("Choose a new .gguf output")
    convert(args.source, args.target)
