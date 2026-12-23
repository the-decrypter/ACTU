"""Line-delimited local worker for ACTU's native inference engine."""
import argparse
import json
import sys

import torch
from tokenizers import Tokenizer

from scratch_model import CustomStudent, ScratchStudent, generate


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--checkpoint", required=True)
    parser.add_argument("--require-cuda", action="store_true")
    args = parser.parse_args()
    try:
        device = "cuda" if torch.cuda.is_available() else "cpu"
        if args.require_cuda and device != "cuda":
            raise RuntimeError("The ACTU teacher requires CUDA.")
        checkpoint = torch.load(args.checkpoint, map_location="cpu", weights_only=True)
        version = checkpoint.get("format")
        if version not in {"actu-bpe-v1", "lmt-llama-v1", "actu-native-v1", "actu-custom-llama-v1"}:
            raise ValueError("This model requires the legacy scratch runtime.")
        tokenizer = Tokenizer.from_str(checkpoint["tokenizer"])
        tokenizer.encode_special_tokens = True
        constructor = CustomStudent if version in ("actu-custom-llama-v1","lmt-llama-v1") else ScratchStudent
        model = constructor(**checkpoint["config"])
        model.load_state_dict(checkpoint["state_dict"])
        model.to(device).eval()
        context = checkpoint["config"]["context"]
        validation = float(checkpoint.get("validation_loss", float("inf")))
        del checkpoint
        with torch.inference_mode():
            model(torch.tensor([[1, 2]], device=device))
        print(json.dumps({"ready": True, "device": device, "can_generate": validation <= 5.0}), flush=True)
    except Exception as exc:
        print(json.dumps({"error": str(exc)}), flush=True)
        return

    for line in sys.stdin:
        try:
            job = json.loads(line)
            if validation > 5.0:
                print(json.dumps({"answer": "This model scored below the threshold for open-ended answers. Add more varied examples and retrain."}), flush=True)
                continue
            answer = generate(tokenizer, model, str(job["prompt"]), context,
                              min(384, max(1, int(job.get("limit", 160)))),
                              min(1.2, max(0.05, float(job.get("temperature", 0.6)))), device)
            print(json.dumps({"answer": answer or "The model did not produce an answer."}), flush=True)
        except Exception as exc:
            print(json.dumps({"error": str(exc)}), flush=True)


if __name__ == "__main__":
    main()
