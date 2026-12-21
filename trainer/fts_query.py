#!/usr/bin/env python3
"""Find question-relevant passages in ACTU's saved knowledge."""
import argparse
from collections import Counter
import hashlib
import json
import math
from pathlib import Path
import re
import sqlite3

STOP = set("""
a an and are as at be by can could did do does for from give had has have how
i in into is it its me my of on or please should show tell that the their them
then there these they this to use using want was were what when where which
while who why will with would you your example examples need help explain
make build create get would about most some many much methods ways step steps
code coding programming thing things something properly actually simple detailed quick best
""".split())
TECH = {"python", "javascript", "typescript", "rust", "golang", "java", "csharp", "cpp", "css", "html",
        "powershell", "bash", "sql", "swift", "kotlin", "ruby", "php", "dotnet", "pytorch"}
TOKEN_RE = re.compile(r"c\+\+|c#|\.net|[\w]+", re.I)
ALIASES = {"c++": "cpp", "c#": "csharp", ".net": "dotnet", "js": "javascript", "ts": "typescript"}


def terms(text):
    return [ALIASES.get(token, token) for token in TOKEN_RE.findall(text.casefold())
            if token not in STOP and (len(token) >= 2 or token == "r")]


def stem(term):
    if term in TECH:
        return term
    if term.endswith("ies") and len(term) > 4:
        return term[:-3] + "y"
    for suffix in ("ation", "ments", "ment", "ing", "ed", "es", "s"):
        if term.endswith(suffix) and len(term) - len(suffix) >= 4:
            base = term[:-len(suffix)]
            if suffix in ("ing", "ed") and base[-1:] == base[-2:-1]:
                base = base[:-1]
            return base
    return term


def words(text):
    return {stem(term) for term in terms(text)}


def passages(text):
    blocks = [block.strip() for block in re.split(r"\n\s*\n|(?<=[.!?])\s+(?=[A-Z])", text) if block.strip()]
    if not blocks:
        return
    for index, block in enumerate(blocks):
        if len(block) > 850:
            for offset in range(0, len(block), 620):
                start = max(0, offset - 100)
                yield block[start:offset + 750].strip()
        else:
            tail = blocks[index + 1] if index + 1 < len(blocks) else ""
            yield (block + (" " + tail if tail and len(block) + len(tail) <= 850 else "")).strip()


def candidates(connection, raw_terms):
    alternatives = {"cpp": '"C" OR cpp', "csharp": '"C" OR csharp', "dotnet": 'net OR dotnet',
                    "javascript": "javascript OR js", "typescript": "typescript OR ts"}
    patterns = ["(" + alternatives[word] + ")" if word in alternatives else '"' + word + '"' for word in raw_terms]
    sql = "SELECT title,source,url,content FROM docs WHERE docs MATCH ? ORDER BY bm25(docs,2,0,0,1) LIMIT 60"
    exact = connection.execute(sql, (" AND ".join(patterns),)).fetchall()
    if len(raw_terms) > 3 and len(exact) < 12:
        partial = connection.execute(sql, (" OR ".join(patterns),)).fetchall()
        return list(dict.fromkeys(exact + partial))
    return exact


def rank(rows, query, limit):
    raw = list(dict.fromkeys(terms(query)))[:12]
    required = {stem(token) for token in raw}
    tech = {token for token in required if token in TECH}
    quoted = [terms(value) for value in re.findall(r'"([^"]+)"', query)]
    if not required:
        return []
    title_content = [(row, words(row[0] or ""), words(row[3] or "")) for row in rows]
    frequencies = Counter(term for _, title, body in title_content for term in required & (title | body))
    core = set(sorted(required - tech, key=lambda term: (frequencies[term], term))[:2]) | tech
    minimum = len(required) if len(required) <= 3 else math.ceil(len(required) * 0.72)
    results = []
    for row, title_words, body_words in title_content:
        if not tech.issubset(title_words | body_words):
            continue
        best = None
        for piece in passages(row[3] or ""):
            in_body = words(piece)
            hits = required & (in_body | title_words)
            # A title alone or one broad keyword in a multi-term question is weak evidence.
            body_hits = required & in_body
            if len(hits) < minimum or not core.issubset(hits) or len(body_hits) < min(2, len(required)):
                continue
            if quoted and any(phrase and (" " + " ".join(phrase) + " ") not in
                              (" " + " ".join(terms(row[0] or "")) + " | " + " ".join(terms(piece)) + " ")
                              for phrase in quoted):
                continue
            weighted = sum(1 + math.log1p(len(rows) / max(1, frequencies[term])) for term in hits)
            points = weighted + 0.75 * len(required & in_body) + 0.3 * len(required & title_words)
            if best is None or points > best[0]:
                best = points, piece
        if best:
            results.append((best[0], row[:3], best[1]))
    results.sort(key=lambda result: result[0], reverse=True)
    seen = set()
    picked = []
    for _, (title, source, url), content in results:
        key = (url or title or source or "").split("#")[0].casefold()
        if source and source.startswith("Public dataset:"):
            key += "|" + (title or "").casefold()
        if key in seen:
            continue
        seen.add(key)
        picked.append((title or "Saved example", source or "Knowledge", url or "", content))
        if len(picked) == limit:
            break
    return picked


def connect_public(path):
    """Index a bounded searchable preview; source JSONL remains the training data."""
    data = Path(path)
    index = data.with_name(data.name + ".chat.sqlite")
    state = data.stat()
    with data.open("rb") as source:
        identity = hashlib.sha256(source.read(256)).hexdigest()
    conn = sqlite3.connect(index, timeout=3)
    try:
        conn.execute("BEGIN IMMEDIATE")
        conn.execute("CREATE VIRTUAL TABLE IF NOT EXISTS docs USING fts5(title, source, url, content, tokenize='porter unicode61');")
        conn.execute("CREATE TABLE IF NOT EXISTS cursor (id INTEGER PRIMARY KEY, identity TEXT, offset INTEGER, entries INTEGER)")
        old = conn.execute("SELECT identity, offset, entries FROM cursor WHERE id=1").fetchone()
        if not old or old[0] != identity or old[1] > state.st_size:
            conn.execute("DELETE FROM docs")
            offset, count = 0, 0
        else:
            _, offset, count = old
        if offset < state.st_size and count < 25000:
            with data.open("rb") as source:
                source.seek(offset)
                batch = []
                while count < 25000 and source.tell() < min(state.st_size, 64 * 1024 * 1024):
                    start = source.tell()
                    raw = source.readline(65536)
                    if not raw.endswith(b"\n"):
                        offset = start
                        break
                    offset = source.tell()
                    try:
                        row = json.loads(raw.decode("utf-8-sig"))
                        question, answer = row["instruction"], row["output"]
                        if not isinstance(question, str) or not isinstance(answer, str):
                            continue
                    except (ValueError, KeyError, TypeError):
                        continue
                    batch.append((question[:350], "Public dataset: " + str(row.get("dataset", "")),
                                  str(row.get("source", "")), answer[:4500]))
                    count += 1
                    if len(batch) == 256:
                        conn.executemany("INSERT INTO docs VALUES (?,?,?,?)", batch)
                        batch.clear()
                if batch:
                    conn.executemany("INSERT INTO docs VALUES (?,?,?,?)", batch)
        conn.execute("INSERT OR REPLACE INTO cursor VALUES (1,?,?,?)", (identity, offset, count))
        conn.commit()
        return conn
    except BaseException:
        conn.close()
        raise


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--db", default="")
    parser.add_argument("--index-public")
    parser.add_argument("--query", default="")
    parser.add_argument("--limit", type=int, default=4)
    parser.add_argument("--public-pack", action="append", default=[])
    args = parser.parse_args()
    if args.index_public:
        connect_public(args.index_public).close()
        return
    if not terms(args.query):
        return
    rows = []
    for path, public in [(args.db, False)] + [(path, True) for path in args.public_pack]:
        if not Path(path).is_file():
            continue
        connection = None
        try:
            connection = connect_public(path) if public else sqlite3.connect(path, timeout=3)
            rows.extend(candidates(connection, list(dict.fromkeys(terms(args.query)))[:12]))
        except (sqlite3.Error, OSError):
            continue
        finally:
            if connection:
                connection.close()
    for number, (title, source, url, content) in enumerate(rank(rows, args.query, max(1, min(6, args.limit))), 1):
        print(f"[{number}] {title} ({source})")
        if url:
            print(url)
        print(content)
        print("---")


if __name__ == "__main__":
    main()
