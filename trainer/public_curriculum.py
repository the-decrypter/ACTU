"""Collect bounded, anonymous training examples from public datasets."""
import argparse
from collections import Counter
from itertools import zip_longest
import json
import os
from pathlib import Path
import re
import tempfile

from huggingface_hub import hf_hub_download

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


def collect(output, mode, topics, limit, languages=""):
    terms = [term.casefold().strip() for term in topics.split(",") if term.strip()]
    selected_languages = {lang.strip().casefold() for lang in languages.split(",") if lang.strip()}
    streams = []
    if mode == "code-alpaca" or (mode in ("mixed", "coding") and not selected_languages):
        streams.append(from_code())
    if mode in ("mixed", "coding", "languages"):
        streams.append(from_rosetta(selected_languages))
    if mode in ("mixed", "general"):
        streams.append(from_general())
    output.parent.mkdir(parents=True, exist_ok=True)
    path = None
    saved = Counter()
    language_counts = Counter()
    duplicates = set()
    existing = 0
    try:
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=output.parent,
                                         prefix=".actu-public-", delete=False) as sink:
            path = Path(sink.name)
            if output.is_file():
                with output.open(encoding="utf-8-sig") as old:
                    for line in old:
                        row = json.loads(line)
                        duplicates.add(re.sub(r"\s+", " ", row["instruction"]).casefold())
                        sink.write(line.rstrip("\r\n") + "\n")
                        existing += 1
            for batch in zip_longest(*streams):
                for row in batch:
                    if row is None or (limit and sum(saved.values()) >= limit):
                        continue
                    question, answer, src, category, language, reference = row
                    if not question or not answer or (language and not selected_languages and language_counts[language] >= 450):
                        continue
                    question, answer = question.strip(), answer.strip()
                    if not 8 <= len(question) <= 8000 or not 16 <= len(answer) <= 12000:
                        continue
                    if terms and not any(term in (question + "\n" + answer).casefold() for term in terms):
                        continue
                    key = re.sub(r"\s+", " ", question).casefold()
                    if key in duplicates:
                        continue
                    duplicates.add(key)
                    if language:
                        language_counts[language] += 1
                    license_name = "CC BY-SA 3.0" if src == GENERAL else "GFDL" if src == ROSETTA else "See dataset card"
                    sink.write(json.dumps({"instruction": question, "output": answer, "dataset": src,
                                           "source": reference or "https://huggingface.co/datasets/" + src,
                                           "category": category, "language": language, "license": license_name},
                                          ensure_ascii=False) + "\n")
                    saved[src] += 1
                    if sum(saved.values()) % 2000 == 0:
                        print(f"Collected {sum(saved.values()):,} public training examples.", flush=True)
                if limit and sum(saved.values()) >= limit:
                    break
        if not saved:
            raise RuntimeError("No new public examples matched. Existing pairs were kept. Try a broader filter.")
        os.replace(path, output)
        return saved, language_counts, existing + sum(saved.values())
    finally:
        if path is not None:
            path.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mode", choices=["mixed", "coding", "general", "languages", "code-alpaca"], default="mixed")
    parser.add_argument("--topics", default="")
    parser.add_argument("--languages", default="")
    parser.add_argument("--limit", type=int, default=25000)
    args = parser.parse_args()
    if args.limit < 0:
        parser.error("Use a positive pair limit or 0 for unlimited.")
    totals, language_counts, total = collect(args.output, args.mode, args.topics, args.limit, args.languages)
    breakdown = ", ".join(f"{src.split('/')[-1]}: {count:,}" for src, count in totals.items())
    language_summary = f" Explicit language labels: {len(language_counts):,}." if language_counts else ""
    print(f"Added {sum(totals.values()):,} public training pairs ({breakdown}). Total: {total:,}.{language_summary}", flush=True)


if __name__ == "__main__":
    main()
