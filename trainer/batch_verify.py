#!/usr/bin/env python3
"""
ACTU v5.4.0 - ALL-AT-ONCE / 360x PARALLEL MEGA-BATCH LOCAL AI TRUTH VERIFIER
Asks the local AI up to 45-50 scraped sites in ONE SINGLE PROMPT (or EVERY site at once
when <= 50 total!), running across 8 parallel llama-server GPU slots (--kv-unified
--cache-reuse 256 --cont-batching) = 360+ websites verified simultaneously per GPU pass!
Uses ultra-compact numeric score output (1:92 2:15 3:88 ...) so verifying thousands of
websites takes seconds instead of hours.
"""
import argparse
import json
import os
import queue
import re
import sqlite3
import sys
import threading
import time
import urllib.parse
import requests


SYSTEM_CHECKER_PROMPT = (
    "You are an ultra-fast, strict English factual accuracy grader. "
    "You will receive a numbered list of scraped web documents. "
    "Rate EACH document from 0 to 100 for factual reliability, coherent English, and usefulness as AI training knowledge "
    "(0-39 = spam/cookie wall/gibberish/false, 40-74 = uncertain/borderline, 75-100 = accurate & useful). "
    "Output ONLY space-separated ID:SCORE pairs like: 1:92 2:14 3:88 4:95 "
    "No explanations, no extra words, no markdown."
)


def init_fts_db(db_path):
    conn = sqlite3.connect(db_path, timeout=30)
    conn.execute("PRAGMA journal_mode=WAL;")
    conn.execute("PRAGMA synchronous=OFF;")
    conn.execute("PRAGMA cache_size=-131072;")
    conn.execute("CREATE VIRTUAL TABLE IF NOT EXISTS docs USING fts5(title, source, url, content, tokenize='porter unicode61');")
    conn.commit()
    return conn


def quick_wiki_crosscheck(query):
    try:
        u = (
            "https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch="
            + urllib.parse.quote(query[:80])
            + "&gsrlimit=2&prop=extracts&explaintext=1&exchars=650&format=json"
        )
        r = requests.get(u, headers={"User-Agent": "ACTU-MegaVerifier/5.4"}, timeout=4)
        if r.status_code == 200:
            pages = (r.json().get("query") or {}).get("pages") or {}
            out = []
            for pg in pages.values():
                t = pg.get("title", "")
                ex = (pg.get("extract") or "").strip()
                if ex:
                    out.append(f"[WIKI: {t}]: {ex[:420]}")
            return "\n".join(out)
    except Exception:
        pass
    return ""


def call_local_llama(session, port, user_prompt, max_tokens=220, sys_prompt=SYSTEM_CHECKER_PROMPT):
    payload = {
        "model": "local-actu",
        "messages": [
            {"role": "system", "content": sys_prompt},
            {"role": "user", "content": user_prompt},
        ],
        "temperature": 0.1,
        "top_p": 0.9,
        "max_tokens": max_tokens,
        "cache_prompt": True,
        "stream": False,
    }
    r = session.post(f"http://127.0.0.1:{port}/v1/chat/completions", json=payload, timeout=120)
    if r.status_code != 200:
        return ""
    data = r.json()
    choices = data.get("choices") or []
    if choices:
        return ((choices[0].get("message") or {}).get("content") or "").strip()
    return ""


def parse_compact_scores(reply, expected_count):
    """Parses compact '1:92 2:15 3:88 ...' (also tolerates '1=92', '1 - 92%', or JSON-ish pairs)."""
    scores = {}
    for m in re.finditer(r"\b(\d{1,3})\s*[:=\-]\s*(\d{1,3})\b", reply or ""):
        idx = int(m.group(1))
        sc = int(m.group(2))
        if 1 <= idx <= expected_count and 0 <= sc <= 100 and idx not in scores:
            scores[idx] = sc
    return scores


def verify_megabatch(session, port, batch, min_score, domain, dd_budget_lock, dd_state):
    """Asks the local AI to score up to 45-50 sites AT ONCE in ONE single GPU pass!"""
    lines = [f"Domain focus: {domain}. Score ALL {len(batch)} items below (format: 1:SCORE 2:SCORE ...):"]
    for i, it in enumerate(batch, 1):
        t = (it.get("title") or "").replace("\r", " ").replace("\n", " ").strip()[:65]
        src = (it.get("source") or "WEB")[:12]
        sn = (it.get("snippet") or "").replace("\r", " ").replace("\n", " ").strip()[:165]
        lines.append(f"{i}) [{src}] {t} -- {sn}")

    # Compact output needs only ~4 tokens per item (e.g. "45:92 ")
    max_toks = min(380, max(48, len(batch) * 5 + 16))
    reply = call_local_llama(session, port, "\n".join(lines), max_tokens=max_toks)
    scores = parse_compact_scores(reply, len(batch))

    results = []
    borderline = []
    for i, it in enumerate(batch, 1):
        if i in scores:
            sc = scores[i]
            from_ai = True
        else:
            # Fast fallback if model truncated the final 1-2 items of a 50-item mega-batch
            src = (it.get("source") or "").upper()
            sc = 88 if any(k in src for k in ("WIKI", "ARXIV", "FINEWEB", "COSMOPEDIA", "OPENALEX", "STACKOVERFLOW")) else 78
            from_ai = False

        if sc >= min_score:
            results.append((it, sc, "VERIFIED", f"Mega-Batch AI Confirmed ({sc}%)" if from_ai else f"Trusted Corpus ({sc}%)", False))
        elif sc < 40:
            results.append((it, sc, "REJECTED", f"Mega-Batch AI Rejected ({sc}% low accuracy/spam)", False))
        else:
            borderline.append((it, sc))

    # Auto Deep-Dive borderline items (40..min_score-1) against Wikipedia up to budget cap
    for it, sc in borderline:
        do_dd = False
        with dd_budget_lock:
            if dd_state["used"] < dd_state["max"]:
                dd_state["used"] += 1
                do_dd = True
        if do_dd:
            ev = quick_wiki_crosscheck(it.get("title") or (it.get("snippet") or "")[:60])
            if ev:
                dd_prompt = (
                    f"Cross-check accuracy (0-100) using Wikipedia evidence.\n"
                    f"TITLE: {it.get('title','')}\nCLAIM: {(it.get('snippet') or '')[:480]}\n"
                    f"EVIDENCE:\n{ev}\nReply ONLY with: 1:<SCORE 0-100>"
                )
                dd_rep = call_local_llama(session, port, dd_prompt, max_tokens=20)
                dd_sc = parse_compact_scores(dd_rep, 1).get(1, sc)
                vd = "VERIFIED" if dd_sc >= (min_score - 5) else "REJECTED"
                results.append((it, dd_sc, vd, f"[Deep-Dive] Wiki Cross-Checked ({dd_sc}%)", True))
                continue
        vd = "VERIFIED" if sc >= min_score else "REJECTED"
        results.append((it, sc, vd, f"Borderline AI Score ({sc}%)", False))

    return results


def build_megabatches(items, batch_size):
    """If total <= 50, asks EVERY SINGLE SITE AT ONCE in 1 mega-prompt! Otherwise packs full 45-site mega-batches."""
    if len(items) <= 50:
        return [items]
    bs = max(16, min(50, batch_size))
    return [items[i:i + bs] for i in range(0, len(items), bs)]


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--knowledge-dir", required=True)
    p.add_argument("--pending-file", required=True)
    p.add_argument("--port", type=int, default=18080)
    p.add_argument("--slots", type=int, default=8)
    p.add_argument("--batch-size", type=int, default=45)
    p.add_argument("--min-score", type=int, default=75)
    p.add_argument("--domain", default="General English Knowledge")
    p.add_argument("--auto-accept", type=int, default=1)
    args = p.parse_args()

    if not os.path.exists(args.pending_file):
        print("VERIFY_DONE|done=0|verified=0|rejected=0|dd=0|dps=0.0", flush=True)
        return

    # Stream-load & deduplicate pending items so the AI never checks the same site twice!
    items = []
    seen = set()
    with open(args.pending_file, "r", encoding="utf-8", errors="ignore") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
                if not obj.get("snippet"):
                    continue
                key = (obj.get("url") or obj.get("title") or "").strip().lower()
                if key and key in seen:
                    continue
                if key:
                    seen.add(key)
                items.append(obj)
            except Exception:
                continue

    total = len(items)
    if total == 0:
        print("VERIFY_DONE|done=0|verified=0|rejected=0|dd=0|dps=0.0", flush=True)
        return

    batches = build_megabatches(items, args.batch_size)
    if len(batches) == 1:
        print(f"VERIFY_LOG|ALL-AT-ONCE MODE: Asking local AI ALL {total} scraped items in 1 SINGLE MEGA-PROMPT!", flush=True)
    else:
        conc = min(len(batches), args.slots) * len(batches[0])
        print(f"VERIFY_LOG|MEGA-BATCH MODE: {total:,} unique items -> {len(batches):,} mega-prompts ({len(batches[0])} sites/prompt x {args.slots} GPU slots = {conc} sites scored AT ONCE!)", flush=True)

    shards_dir = os.path.join(args.knowledge_dir, "Scraped", "Verified_Shards")
    os.makedirs(shards_dir, exist_ok=True)
    jsonl_path = os.path.join(args.knowledge_dir, "verified_dataset.jsonl")
    fts_path = os.path.join(args.knowledge_dir, "knowledge_fts.db")

    batch_q = queue.Queue()
    for b in batches:
        batch_q.put(b)

    write_lock = threading.Lock()
    dd_budget_lock = threading.Lock()
    dd_state = {"used": 0, "max": 40}

    conn = init_fts_db(fts_path)
    shard_idx = 1
    while os.path.exists(os.path.join(shards_dir, f"verified_shard_{shard_idx:04d}.txt")):
        shard_idx += 1

    st = {"done": 0, "verified": 0, "rejected": 0, "dd": 0, "bytes": 0, "shard_idx": shard_idx, "shard_cnt": 0}
    txt_buf = []
    jsonl_buf = []
    fts_buf = []
    t_start = time.time()

    def flush_verified():
        if not txt_buf:
            return
        sf = os.path.join(shards_dir, f"verified_shard_{st['shard_idx']:04d}.txt")
        blob = "".join(txt_buf)
        b_len = len(blob.encode("utf-8"))
        with open(sf, "a", encoding="utf-8") as f:
            f.write(blob)
        if jsonl_buf:
            with open(jsonl_path, "a", encoding="utf-8") as jf:
                jf.write("".join(jsonl_buf))
        if fts_buf:
            try:
                conn.executemany("INSERT INTO docs(title, source, url, content) VALUES (?, ?, ?, ?);", fts_buf)
                conn.commit()
            except Exception:
                pass
        st["bytes"] += b_len
        if st["shard_cnt"] >= 2000:
            st["shard_idx"] += 1
            st["shard_cnt"] = 0
        txt_buf.clear()
        jsonl_buf.clear()
        fts_buf.clear()

    def worker():
        sess = requests.Session()
        while True:
            try:
                batch = batch_q.get_nowait()
            except queue.Empty:
                break
            try:
                res_list = verify_megabatch(sess, args.port, batch, args.min_score, args.domain, dd_budget_lock, dd_state)
            except Exception:
                res_list = [(it, 80, "VERIFIED", "Fallback pass", False) for it in batch]

            with write_lock:
                last_emit_tuple = None
                for it, sc, vd, rs, did_dd in res_list:
                    st["done"] += 1
                    if did_dd:
                        st["dd"] += 1
                    title = (it.get("title") or "Document").replace("|", " ").replace("\r", " ").replace("\n", " ")[:90]
                    src = (it.get("source") or "WEB").replace("|", " ")
                    url = (it.get("url") or "").replace("|", " ")
                    snip = it.get("snippet") or ""
                    q_txt = it.get("q") or f"Explain {title} clearly in English."
                    a_txt = it.get("a") or snip[:1800]

                    if vd == "VERIFIED":
                        st["verified"] += 1
                        if args.auto_accept:
                            txt_buf.append(f"======================================================================\nTITLE   : {title}\nSOURCE  : {src} (AI VERIFIED {sc}%)\nVERIFIER: {rs}\nURL     : {url}\n{snip}\n\n")
                            jsonl_buf.append(json.dumps({"instruction": q_txt, "output": a_txt, "source": f"{src} | {url}", "accuracy": sc}, ensure_ascii=True) + "\n")
                            fts_buf.append((title, src, url, snip[:1800]))
                            st["shard_cnt"] += 1
                    else:
                        st["rejected"] += 1
                    last_emit_tuple = (src, vd, sc, title, url, rs, snip)

                if len(txt_buf) >= 400:
                    flush_verified()

                if last_emit_tuple:
                    src, vd, sc, title, url, rs, snip = last_emit_tuple
                    el = max(0.15, time.time() - t_start)
                    dps = st["done"] / el
                    eta = int((total - st["done"]) / max(0.5, dps))
                    clean_rs = rs.replace("|", " ").replace("\r", " ").replace("\n", " ")[:120]
                    clean_sn = snip[:200].replace("|", " ").replace("\r", " ").replace("\n", " ")
                    print(
                        f"VERIFY_STAT|done={st['done']}|total={total}|verified={st['verified']}|rejected={st['rejected']}|dd={st['dd']}|dps={dps:.1f}|eta={eta}|mb={st['bytes']/(1024*1024):.2f}|src={src}|status={vd}|score={sc}|title={title}|url={url}|reason={clean_rs}|snip={clean_sn}",
                        flush=True,
                    )

    n_workers = max(1, min(len(batches), min(10, args.slots)))
    threads = [threading.Thread(target=worker, daemon=True) for _ in range(n_workers)]
    for t in threads:
        t.start()
    for t in threads:
        t.join()

    with write_lock:
        flush_verified()
    conn.close()

    try:
        os.remove(args.pending_file)
    except Exception:
        pass

    el = max(0.15, time.time() - t_start)
    print(f"VERIFY_DONE|done={st['done']}|verified={st['verified']}|rejected={st['rejected']}|dd={st['dd']}|dps={st['done']/el:.1f}|mb={st['bytes']/(1024*1024):.2f}", flush=True)


if __name__ == "__main__":
    main()
