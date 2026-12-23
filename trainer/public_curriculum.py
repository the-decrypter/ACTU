"""Collect bounded, anonymous training examples from public datasets."""
import argparse
from itertools import zip_longest
import json
from pathlib import Path

from huggingface_hub import hf_hub_download
from bulk_curriculum import append_examples

CODE = "HuggingFaceH4/CodeAlpaca_20K"
GENERAL = "databricks/databricks-dolly-15k"
ROSETTA = "christopher/rosetta-code"


def from_code():
    from pyarrow.parquet import ParquetFile

    path = hf_hub_download(CODE, "data/train-00000-of-00001.parquet", repo_type="dataset", token=False)
    for batch in ParquetFile(path).iter_batches(batch_size=256, columns=["prompt", "completion"]):
        for row in batch.to_pylist():
            yield row["prompt"], row["completion"], CODE, "coding", "", ""


def from_general():
    path = hf_hub_download(GENERAL, "databricks-dolly-15k.jsonl", repo_type="dataset", token=False)
    with open(path, encoding="utf-8") as source:
        for line in source:
            row = json.loads(line)
            prompt = row["instruction"]
            if row.get("context"):
                prompt += "\n\nReference:\n" + row["context"]
            yield prompt, row["response"], GENERAL, row.get("category") or "general", "", ""


def from_rosetta(languages):
    from pyarrow.parquet import ParquetFile

    shard = hf_hub_download(ROSETTA, "data/train-00000-of-00001-8b4da49264116bbf.parquet", repo_type="dataset", token=False)
    columns = ["task_name", "task_description", "task_url", "language_name", "language_url", "code"]
    for batch in ParquetFile(shard).iter_batches(batch_size=256, columns=columns):
        for row in batch.to_pylist():
            language = (row["language_name"] or "").strip()
            if not language or not row["task_name"] or (languages and language.casefold() not in languages):
                continue
            question = f"Show a {language} solution for {row['task_name']}."
            if row["task_description"]:
                question += "\n\nTask:\n" + row["task_description"].strip()[:1600]
            reference = (row["task_url"] or "") + (row["language_url"] or "")
            yield question, row["code"], ROSETTA, "coding", language, reference


def collect(output, mode, topics, limit, languages="", max_bytes=10 * 1024 ** 3):
    terms = [term.casefold().strip() for term in topics.split(",") if term.strip()]
    selected_languages = {lang.strip().casefold() for lang in languages.split(",") if lang.strip()}
    streams = []
    if mode == "code-alpaca" or (mode in ("mixed", "coding") and not selected_languages):
        streams.append(from_code())
    if mode in ("mixed", "coding", "languages"):
        streams.append(from_rosetta(selected_languages))
    if mode in ("mixed", "general"):
        streams.append(from_general())
    def examples():
        for batch in zip_longest(*streams):
            for row in batch:
                if row is None:
                    continue
                question, answer, src, category, language, reference = row
                if not question or not answer:
                    continue
                question, answer = question.strip(), answer.strip()
                if not 8 <= len(question) <= 8000 or not 16 <= len(answer) <= 12000:
                    continue
                if terms and not any(term in (question + "\n" + answer).casefold() for term in terms):
                    continue
                license_name = "CC BY-SA 3.0" if src == GENERAL else "GFDL" if src == ROSETTA else "See dataset card"
                yield {"instruction": question, "output": answer, "dataset": src,
                       "source": reference or "https://huggingface.co/datasets/" + src,
                       "category": category, "language": language, "license": license_name}

    return append_examples(output, examples(), max_bytes, limit)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mode", choices=["mixed", "coding", "general", "languages", "code-alpaca"], default="mixed")
    parser.add_argument("--topics", default="")
    parser.add_argument("--languages", default="")
    parser.add_argument("--limit", type=int, default=0)
    parser.add_argument("--max-mib", type=int, default=10240)
    args = parser.parse_args()
    if args.limit < 0 or not 1 <= args.max_mib <= 102400:
        parser.error("Use a nonnegative pair limit (0 for unlimited) and 1-102,400 MiB.")
    added, size, reason = collect(args.output, args.mode, args.topics, args.limit, args.languages, args.max_mib * 1024 ** 2)
    print(f"{reason} Added {added:,} examples. Collection size: {size / 1024 ** 3:,.2f} GiB.", flush=True)


if __name__ == "__main__":
    main()
