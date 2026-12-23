#!/usr/bin/env python3


import argparse
import json


import torch


import torch.nn as nn


import torch.nn.functional as F





def main():


    p = argparse.ArgumentParser()


    p.add_argument("--ckpt", required=True)


    p.add_argument("--prompt", default="")
    p.add_argument("--describe-native", action="store_true")


    p.add_argument("--max-new", type=int, default=220)


    p.add_argument("--temp", type=float, default=0.75)


    args = p.parse_args()





    device = "cpu" if args.describe_native else ("cuda" if torch.cuda.is_available() else "cpu")


    ck = torch.load(args.ckpt, map_location=device, weights_only=True)


    if args.describe_native:
        if ck.get("format") not in ("actu-native-v1","lmt-llama-v1") or not isinstance(ck.get("state_dict"), dict):
            p.error("This is not an ACTU Native model.")
        print(json.dumps({"name": ck["name"], "purpose": ck["purpose"], "context": ck["config"]["context"],
                          "validation_loss": ck["validation_loss"]}))
        return

    if ck.get("format") in ("actu-bpe-v1", "lmt-llama-v1", "actu-custom-llama-v1", "actu-native-v1"):
        if ck.get("validation_loss", float("inf")) > 5.0:
            print("The student needs more varied training examples before I can show a reliable generated answer. "
                  "Use 02 Knowledge Scraper to collect and verify more examples, then train again.")
            return
        from scratch_model import CustomStudent, ScratchStudent, generate
        from tokenizers import Tokenizer
        tokenizer = Tokenizer.from_str(ck["tokenizer"])
        tokenizer.encode_special_tokens = True
        model_type = CustomStudent if ck["format"] in ("actu-custom-llama-v1","lmt-llama-v1") else ScratchStudent
        model = model_type(**ck["config"]).to(device)
        model.load_state_dict(ck["state_dict"])
        model.eval()
        answer = generate(tokenizer, model, args.prompt, ck["config"]["context"], args.max_new, args.temp, device)
        print(answer or "The student did not produce an answer for this prompt.")
        return


    stoi, itos = ck["stoi"], ck["itos"]


    vocab_size = len(stoi)


    block_size, n_embd, n_head, n_layer = ck["block_size"], ck["n_embd"], ck["n_head"], ck["n_layer"]





    class BabyGPT(nn.Module):


        def __init__(self):


            super().__init__()


            self.tok_emb = nn.Embedding(vocab_size, n_embd)


            self.pos_emb = nn.Embedding(block_size, n_embd)


            enc_layer = nn.TransformerEncoderLayer(


                d_model=n_embd, nhead=n_head, dim_feedforward=n_embd * 4,


                dropout=0.0, batch_first=True, norm_first=True


            )


            self.blocks = nn.TransformerEncoder(enc_layer, num_layers=n_layer)


            self.ln_f = nn.LayerNorm(n_embd)


            self.head = nn.Linear(n_embd, vocab_size)





        def forward(self, idx):


            B, T = idx.shape


            pos = torch.arange(0, T, device=idx.device)


            x = self.tok_emb(idx) + self.pos_emb(pos)


            mask = nn.Transformer.generate_square_subsequent_mask(T, device=idx.device)


            x = self.blocks(x, mask=mask)


            return self.head(self.ln_f(x))





    model = BabyGPT().to(device)


    model.load_state_dict(ck["state_dict"])


    model.eval()





    seed = f"User: {args.prompt}\n{ck['agent_name']}: "


    ids = [stoi.get(c, 0) for c in seed]


    x = torch.tensor([ids[-block_size:]], dtype=torch.long, device=device)


    out = []


    with torch.no_grad():


        for _ in range(args.max_new):


            logits = model(x[:, -block_size:])[:, -1, :] / max(0.05, args.temp)


            probs = F.softmax(logits, dim=-1)


            nxt = torch.multinomial(probs, num_samples=1)


            x = torch.cat([x, nxt], dim=1)


            ch = itos.get(int(nxt.item()), "")


            out.append(ch)


            if "".join(out).endswith("\nUser:"):


                out = out[:-6]


                break


    print("".join(out).strip())





if __name__ == "__main__":


    main()


