"""Stream public sources into an ACTU curriculum with a hard output cap."""
import argparse
from contextlib import closing
import hashlib
import json
from pathlib import Path
import re
import shutil
import sqlite3
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen

WIKI = "wikimedia/wikipedia"
CODE = "codeparrot/github-code-clean"
IMAGE = "huggingface/diffusers"
PERMISSIVE = {"mit", "apache-2.0", "bsd-2-clause", "bsd-3-clause", "isc", "unlicense"}


def parquet_rows(repository, folder, columns):
    from huggingface_hub import HfFileSystem
    from pyarrow.parquet import ParquetFile
    from pyarrow import ArrowInvalid
    errors = (OSError, ArrowInvalid)
    try:
        from requests.exceptions import RequestException
        errors += (RequestException,)
    except ImportError:
        pass
    try:
        from httpx import HTTPStatusError, TransportError
        errors += (HTTPStatusError, TransportError)
    except ImportError:
        pass

    fs = HfFileSystem(token=False)
    for attempt in range(4):
        try:
            shards = sorted(fs.glob(f"datasets/{repository}/{folder}/*.parquet"))
            break
        except errors as error:
            status = getattr(getattr(error, "response", None), "status_code", None)
            if isinstance(error, FileNotFoundError) or attempt == 3 or (status and status < 500 and status not in (408, 429)):
                raise RuntimeError(f"Could not list the public shards for {repository}: {type(error).__name__}.") from error
            print(f"Could not list {repository}. Retrying ({attempt + 1}/3)...", flush=True)
            time.sleep(2 ** attempt)
    if not shards:
        raise RuntimeError(f"No public Parquet files found for {repository}.")
    for shard in shards:
        print(f"Reading {shard.rsplit('/', 1)[-1]} from {repository}", flush=True)
        group = 0
        failures = 0
        while True:
            try:
                with fs.open(shard, "rb", block_size=2 ** 20) as stream:
                    parquet = ParquetFile(stream)
                    while group < parquet.num_row_groups:
                        table = parquet.read_row_group(group, columns=columns)
                        for batch in table.to_batches(max_chunksize=64):
                            yield from batch.to_pylist()
                        group += 1
                        failures = 0
                break
            except errors as error:
                status = getattr(getattr(error, "response", None), "status_code", None)
                if failures >= 3 or (status and status < 500 and status not in (408, 429)):
                    raise RuntimeError(f"Download interrupted in {shard.rsplit('/', 1)[-1]}, group {group + 1}. Run the import again to continue.") from error
                failures += 1
                print(f"Connection interrupted. Retrying the same shard group ({failures}/3)...", flush=True)
                time.sleep(2 ** (failures - 1))


def wikipedia():
    for row in parquet_rows(WIKI, "20231101.en", ["title", "text", "url"]):
        title, text = row["title"], row["text"]
        if not title or not text:
            continue
        for offset in range(0, min(len(text), 36000), 2400):
            passage = text[offset:offset + 2400].strip()
            if len(passage) >= 150:
                yield {
                    "instruction": f"Give an encyclopedic explanation of {title} (section {offset // 2400 + 1}).",
                    "output": passage, "source": row["url"], "dataset": WIKI, "license": "CC BY-SA 3.0 / GFDL",
                }


def coding(languages):
    for row in parquet_rows(CODE, "data", ["code", "repo_name", "path", "language", "license"]):
        code, language = row["code"], row["language"]
        license_name = (row["license"] or "").lower()
        if not code or not language or license_name not in PERMISSIVE or (languages and language.casefold() not in languages):
            continue
        lines = code[:12000].splitlines()
        if len(lines) < 5:
            continue
        midpoint = len(lines) // 2
        prefix = "\n".join(lines[:midpoint])[-1200:]
        answer = "\n".join(lines[midpoint:])[:3000].strip()
        if len(prefix.strip()) < 40 or len(answer) < 40:
            continue
        yield {
            "instruction": f"Continue this {language} example from {row['path']}:\n\n{prefix}",
            "output": answer, "source": f"https://github.com/{row['repo_name']}",
            "source_path": row["path"], "language": language, "dataset": CODE, "license": license_name,
        }


def images():
    pages = ("inpaint", "controlnet", "img2img", "weighted_prompts", "conditional_image_generation")
    for topic in pages:
        path = f"docs/source/en/using-diffusers/{topic}.md"
        url = f"https://raw.githubusercontent.com/huggingface/diffusers/main/{path}"
        text = ""
        for attempt in range(4):
            try:
                with urlopen(Request(url, headers={"User-Agent": "ACTU Knowledge Scraper"}), timeout=15) as response:
                    text = response.read(512 * 1024).decode("utf-8")
                break
            except OSError as error:
                status = error.code if isinstance(error, HTTPError) else None
                if status == 404:
                    break
                if attempt == 3 or (status and status < 500 and status not in (408, 429)):
                    raise RuntimeError(f"Could not download image guide {topic}: {type(error).__name__}.") from error
                print(f"Could not download image guide {topic}. Retrying ({attempt + 1}/3)...", flush=True)
                time.sleep(2 ** attempt)
        if not text:
            continue
        text = re.sub(r"<!--.*?-->", "", text, flags=re.DOTALL)
        sections = re.split(r"(?m)^(#{1,3}) +([^\n]+)\n+", text)
        for index in range(1, len(sections), 3):
            heading, content = sections[index + 1:index + 3]
            for offset in range(0, len(content), 2300):
                answer = content[offset:offset + 2300].strip()
                if len(answer) >= 150:
                    yield {
                        "instruction": f"Explain {heading} in the {topic.replace('_', ' ')} image workflow (part {offset // 2300 + 1}).",
                        "output": answer, "source": f"https://github.com/huggingface/diffusers/blob/main/{path}",
                        "dataset": IMAGE, "license": "Apache-2.0",
                    }


def key_for(example):
    content = example["instruction"] + "\n" + example["output"]
    return hashlib.sha256(content.encode("utf-8")).digest()


def append_examples(output, examples, max_bytes, max_rows):
    output.parent.mkdir(parents=True, exist_ok=True)
    reserve = 2 * 1024 ** 3
    size = output.stat().st_size if output.exists() else 0
    if size >= max_bytes:
        return 0, size, "The collection already meets the storage cap. Raise the cap to add more."
    if shutil.disk_usage(output.parent).free < reserve:
        return 0, size, "The destination drive has less than 2 GiB free."
    with closing(sqlite3.connect(str(output) + ".index.sqlite")) as db, db:
        db.execute("CREATE TABLE IF NOT EXISTS seen (key BLOB PRIMARY KEY) WITHOUT ROWID")
        db.execute("CREATE TABLE IF NOT EXISTS state (id INTEGER PRIMARY KEY, offset INTEGER NOT NULL)")
        checkpoint = db.execute("SELECT offset FROM state WHERE id=1").fetchone()
        size = output.stat().st_size if output.exists() else 0
        offset = checkpoint[0] if checkpoint and checkpoint[0] <= size else 0
        if offset == 0:
            db.execute("DELETE FROM seen")
        complete_size = offset
        if size > offset:
            with output.open("rb") as previous:
                previous.seek(offset)
                for line in previous:
                    if not line.endswith(b"\n"):
                        break
                    complete_size += len(line)
                    try:
                        db.execute("INSERT OR IGNORE INTO seen VALUES (?)", (key_for(json.loads(line)),))
                    except (ValueError, KeyError, TypeError):
                        continue
        added = 0
        reason = "The source has no more matching, unique examples."
        with output.open("ab") as sink:
            if size > complete_size:
                sink.truncate(complete_size)
                size = complete_size
            try:
                for example in examples:
                    key = key_for(example)
                    if db.execute("SELECT 1 FROM seen WHERE key=?", (key,)).fetchone():
                        continue
                    row = (json.dumps(example, ensure_ascii=False) + "\n").encode("utf-8")
                    if size + len(row) > max_bytes:
                        reason = "The next unique example would exceed the storage cap."
                        break
                    db.execute("INSERT INTO seen VALUES (?)", (key,))
                    sink.write(row)
                    size += len(row)
                    added += 1
                    if max_rows and added >= max_rows:
                        reason = "Reached the selected new-pair limit."
                        break
                    if added % 256 == 0:
                        sink.flush()
                        db.execute("INSERT OR REPLACE INTO state VALUES (1, ?)", (size,))
                        db.commit()
                        if shutil.disk_usage(output.parent).free < reserve:
                            reason = "Stopped to keep at least 2 GiB free on the destination drive."
                            break
                        if added % 2048 == 0:
                            print(f"Added {added:,} examples; saved {size / 1024 ** 3:.2f} GiB.", flush=True)
            finally:
                sink.flush()
        db.execute("INSERT OR REPLACE INTO state VALUES (1, ?)", (size,))
    return added, size, reason


def collect(output, mode, max_bytes, max_rows, topics="", selected_languages=""):
    terms = [value.strip().casefold() for value in topics.split(",") if value.strip()]
    languages = {value.strip().casefold() for value in selected_languages.split(",") if value.strip()}
    provider = {"wikipedia": wikipedia, "code-bulk": lambda: coding(languages), "image-guides": images}[mode]
    examples = (row for row in provider() if not terms or
                any(term in (row["instruction"] + "\n" + row["output"]).casefold() for term in terms))
    added, size, reason = append_examples(output, examples, max_bytes, max_rows)
    print(f"{reason} Added {added:,} examples. Collection size: {size / 1024 ** 3:,.2f} GiB.", flush=True)
    return added, size


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--mode", choices=["wikipedia", "code-bulk", "image-guides"], required=True)
    parser.add_argument("--topics", default="")
    parser.add_argument("--languages", default="")
    parser.add_argument("--limit", type=int, default=0)
    parser.add_argument("--max-mib", type=int, default=10240)
    args = parser.parse_args()
    if args.limit < 0 or not 1 <= args.max_mib <= 102400:
        parser.error("Use a nonnegative pair limit (0 for unlimited) and 1–102,400 MiB.")
    collect(args.output, args.mode, args.max_mib * 1024 ** 2, args.limit, args.topics, args.languages)


if __name__ == "__main__":
    main()
