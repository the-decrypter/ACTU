import torch, tempfile, subprocess, sys
from pathlib import Path
from scratch_model import build_tokenizer, CustomStudent, answer_loss, training_example
from export_lmt import convert
from gguf import GGUFReader
tok=build_tokenizer([("Where is the city?", "The city is on the coast near the hills.")]*30,512)
c=dict(vocab=tok.get_vocab_size(),width=128,layers=4,heads=8,context=256)
m=CustomStudent(**c)
opt=torch.optim.AdamW(m.parameters())
loss=answer_loss(m,[training_example(tok,"Which city?","The city on the coast.",256)],"cpu")
loss.backward()
opt.step()
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)/"test.lmt"
 t=p.with_suffix(".gguf")
 d=dict(format="lmt-llama-v1",name="Test",purpose="Test",config=c,tokenizer=tok.to_str(),validation_loss=loss.item(),state_dict=m.state_dict())
 torch.save(d,p)
 subprocess.run([sys.executable,"infer_scratch.py","--describe-native","--ckpt",str(p)],check=True)
 convert(p,t)
 print("GGUF tensors",len(GGUFReader(str(t)).tensors))
 d['format']="actu-native-v1"
 torch.save(d,p)
 try:convert(p,t)
 except ValueError:print("Rejected legacy as expected")
 else:raise AssertionError()
