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
            for token in set(output[-48:]):
                scores[token] = scores[token] / 1.20 if scores[token] >= 0 else scores[token] * 1.20
            if len(output) >= 2:
                prefix = output[-2:]
                repeated = {output[i + 2] for i in range(len(output) - 2) if output[i:i + 2] == prefix}
                if repeated:
                    scores[list(repeated)] = -torch.inf
            values, indices = torch.topk(scores, min(24, len(scores)))
            choice = torch.multinomial((values / max(0.1, min(temperature, 0.75))).softmax(0), 1)
            token = indices[choice].item()
            if token == END:
                break
            output.append(token)
    return tokenizer.decode(output).strip()


class CustomStudent(nn.Module):
    """Llama-compatible architecture initialized locally from random weights."""
    def __init__(self, vocab, context=384, width=256, heads=8, layers=6):
        super().__init__()
        from transformers import LlamaConfig, LlamaForCausalLM

        self.core = LlamaForCausalLM(LlamaConfig(
            vocab_size=vocab, hidden_size=width, intermediate_size=width * 3,
            num_attention_heads=heads, num_key_value_heads=heads, num_hidden_layers=layers,
            max_position_embeddings=context, rms_norm_eps=1e-5, rope_theta=10000.0,
            tie_word_embeddings=True, bos_token_id=USER, eos_token_id=END, pad_token_id=PAD,
            use_cache=False,
        ))

    def forward(self, inputs):
        return self.core(input_ids=inputs, use_cache=False).logits


def export_custom_gguf(model, tokenizer, output_path, name):
    import json
    from gguf import GGUFReader, GGUFWriter, LlamaFileType, TokenType, get_tensor_name_map, MODEL_ARCH

    config = model.core.config
    vocabulary = json.loads(tokenizer.to_str())["model"]
    by_id = sorted(vocabulary["vocab"].items(), key=lambda item: item[1])
    tokens = [token for token, _ in by_id]
    merges = [" ".join(entry) if isinstance(entry, list) else entry for entry in vocabulary["merges"]]
    staged = output_path.with_suffix(".gguf.tmp")
    writer = GGUFWriter(str(staged), "llama")
    writer.add_name(name)
    writer.add_file_type(LlamaFileType.MOSTLY_F16)
    writer.add_context_length(config.max_position_embeddings)
    writer.add_embedding_length(config.hidden_size)
    writer.add_block_count(config.num_hidden_layers)
    writer.add_feed_forward_length(config.intermediate_size)
    writer.add_head_count(config.num_attention_heads)
    writer.add_head_count_kv(config.num_key_value_heads)
    writer.add_rope_dimension_count(config.head_dim)
    writer.add_rope_freq_base(config.rope_theta)
    writer.add_layer_norm_rms_eps(config.rms_norm_eps)
    writer.add_vocab_size(len(tokens))
    writer.add_tokenizer_model("gpt2")
    writer.add_tokenizer_pre("gpt-2")
    writer.add_token_list(tokens)
    writer.add_token_types([TokenType.CONTROL if index < len(SPECIAL) else TokenType.NORMAL for index in range(len(tokens))])
    writer.add_token_merges(merges)
    writer.add_bos_token_id(USER)
    writer.add_eos_token_id(END)
    writer.add_pad_token_id(PAD)
    writer.add_add_bos_token(False)
    writer.add_add_eos_token(False)
    writer.add_chat_template(
        "{% for message in messages %}{% if message['role'] == 'user' %}{{ '<user>' + message['content'] }}"
        "{% elif message['role'] == 'assistant' %}{{ '<assistant>' + message['content'] + '<end>' }}"
        "{% endif %}{% endfor %}{% if add_generation_prompt %}{{ '<assistant>' }}{% endif %}"
    )
    mapping = get_tensor_name_map(MODEL_ARCH.LLAMA, config.num_hidden_layers)
    try:
        for original, tensor in model.core.state_dict().items():
            if original == "lm_head.weight":
                continue  # llama.cpp uses the token embeddings as the tied output.
            mapped = mapping.get_name(original, try_suffixes=(".weight",))
            if mapped is None:
                raise RuntimeError(f"No GGUF mapping for {original}")
            value = tensor.detach().cpu()
            if original.endswith(("q_proj.weight", "k_proj.weight")):
                heads = config.num_key_value_heads if original.endswith("k_proj.weight") else config.num_attention_heads
                value = value.reshape(heads, 2, value.shape[0] // heads // 2, *value.shape[1:]).swapaxes(1, 2).reshape(value.shape)
            value = value.to(torch.float32 if value.ndim == 1 else torch.float16)
            writer.add_tensor(mapped, value.numpy())
        writer.write_header_to_file()
        writer.write_kv_data_to_file()
        writer.write_tensors_to_file()
    finally:
        writer.close()
    reader = GGUFReader(str(staged))
    if not reader.tensors:
        raise RuntimeError("The exported GGUF has no model tensors.")
    del reader
    staged.replace(output_path)
