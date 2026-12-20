#!/usr/bin/env python3
"""Millisecond BM25 Full-Text Search over ACTU's knowledge FTS5 index."""
import argparse
import os
import re
import sqlite3
import sys

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--db", required=True)
    p.add_argument("--query", required=True)
    p.add_argument("--limit", type=int, default=6)
    args = p.parse_args()

    if not os.path.exists(args.db):
        sys.exit(0)

    stopwords = {"how", "what", "why", "who", "when", "can", "could", "should", "the", "and",
                 "does", "for", "about", "please", "help", "with", "from", "that", "this"}
    tokens = list(dict.fromkeys(w for w in re.split(r"[^a-zA-Z0-9_]+", args.query.lower())
                               if (len(w) >= 3 or w == "js") and w not in stopwords))
    if not tokens:
        sys.exit(0)
    fts_q = " OR ".join(f'"{t}"' for t in tokens[:8])

    conn = sqlite3.connect(args.db, timeout=5)
    try:
        cur = conn.execute(
            "SELECT title, source, url, content FROM docs WHERE docs MATCH ? ORDER BY bm25(docs) LIMIT ?;",
            (fts_q, args.limit),
        )
        for title, source, url, content in cur.fetchall():
            print(f"[{source}] {title} ({url})")
            print(content[:1200].strip())
            print("---")
    except Exception:
        pass
    finally:
        conn.close()

if __name__ == "__main__":
    main()
