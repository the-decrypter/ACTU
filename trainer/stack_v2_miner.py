"""Build a small code-completion curriculum from authorized Stack v2 access."""
import argparse
from collections import Counter
import gzip
from itertools import islice
import json
import os
from pathlib import Path
import re
import tempfile

REPO = "bigcode/the-stack-v2-dedup"
LANGUAGES = ("Python", "JavaScript", "TypeScript", "C-Sharp", "PowerShell", "SQL", "Rust", "Go")
LICENSES = {"MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC"}
COLUMNS = ("blob_id", "repo_name", "path", "revision_id", "detected_licenses", "gha_license_id",
           "is_vendor", "is_generated", "length_bytes", "src_encoding")
MAX_SOURCE = 16 * 1024

def candidates(files, fs):
    import pyarrow.parquet as parquet

    for name in files:
        with fs.open(name, "rb", block_size=1024 * 1024) as shard:
            for batch in parquet.ParquetFile(shard).iter_batches(batch_size=512, columns=COLUMNS):
                yield from batch.to_pylist()

def source_text(s3, row):
    response = s3.get_object(Bucket="softwareheritage", Key="content/" + row["blob_id"])
    body = response["Body"]
    try:
        with gzip.GzipFile(fileobj=body) as archive:
            data = archive.read(MAX_SOURCE + 1)
        if len(data) > MAX_SOURCE:
            return ""
        return data.decode(row.get("src_encoding") or "utf-8")
    except (LookupError, UnicodeError, OSError):
        return ""
    finally:
        body.close()

def eligible(row):
    detected = set(row.get("detected_licenses") or [])
    repo_license = row.get("gha_license_id")
    if repo_license and repo_license not in LICENSES:
        return False
    return (
        not row["is_vendor"] and not row["is_generated"]
        and 120 <= (row["length_bytes"] or 0) <= MAX_SOURCE
        and detected.issubset(LICENSES) and bool(detected or repo_license)
        and bool(row["repo_name"] and row["path"] and row["revision_id"])
        and re.fullmatch(r"[0-9a-f]{40,64}", row["blob_id"] or "") is not None
    )

def completion(code, language):
    if "\x00" in code:
        return None
    lines = code.splitlines()
    if len(lines) < 6:
        return None
    middle = len(lines) // 2
    prefix = ""
    for line in reversed(lines[:middle]):
        if len(prefix) + len(line) > 460:
            break
        prefix = line + "\n" + prefix
    continuation = ""
    for line in lines[middle:]:
        if len(continuation) + len(line) > 620:
            break
        continuation += line + "\n"
    if len(prefix.strip()) < 35 or len(continuation.strip()) < 35:
        return None
    return {
        "instruction": f"Continue this {language.replace('_', ' ')} code. Return only the next lines.\n\n{prefix}",
        "output": continuation.rstrip("\n"),
    }

def local_examples(root, languages, keywords):
    extensions = {".py": "Python", ".js": "JavaScript", ".jsx": "JavaScript", ".ts": "TypeScript",
                  ".tsx": "TypeScript", ".cs": "C-Sharp", ".ps1": "PowerShell", ".sql": "SQL",
                  ".rs": "Rust", ".go": "Go"}
    excluded = {"node_modules", "vendor", "bin", "obj", "build", "dist", "packages", "__pycache__", "venv"}
    seen = set()
    for folder, dirs, files in os.walk(root):
        parent = Path(folder)
        dirs[:] = sorted(name for name in dirs if not name.startswith(".") and name.casefold() not in excluded
                         and not (parent / name).is_symlink() and not (parent / name).is_junction())
        for filename in sorted(files):
            path = parent / filename
            language = extensions.get(path.suffix.lower())
            if language not in languages or filename.startswith(".") or path.is_symlink():
                continue
            try:
                if not path.is_file():
                    continue
                with path.open("rb") as source:
                    data = source.read(MAX_SOURCE + 1)
                if len(data) < 120 or len(data) > MAX_SOURCE or data in seen:
                    continue
                code = data.decode("utf-8-sig")
            except (OSError, UnicodeError):
                continue
            relative = path.relative_to(root).as_posix()
            if keywords and not any(term in (relative + "\n" + code).casefold() for term in keywords):
                continue
            pair = completion(code, language)
            if pair:
                seen.add(data)
                pair.update(source=relative, dataset="local-source")
                yield pair


def mine_language(rows, fetch, language, keywords, seen, repo_counts, max_fetches):
    fetched = 0
    for row in rows:
        repo = row["repo_name"]
        if not eligible(row) or repo_counts[repo] >= 8 or row["blob_id"] in seen:
            continue
        seen.add(row["blob_id"])
        if fetched >= max_fetches:
            return
        fetched += 1
        code = fetch(row)
        haystack = (row["path"] + "\n" + code).casefold()
        if not code or (keywords and not any(term in haystack for term in keywords)):
            continue
        pair = completion(code, language)
        if pair:
            repo_counts[repo] += 1
            licenses = set(row["detected_licenses"] or [])
            if row["gha_license_id"]:
                licenses.add(row["gha_license_id"])
            pair.update(
                source=f"https://github.com/{row['repo_name']}/blob/{row['revision_id']}/{row['path']}",
                license=", ".join(sorted(licenses)), stack_blob_id=row["blob_id"], dataset=REPO,
            )
            yield pair

def mix(curriculum, general):
    for index, pair in enumerate(curriculum, 1):
        yield pair
        if index % 3 == 0:
            example = next(general, None)
            if example:
                yield example

def general_pairs(path):
    with path.open(encoding="utf-8-sig") as source:
        for line in source:
            row = json.loads(line)
            if all(isinstance(row.get(key), str) and row[key].strip() for key in ("instruction", "output")):
                yield {key: value for key, value in row.items() if isinstance(value, str)}

PUBLIC_CODE = "HuggingFaceH4/CodeAlpaca_20K"

def public_examples(keywords):
    from huggingface_hub import hf_hub_download
    import pyarrow.parquet as parquet

    shard = hf_hub_download(PUBLIC_CODE, "data/train-00000-of-00001.parquet", repo_type="dataset", token=False)
    seen = set()
    for batch in parquet.ParquetFile(shard).iter_batches(batch_size=256, columns=["prompt", "completion"]):
        for row in batch.to_pylist():
            prompt = (row["prompt"] or "").strip()
            answer = (row["completion"] or "").strip()
            if not prompt or not answer or len(prompt) > 1000 or len(answer) > 1500:
                continue
            if keywords and not any(term in (prompt + "\n" + answer).casefold() for term in keywords):
                continue
            if prompt in seen:
                continue
            seen.add(prompt)
            yield {
                "instruction": prompt, "output": answer, "dataset": PUBLIC_CODE,
                "source": "https://huggingface.co/datasets/" + PUBLIC_CODE,
            }

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--languages", default="Python,JavaScript,TypeScript,C-Sharp,PowerShell,SQL")
    parser.add_argument("--topics", default="", help="Comma-separated terms matched in file paths or source text")
    parser.add_argument("--count", type=int, default=240, help="Maximum mined coding examples")
    parser.add_argument("--public", action="store_true", help="Import public CodeAlpaca training examples without credentials")
    parser.add_argument("--local-root", type=Path, help="Mine a local source folder without network credentials")
    parser.add_argument("--general", type=Path, default=Path(__file__).with_name("research_starter.jsonl"))
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    languages = list(dict.fromkeys(part.strip() for part in args.languages.split(",") if part.strip()))
    if not args.public and (not languages or any(lang not in LANGUAGES for lang in languages)):
        parser.error("Choose languages from " + ", ".join(LANGUAGES))
    if not 2 <= args.count <= 1500:
        parser.error("Count must be 2–1500.")
    if args.general.resolve() == args.output.resolve():
        parser.error("The general examples and output must be different files.")

    keywords = [part.strip().casefold() for part in args.topics.split(",") if part.strip()]
    temporary = None
    try:
        streams = []
        if args.public:
            streams.append(public_examples(keywords))
        elif args.local_root:
            if not args.local_root.is_dir():
                parser.error("Choose an existing source folder.")
            streams.append(local_examples(args.local_root.resolve(), languages, keywords))
        else:
            try:
                import boto3
                from huggingface_hub import HfFileSystem, get_token
                import pyarrow.parquet
            except ImportError:
                parser.exit(2, "Stack v2 requires boto3 and pyarrow in the ACTU trainer environment.\n")
            if not get_token():
                parser.exit(2, "Hugging Face sign-in is required. Run hf auth login in the trainer environment.\n")
            session = boto3.Session()
            if session.get_credentials() is None:
                parser.exit(2, "Software Heritage S3 credentials are missing. Configure approved AWS access, or choose a local source folder instead.\n")
            fs = HfFileSystem()
            s3 = session.client("s3")
            seen = set()
            repo_counts = Counter()
            for language in languages:
                folder = f"datasets/{REPO}/data/{language}"
                files = sorted(fs.glob(folder + "/*.parquet"))
                if not files:
                    raise RuntimeError(f"No Stack v2 Parquet shards found for {language}.")
                rows = islice(candidates(files, fs), max(4000, args.count * 24))
                streams.append(mine_language(rows, lambda row: source_text(s3, row), language, keywords,
                                             seen, repo_counts, max(300, args.count * 6)))

        def round_robin():
            while streams:
                for stream in streams[:]:
                    pair = next(stream, None)
                    if pair is None:
                        streams.remove(stream)
                    else:
                        yield pair

        code_count = total = 0
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=args.output.parent,
                                         prefix=".actu-stack-", delete=False) as target:
            temporary = Path(target.name)
            with_general = mix(islice(round_robin(), args.count), general_pairs(args.general))
            for row in with_general:
                total += 1
                code_count += row.get("dataset") == (PUBLIC_CODE if args.public else "local-source" if args.local_root else REPO)
                target.write(json.dumps(row, ensure_ascii=False) + "\n")
                if total % 25 == 0:
                    print(f"{code_count} code examples collected ({total} total).", flush=True)
        if code_count < 2:
            raise RuntimeError("Fewer than two code examples matched. Try broader topics or a different source.")
        os.replace(temporary, args.output)
        print(f"Saved {code_count} code and {total - code_count} general examples to {args.output}.", flush=True)
    except Exception as exc:
        status = getattr(getattr(exc, "response", None), "status_code", None)
        if isinstance(getattr(exc, "response", None), dict):
            status = exc.response.get("ResponseMetadata", {}).get("HTTPStatusCode")
        if type(exc).__name__ in ("NoCredentialsError", "PartialCredentialsError", "CredentialRetrievalError", "ProfileNotFound"):
            parser.exit(1, "AWS credentials could not be loaded. Configure approved Software Heritage S3 access or choose a local source folder.\n")
        if status in (401, 403):
            parser.exit(1, "Access denied. Confirm your Hugging Face dataset access and authorized Software Heritage S3 credentials.\n")
        parser.exit(1, f"Stack v2 mining failed ({type(exc).__name__}): {exc}\n")
    finally:
        if temporary:
            temporary.unlink(missing_ok=True)

if __name__ == "__main__":
    main()
