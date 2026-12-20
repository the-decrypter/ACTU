"""Shared tokenizer, batching, and model for random-weight ACTU students."""
import torch
from torch import nn
from torch.nn import functional as F
from tokenizers import Tokenizer, decoders, models, pre_tokenizers, trainers

SPECIAL = ["<pad>", "<user>", "<assistant>", "<end>"]
PAD, USER, ASSISTANT, END = range(len(SPECIAL))


def build_tokenizer(rows, vocab_size=4096):
    tokenizer = Tokenizer(models.BPE())
    tokenizer.pre_tokenizer = pre_tokenizers.ByteLevel(add_prefix_space=False)
    tokenizer.decoder = decoders.ByteLevel()
    trainer = trainers.BpeTrainer(
        vocab_size=vocab_size, initial_alphabet=pre_tokenizers.ByteLevel.alphabet(),
        special_tokens=SPECIAL, show_progress=False,
    )
    tokenizer.train_from_iterator((text for q, a in rows for text in (q, a)), trainer=trainer)
    tokenizer.encode_special_tokens = True
    return tokenizer


def prompt_tokens(tokenizer, question, limit):
    return [USER] + tokenizer.encode(question).ids[-max(1, limit - 2):] + [ASSISTANT]


def training_example(tokenizer, question, answer, context):
    question_ids = prompt_tokens(tokenizer, question, context // 2)
    answer_ids = tokenizer.encode(answer).ids[:context - len(question_ids)]
    sequence = question_ids + answer_ids + [END]
    labels = [-100] * (len(question_ids) - 1) + answer_ids + [END]
    return sequence[:-1], labels


def batch_examples(examples, device):
    size = max(len(tokens) for tokens, _ in examples)
    inputs = [tokens + [PAD] * (size - len(tokens)) for tokens, _ in examples]
    labels = [targets + [-100] * (size - len(targets)) for _, targets in examples]
    return torch.tensor(inputs, device=device), torch.tensor(labels, device=device)


class ScratchStudent(nn.Module):
    def __init__(self, vocab, context=384, width=256, heads=8, layers=6):
        super().__init__()
        self.tokens = nn.Embedding(vocab, width)
        self.positions = nn.Embedding(context, width)
        layer = nn.TransformerEncoderLayer(width, heads, width * 4, batch_first=True, norm_first=True)
        self.layers = nn.TransformerEncoder(layer, layers, enable_nested_tensor=False)
        self.norm = nn.LayerNorm(width)
        self.output = nn.Linear(width, vocab, bias=False)
        self.output.weight = self.tokens.weight
        nn.init.normal_(self.tokens.weight, std=0.02)
        nn.init.normal_(self.positions.weight, std=0.02)
        self.register_buffer("causal", torch.ones(context, context, dtype=torch.bool).triu(1), persistent=False)

    def forward(self, inputs):
        length = inputs.shape[1]
        state = self.tokens(inputs) + self.positions(torch.arange(length, device=inputs.device))
        return self.output(self.norm(self.layers(state, mask=self.causal[:length, :length], is_causal=True)))


def answer_loss(model, examples, device):
    inputs, labels = batch_examples(examples, device)
    logits = model(inputs)
    return F.cross_entropy(logits.flatten(0, 1), labels.flatten(), ignore_index=-100)


def generate(tokenizer, model, question, context, max_new, temperature, device):
    source = prompt_tokens(tokenizer, question, context // 2)
    output = []
    limit = min(max_new, context - len(source))
    with torch.inference_mode():
        for _ in range(limit):
            inputs = torch.tensor([source + output], device=device)
            scores = model(inputs)[0, -1].clone()
            scores[[PAD, USER, ASSISTANT]] = -torch.inf
            for token in set(output[-32:]):
                scores[token] = scores[token] / 1.15 if scores[token] >= 0 else scores[token] * 1.15
            values, indices = torch.topk(scores, min(24, len(scores)))
            choice = torch.multinomial((values / max(0.1, min(temperature, 0.75))).softmax(0), 1)
            token = indices[choice].item()
            if token == END:
                break
            output.append(token)
    return tokenizer.decode(output).strip()
