#!/usr/bin/env python3
"""
ACTU v5.2.0 - 300 Mbps FULL-THROTTLE ANY-SITE + BULK FIREHOSE SCRAPER
Phase 1 Engine:
  A) Universal ANY-SITE Stealth Spider (curl_cffi Chrome TLS + selectolax C parser
     + recursive sitemaps + auto-seeded web-wide BFS link spider across ANY site!)
  B) Common Crawl Direct WET Streaming Firehose (on-the-fly zlib stream from latest crawl!)
  C) Direct Hugging Face CDN Parquet Multi-Stream (pyarrow C++ RowGroup decoder!)
Supports two output modes:
  --stage-pending 1 : Streams all scraped docs into knowledge\pending_verify.jsonl for Phase 2 Local AI Verification!
  --stage-pending 0 : Turbo Auto-Accept directly into Shards + verified_dataset.jsonl + SQLite FTS5!
"""
import argparse
import collections
import concurrent.futures
import gzip
import json
import os
import queue
import random
import re
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import threading
import time
import urllib.parse
import zlib


def ensure_deps():
    pkgs = [("requests", "requests"), ("pyarrow", "pyarrow"), ("curl_cffi", "curl_cffi"), ("selectolax", "selectolax")]
    missing = []
    for mod, pkg in pkgs:
        try:
            __import__(mod)
        except Exception:
            missing.append(pkg)
    if missing:
        print(f"MACH_LOG|Installing high-speed scraping stack: {', '.join(missing)}...", flush=True)
        subprocess.run([sys.executable, "-m", "pip", "install", "--quiet"] + missing, check=False)


ensure_deps()

import requests
try:
    import pyarrow.parquet as pq
    HAS_PYARROW = True
except Exception:
    HAS_PYARROW = False

try:
    from curl_cffi import requests as curl_requests
    HAS_CURL_CFFI = True
except Exception:
    HAS_CURL_CFFI = False

try:
    from selectolax.parser import HTMLParser as SelectolaxParser
    HAS_SELECTOLAX = True
except Exception:
    HAS_SELECTOLAX = False


PARQUET_SOURCES = [
    ("FINEWEB-EDU", "HuggingFaceFW/fineweb-edu", "sample-10BT"),
    ("WIKI-EN",     "wikimedia/wikipedia",       "20231101.en"),
    ("COSMOPEDIA",  "HuggingFaceTB/cosmopedia",  "web_samples_v2"),
    ("OPENORCA",    "Open-Orca/OpenOrca",        "default"),
    ("ALPACA-EN",   "yahma/alpaca-cleaned",      "default"),
    ("CODE-ALPACA", "sahil2801/CodeAlpaca-20k",  "default"),
]

# Diverse high-signal English starting hubs when user runs web-wide spider with no custom URLs pasted
AUTO_WEB_SEEDS = [
    "https://en.wikipedia.org/wiki/Portal:Contents",
    "https://news.ycombinator.com/",
    "https://dev.to/",
    "https://docs.python.org/3/tutorial/index.html",
    "https://developer.mozilla.org/en-US/docs/Web",
    "https://wiki.osdev.org/Expanded_Main_Page",
    "https://www.britannica.com/science",
    "https://www.sciencedaily.com/",
    "https://arstechnica.com/",
    "https://phys.org/",
    "https://plato.stanford.edu/contents.html",
    "https://en.wikibooks.org/wiki/Main_Page",
]

ENGLISH_STOPS = (" the ", " and ", " of ", " to ", " in ", " is ", " that ", " for ", " with ", " as ", " are ", " was ")
SKIP_EXTS = (
    ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".ico", ".bmp", ".mp4", ".mp3", ".wav",
    ".avi", ".mov", ".zip", ".tar", ".gz", ".7z", ".rar", ".exe", ".msi", ".dmg", ".pdf",
    ".css", ".js", ".woff", ".woff2", ".ttf", ".eot", ".map", ".xml", ".rss", ".atom",
)


class TokenBucket:
    def __init__(self, mbps):
        self.rate_bps = max(1.0, float(mbps)) * 1_000_000.0 / 8.0
        self.unlimited = (mbps >= 950)
        self.capacity = self.rate_bps * 0.5
        self.tokens = self.capacity
        self.last = time.monotonic()
        self.lock = threading.Lock()

    def consume(self, nbytes):
        if self.unlimited or nbytes <= 0:
            return
        while True:
            with self.lock:
                now = time.monotonic()
                dt = now - self.last
                self.last = now
                self.tokens = min(self.capacity, self.tokens + dt * self.rate_bps)
                if self.tokens >= nbytes:
                    self.tokens -= nbytes
                    return
                wait = (nbytes - self.tokens) / self.rate_bps
            time.sleep(min(0.15, max(0.002, wait)))


def is_fluent_english(text):
    if not text or len(text) < 100:
        return False
    sample = text[:600]
    ascii_letters = sum(1 for c in sample if ("a" <= c <= "z") or ("A" <= c <= "Z"))
    if ascii_letters < len(sample) * 0.42:
        return False
    non_ascii = sum(1 for c in sample if ord(c) > 127)
    if non_ascii > len(sample) * 0.09:
        return False
    low = " " + sample.lower() + " "
    hits = 0
    for w in ENGLISH_STOPS:
        if w in low:
            hits += 1
            if hits >= 2:
                return True
    return False


def init_fts_db(db_path):
    conn = sqlite3.connect(db_path, timeout=30)
    conn.execute("PRAGMA journal_mode=WAL;")
    conn.execute("PRAGMA synchronous=OFF;")
    conn.execute("PRAGMA cache_size=-131072;")
    conn.execute("CREATE VIRTUAL TABLE IF NOT EXISTS docs USING fts5(title, source, url, content, tokenize='porter unicode61');")
    conn.commit()
    return conn


def extract_html_clean(html_text, base_url):
    title, text, links = "", "", []
    if HAS_SELECTOLAX:
        try:
            tree = SelectolaxParser(html_text)
            t_node = tree.css_first("title")
            if t_node:
                title = t_node.text(strip=True)[:110]
            for a in tree.css("a[href]"):
                href = a.attributes.get("href")
                if not href or href.startswith(("#", "javascript:", "mailto:", "tel:")):
                    continue
                abs_u = urllib.parse.urljoin(base_url, href).split("#")[0].strip()
                if abs_u.startswith(("http://", "https://")):
                    low_p = urllib.parse.urlparse(abs_u).path.lower()
                    if not low_p.endswith(SKIP_EXTS):
                        links.append(abs_u)
            tree.strip_tags(["script", "style", "noscript", "svg", "iframe", "nav", "footer", "aside", "form", "button"])
            main_node = tree.css_first("article") or tree.css_first("main") or tree.css_first("body") or tree.root
            if main_node:
                raw = main_node.text(separator="\n", strip=True)
                lines = [ln.strip() for ln in raw.splitlines() if len(ln.strip()) >= 25]
                text = "\n".join(lines)
            return title, text, links
        except Exception:
            pass

    m_t = re.search(r"<title[^>]*>(.*?)</title>", html_text, re.IGNORECASE | re.DOTALL)
    if m_t:
        title = re.sub(r"\s+", " ", m_t.group(1)).strip()[:110]
    for m_a in re.finditer(r'href=["\']([^"\'#]+)["\']', html_text, re.IGNORECASE):
        abs_u = urllib.parse.urljoin(base_url, m_a.group(1)).strip()
        if abs_u.startswith(("http://", "https://")) and not urllib.parse.urlparse(abs_u).path.lower().endswith(SKIP_EXTS):
            links.append(abs_u)
    no_s = re.sub(r"<(script|style|noscript|svg|nav|footer)[^>]*>.*?</\1>", " ", html_text, flags=re.IGNORECASE | re.DOTALL)
    text = re.sub(r"\s+", " ", re.sub(r"<[^>]+>", " ", no_s)).strip()
    return title, text, links


def fetch_any_url_stealth(url, timeout=7):
    if HAS_CURL_CFFI:
        try:
            r = curl_requests.get(url, impersonate="chrome", timeout=timeout, allow_redirects=True)
            if r.status_code == 200:
                return r.text, len(r.content)
        except Exception:
            pass
    try:
        r = requests.get(
            url,
            headers={
                "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
                "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
                "Accept-Language": "en-US,en;q=0.9",
            },
            timeout=timeout,
            allow_redirects=True,
        )
        if r.status_code == 200:
            return r.text, len(r.content)
    except Exception:
        pass
    return "", 0


def discover_ddg_seed_urls(domain_query, limit=25):
    """Finds live target websites on the open internet for ANY topic the user typed."""
    found = []
    try:
        html, _ = fetch_any_url_stealth("https://html.duckduckgo.com/html/?q=" + urllib.parse.quote(domain_query), timeout=6)
        for m in re.finditer(r'class="result__a"[^>]*href="([^"]+)"', html, re.IGNORECASE):
            raw = m.group(1)
            if "uddg=" in raw:
                mu = re.search(r"uddg=([^&]+)", raw)
                if mu:
                    raw = urllib.parse.unquote(mu.group(1))
            if raw.startswith("http"):
                found.append(raw)
                if len(found) >= limit:
                    break
    except Exception:
        pass
    return found


def discover_sitemaps(seed_url, max_urls=6000):
    parsed = urllib.parse.urlparse(seed_url)
    origin = f"{parsed.scheme}://{parsed.netloc}"
    sitemap_queue = collections.deque([f"{origin}/sitemap.xml", f"{origin}/sitemap_index.xml"])
    seen_sm = set()
    discovered = []

    try:
        rob_txt, _ = fetch_any_url_stealth(f"{origin}/robots.txt", timeout=4)
        for line in rob_txt.splitlines():
            if line.lower().startswith("sitemap:"):
                sm = line.split(":", 1)[1].strip()
                if sm.startswith("http"):
                    sitemap_queue.appendleft(sm)
    except Exception:
        pass

    while sitemap_queue and len(discovered) < max_urls and len(seen_sm) < 20:
        sm_url = sitemap_queue.popleft()
        if sm_url in seen_sm:
            continue
        seen_sm.add(sm_url)
        try:
            r = requests.get(sm_url, headers={"User-Agent": "ACTU-SiteCrawler/5.2"}, timeout=5)
            if r.status_code != 200 or not r.content:
                continue
            raw = r.content
            if sm_url.endswith(".gz") or raw[:2] == b"\x1f\x8b":
                try:
                    raw = gzip.decompress(raw)
                except Exception:
                    continue
            xml_txt = raw.decode("utf-8", errors="ignore")
            locs = re.findall(r"<loc>\s*([^<\s]+)\s*</loc>", xml_txt, re.IGNORECASE)
            if "<sitemapindex" in xml_txt.lower():
                for loc in locs[:20]:
                    if loc not in seen_sm:
                        sitemap_queue.append(loc)
            else:
                for loc in locs:
                    if len(discovered) >= max_urls:
                        break
                    if loc.startswith("http") and not urllib.parse.urlparse(loc).path.lower().endswith(SKIP_EXTS):
                        discovered.append(loc)
        except Exception:
            continue
    return discovered


def discover_common_crawl_wet_urls(session, count=150):
    urls = []
    try:
        r = session.get("https://index.commoncrawl.org/collinfo.json", timeout=8)
        if r.status_code != 200:
            return urls
        colls = r.json()
        if not colls:
            return urls
        latest_id = colls[0].get("id", "")
        if not latest_id:
            return urls
        manifest_url = f"https://data.commoncrawl.org/crawl-data/{latest_id}/wet.paths.gz"
        print(f"MACH_LOG|Common Crawl archive {latest_id} connected -- streaming compressed web text at up to 300 Mbps!", flush=True)
        mr = session.get(manifest_url, timeout=15)
        if mr.status_code == 200:
            lines = gzip.decompress(mr.content).decode("utf-8", errors="ignore").splitlines()
            if lines:
                random.shuffle(lines)
                for p in lines[:count]:
                    p = p.strip()
                    if p:
                        urls.append(f"https://data.commoncrawl.org/{p}")
    except Exception as e:
        print(f"MACH_LOG|Common Crawl note: {e}", flush=True)
    return urls


def discover_parquet_urls(session, tag, dataset_id, preferred_cfg):
    urls = []
    try:
        api = f"https://datasets-server.huggingface.co/parquet?dataset={urllib.parse.quote(dataset_id)}"
        r = session.get(api, timeout=10)
        if r.status_code == 200:
            files = r.json().get("parquet_files", [])
            matched = [f for f in files if f.get("config") == preferred_cfg]
            chosen = matched if matched else files
            for f in chosen:
                u = f.get("url")
                if u:
                    urls.append((tag, dataset_id, u))
    except Exception:
        pass
    return urls


def extract_parquet_fields(row_dict, tag, dataset_id):
    title, snippet, q, a = "", "", "", ""
    url = row_dict.get("url") or f"https://huggingface.co/datasets/{dataset_id}"
    if not isinstance(url, str) or not url.startswith("http"):
        url = f"https://huggingface.co/datasets/{dataset_id}"

    if "question" in row_dict and "response" in row_dict and row_dict["question"] and row_dict["response"]:
        q = str(row_dict["question"]).strip()
        a = str(row_dict["response"]).strip()
        title = q[:90].replace("\n", " ")
        snippet = q + "\n\n" + a
    elif "instruction" in row_dict and "output" in row_dict and row_dict["instruction"] and row_dict["output"]:
        inp = str(row_dict.get("input") or "").strip()
        q = str(row_dict["instruction"]).strip() + (("\n" + inp) if inp else "")
        a = str(row_dict["output"]).strip()
        title = q[:90].replace("\n", " ")
        snippet = q + "\n\n" + a
    elif "text" in row_dict and row_dict["text"]:
        snippet = str(row_dict["text"]).strip()
        t = row_dict.get("title") or row_dict.get("prompt") or ""
        if t:
            title = str(t).strip()[:90].replace("\n", " ")
        else:
            first_line = snippet.split("\n", 1)[0].split(".", 1)[0].strip()
            title = first_line[:90] if len(first_line) >= 6 else f"{tag} Document"
        q = f"Explain {title} clearly in English."
        a = snippet[:1800]
    else:
        return None

    if len(snippet) < 110:
        return None
    return (tag, title, url, snippet[:2600], q[:400], a[:1800], "Mach_Shards")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--knowledge-dir", required=True)
    p.add_argument("--domain", default="Everything in the World")
    p.add_argument("--seed-urls", default="")
    p.add_argument("--follow-outbound", type=int, default=1)
    p.add_argument("--common-crawl", type=int, default=1)
    p.add_argument("--parquet", type=int, default=1)
    p.add_argument("--omniscient", type=int, default=1)
    p.add_argument("--english-only", type=int, default=1)
    p.add_argument("--stage-pending", type=int, default=1)
    p.add_argument("--minutes", type=int, default=15)
    p.add_argument("--max-mb", type=int, default=2000)
    p.add_argument("--max-items", type=int, default=0)
    p.add_argument("--workers", type=int, default=32)
    p.add_argument("--max-mbps", type=int, default=300)
    p.add_argument("--upload-mbps", type=int, default=30)
    args = p.parse_args()

    os.makedirs(args.knowledge_dir, exist_ok=True)
    scraped_root = os.path.join(args.knowledge_dir, "Scraped")
    os.makedirs(scraped_root, exist_ok=True)
    jsonl_path = os.path.join(args.knowledge_dir, "verified_dataset.jsonl")
    pending_path = os.path.join(args.knowledge_dir, "pending_verify.jsonl")
    fts_path = os.path.join(args.knowledge_dir, "knowledge_fts.db")

    bucket = TokenBucket(args.max_mbps)
    keywords = []
    if not args.omniscient:
        raw_kw = re.split(r"[^a-zA-Z0-9]+", args.domain.lower())
        keywords = [w for w in raw_kw if len(w) >= 3 and w not in ("the", "and", "for", "with", "everything", "world")]

    # Collect explicit user URLs, OR auto-discover live websites across the web!
    seed_urls = []
    explicit_sites = False
    for raw_u in re.split(r"[\r\n,;]+", args.seed_urls or ""):
        u = raw_u.strip()
        if not u:
            continue
        if not u.startswith(("http://", "https://")):
            u = "https://" + u
        seed_urls.append(u)
        explicit_sites = True

    if not seed_urls:
        # Auto-seed the stealth spider with live web results + universal English hubs so it scrapes ANY site!
        if keywords:
            seed_urls.extend(discover_ddg_seed_urls(args.domain, limit=20))
        seed_urls.extend(AUTO_WEB_SEEDS)

    stop_evt = threading.Event()
    write_q = queue.Queue(maxsize=60000)

    t_start = time.time()
    deadline = t_start + max(20, args.minutes * 60)
    cap_bytes = max(50, args.max_mb) * 1024 * 1024
    max_items = args.max_items if args.max_items > 0 else 10**12

    stats = {"docs": 0, "bytes": 0, "net_bytes": 0}
    stats_lock = threading.Lock()

    def writer_loop():
        conn = None if args.stage_pending else init_fts_db(fts_path)
        shard_counters = {}
        txt_buffers = collections.defaultdict(list)
        jsonl_buf = []
        pending_buf = []
        fts_buf = []
        last_emit = time.time()
        last_info = ("MACH", "Starting streams...", "", "")

        def get_shard_file(sub_folder):
            d = os.path.join(scraped_root, sub_folder)
            os.makedirs(d, exist_ok=True)
            idx, cnt = shard_counters.get(sub_folder, (1, 0))
            if cnt == 0:
                while os.path.exists(os.path.join(d, f"shard_{idx:04d}.txt")):
                    idx += 1
                shard_counters[sub_folder] = (idx, 0)
            return os.path.join(d, f"shard_{idx:04d}.txt")

        def flush_all():
            total_b = 0
            if args.stage_pending:
                if pending_buf:
                    blob = "".join(pending_buf)
                    total_b = len(blob.encode("utf-8"))
                    with open(pending_path, "a", encoding="utf-8") as pf:
                        pf.write(blob)
                    pending_buf.clear()
            else:
                for sub_folder, entries in list(txt_buffers.items()):
                    if not entries:
                        continue
                    sf = get_shard_file(sub_folder)
                    blob = "".join(entries)
                    b_len = len(blob.encode("utf-8"))
                    with open(sf, "a", encoding="utf-8") as f:
                        f.write(blob)
                    total_b += b_len
                    idx, cnt = shard_counters[sub_folder]
                    cnt += len(entries)
                    shard_counters[sub_folder] = (idx + 1, 0) if cnt >= 2000 else (idx, cnt)
                    entries.clear()
                if jsonl_buf:
                    with open(jsonl_path, "a", encoding="utf-8") as jf:
                        jf.write("".join(jsonl_buf))
                    jsonl_buf.clear()
                if fts_buf and conn is not None:
                    try:
                        conn.executemany("INSERT INTO docs(title, source, url, content) VALUES (?, ?, ?, ?);", fts_buf)
                        conn.commit()
                    except Exception:
                        pass
                    fts_buf.clear()
            if total_b > 0:
                with stats_lock:
                    stats["bytes"] += total_b

        buffered_n = 0
        while not (stop_evt.is_set() and write_q.empty()):
            try:
                item = write_q.get(timeout=0.25)
            except queue.Empty:
                flush_all()
                buffered_n = 0
                continue

            tag, title, url, snippet, q_txt, a_txt, sub_folder = item
            if args.stage_pending:
                pending_buf.append(json.dumps({
                    "source": tag, "title": title, "url": url, "snippet": snippet,
                    "q": q_txt, "a": a_txt, "folder": sub_folder
                }, ensure_ascii=True) + "\n")
            else:
                txt_buffers[sub_folder].append(
                    f"======================================================================\nTITLE  : {title}\nSOURCE : {tag}\nURL    : {url}\n{snippet}\n\n"
                )
                if q_txt and a_txt:
                    jsonl_buf.append(json.dumps({"instruction": q_txt, "output": a_txt, "source": f"{tag} | {url}", "accuracy": 95}, ensure_ascii=True) + "\n")
                fts_buf.append((title, tag, url, snippet[:1800]))

            buffered_n += 1
            last_info = (tag, title, url, snippet)

            with stats_lock:
                stats["docs"] += 1
                cur_docs = stats["docs"]
                cur_bytes = stats["bytes"]
                cur_net = stats["net_bytes"]

            if buffered_n >= 1000:
                flush_all()
                buffered_n = 0

            now = time.time()
            if now - last_emit >= 0.40:
                last_emit = now
                el = max(0.2, now - t_start)
                dps = cur_docs / el
                mbs = (cur_net / (1024 * 1024)) / el
                mbps = (cur_net * 8.0 / 1_000_000.0) / el
                mb_saved = cur_bytes / (1024 * 1024)
                l_tag, l_title, l_url, l_snip = last_info
                ct = l_title.replace("|", " ").replace("\r", " ").replace("\n", " ")[:85]
                cs = l_snip[:200].replace("|", " ").replace("\r", " ").replace("\n", " ")
                print(f"MACH_STAT|staged={args.stage_pending}|docs={cur_docs}|dps={dps:.1f}|mb={mb_saved:.2f}|mbs={mbs:.2f}|mbps={mbps:.1f}|src={l_tag}|title={ct}|url={l_url}|snip={cs}", flush=True)

            if cur_docs >= max_items or cur_bytes >= cap_bytes or time.time() >= deadline:
                stop_evt.set()

        flush_all()
        if conn is not None:
            conn.close()

    writer_t = threading.Thread(target=writer_loop, daemon=True)
    writer_t.start()

    threads = []
    session = requests.Session()
    adapter = requests.adapters.HTTPAdapter(pool_connections=128, pool_maxsize=128)
    session.mount("https://", adapter)
    session.headers.update({"User-Agent": "ACTU-MachFirehose/5.2"})

    # -----------------------------------------------------------------
    # ENGINE C: UNIVERSAL ANY-SITE HIGH-SPEED SPIDER (curl_cffi + selectolax)
    # -----------------------------------------------------------------
    if seed_urls:
        allowed_hosts = {urllib.parse.urlparse(u).netloc.lower() for u in seed_urls}
        url_q = queue.Queue()
        seen_urls = set()
        seen_lock = threading.Lock()

        def enqueue_site_url(u):
            with seen_lock:
                if u in seen_urls or len(seen_urls) > 250000:
                    return
                seen_urls.add(u)
            url_q.put(u)

        for su in seed_urls:
            enqueue_site_url(su)

        if explicit_sites:
            print(f"MACH_LOG|[ANY-SITE SPIDER] Mapping sitemaps for {len(seed_urls)} target site(s) (curl_cffi={HAS_CURL_CFFI}, selectolax={HAS_SELECTOLAX})...", flush=True)
            with concurrent.futures.ThreadPoolExecutor(max_workers=min(8, len(seed_urls))) as ex:
                for sm_list in ex.map(discover_sitemaps, seed_urls):
                    for u in sm_list:
                        enqueue_site_url(u)
        print(f"MACH_LOG|[ANY-SITE SPIDER] Queued {url_q.qsize():,} URLs (outbound={args.follow_outbound}) -- firing stealth spider swarm!", flush=True)

        def site_spider_worker():
            while not stop_evt.is_set() and time.time() < deadline:
                try:
                    u = url_q.get(timeout=1.2)
                except queue.Empty:
                    if not (args.common_crawl or args.parquet):
                        break
                    continue
                html_txt, nbytes = fetch_any_url_stealth(u, timeout=6)
                if nbytes > 0:
                    bucket.consume(nbytes)
                    with stats_lock:
                        stats["net_bytes"] += nbytes
                if not html_txt or len(html_txt) < 200:
                    continue
                title, clean_txt, found_links = extract_html_clean(html_txt, u)
                host = re.sub(r"[^A-Za-z0-9\-_]", "_", urllib.parse.urlparse(u).netloc.lower()) or "site"
                for lk in found_links:
                    lk_host = urllib.parse.urlparse(lk).netloc.lower()
                    if args.follow_outbound or (not explicit_sites) or lk_host in allowed_hosts:
                        enqueue_site_url(lk)

                if len(clean_txt) < 120:
                    continue
                if args.english_only and not is_fluent_english(clean_txt):
                    continue
                if not title:
                    title = clean_txt.split("\n", 1)[0][:85]
                q_txt = f"Summarize and explain '{title}' from {urllib.parse.urlparse(u).netloc}."
                try:
                    write_q.put(("SITE:" + host[:18], title, u, clean_txt[:2600], q_txt, clean_txt[:1800], "Sites_" + host[:24]), timeout=1.5)
                except queue.Full:
                    pass

        spider_n = max(8, min(32, args.workers))
        for _ in range(spider_n):
            t = threading.Thread(target=site_spider_worker, daemon=True)
            t.start()
            threads.append(t)

    # -----------------------------------------------------------------
    # ENGINE A: COMMON CRAWL DIRECT WET FIREHOSE (300+ Mbps Real-Web Stream!)
    # -----------------------------------------------------------------
    if args.common_crawl:
        wet_urls = discover_common_crawl_wet_urls(session, count=150)
        if wet_urls:
            wet_q = queue.Queue()
            for wu in wet_urls:
                wet_q.put(wu)

            def cc_wet_stream_worker():
                loc_sess = requests.Session()
                loc_sess.headers.update({"User-Agent": "ACTU-CommonCrawlStream/5.2"})
                while not stop_evt.is_set() and time.time() < deadline:
                    try:
                        w_url = wet_q.get_nowait()
                    except queue.Empty:
                        break
                    try:
                        with loc_sess.get(w_url, stream=True, timeout=20) as resp:
                            if resp.status_code != 200:
                                continue
                            decomp = zlib.decompressobj(16 + zlib.MAX_WBITS)
                            text_buf = ""
                            for chunk in resp.iter_content(chunk_size=1048576):
                                if stop_evt.is_set() or time.time() >= deadline:
                                    break
                                if not chunk:
                                    continue
                                bucket.consume(len(chunk))
                                with stats_lock:
                                    stats["net_bytes"] += len(chunk)
                                try:
                                    text_buf += decomp.decompress(chunk).decode("utf-8", errors="ignore")
                                except Exception:
                                    break
                                parts = text_buf.split("WARC/1.0\r\n")
                                text_buf = parts[-1]
                                for rec in parts[:-1]:
                                    if stop_evt.is_set():
                                        break
                                    if "WARC-Type: conversion" not in rec:
                                        continue
                                    sep = rec.find("\r\n\r\n")
                                    if sep < 0:
                                        continue
                                    hdr = rec[:sep]
                                    body = rec[sep + 4:].strip()
                                    if len(body) < 180:
                                        continue
                                    if args.english_only and not is_fluent_english(body):
                                        continue
                                    if keywords:
                                        lo = body[:700].lower()
                                        if not any(kw in lo for kw in keywords):
                                            continue
                                    m_uri = re.search(r"WARC-Target-URI:\s*(\S+)", hdr)
                                    t_uri = m_uri.group(1).strip() if m_uri else "https://commoncrawl.org"
                                    first_ln = body.split("\n", 1)[0].strip()
                                    title = first_ln[:90] if len(first_ln) >= 6 else urllib.parse.urlparse(t_uri).netloc
                                    snippet = body[:2600]
                                    try:
                                        write_q.put(("COMMONCRAWL", title, t_uri, snippet, f"Explain {title} in clear English.", snippet[:1800], "CommonCrawl_Web"), timeout=1.0)
                                    except queue.Full:
                                        pass
                    except Exception:
                        continue

            cc_workers = max(4, min(14, args.max_mbps // 25))
            for _ in range(cc_workers):
                t = threading.Thread(target=cc_wet_stream_worker, daemon=True)
                t.start()
                threads.append(t)

    # -----------------------------------------------------------------
    # ENGINE B: DIRECT HUGGING FACE CDN PARQUET MULTI-STREAM (ARROW C++)
    # -----------------------------------------------------------------
    tmp_dir = tempfile.mkdtemp(prefix="actu_mach_")
    if args.parquet and HAS_PYARROW:
        all_shards = []
        with concurrent.futures.ThreadPoolExecutor(max_workers=6) as ex:
            futs = [ex.submit(discover_parquet_urls, session, tag, ds, cfg) for (tag, ds, cfg) in PARQUET_SOURCES]
            for fut in concurrent.futures.as_completed(futs):
                all_shards.extend(fut.result())
        random.shuffle(all_shards)
        if all_shards:
            shard_q = queue.Queue()
            for s in all_shards:
                shard_q.put(s)

            def parquet_worker(wid):
                loc_sess = requests.Session()
                loc_sess.headers.update({"User-Agent": "ACTU-ParquetFirehose/5.2"})
                while not stop_evt.is_set() and time.time() < deadline:
                    try:
                        tag, ds_id, url = shard_q.get_nowait()
                    except queue.Empty:
                        break
                    tmp_pq = os.path.join(tmp_dir, f"p{wid}_{random.randint(1000,999999)}.parquet")
                    try:
                        with loc_sess.get(url, stream=True, timeout=20) as resp:
                            if resp.status_code != 200:
                                continue
                            c_len = int(resp.headers.get("Content-Length") or 0)
                            if c_len > 260 * 1024 * 1024:
                                continue
                            downloaded = 0
                            with open(tmp_pq, "wb") as f:
                                for chunk in resp.iter_content(chunk_size=1048576):
                                    if stop_evt.is_set() or time.time() >= deadline:
                                        break
                                    if chunk:
                                        bucket.consume(len(chunk))
                                        f.write(chunk)
                                        downloaded += len(chunk)
                                        with stats_lock:
                                            stats["net_bytes"] += len(chunk)
                            if stop_evt.is_set() or downloaded < 4096:
                                continue
                        pf = pq.ParquetFile(tmp_pq)
                        cols = pf.schema.names
                        wanted = [c for c in ("text", "title", "url", "question", "response", "instruction", "input", "output", "prompt") if c in cols]
                        if not wanted:
                            continue
                        for rg in range(pf.num_row_groups):
                            if stop_evt.is_set() or time.time() >= deadline:
                                break
                            table = pf.read_row_group(rg, columns=wanted)
                            pydict = table.to_pydict()
                            nrows = table.num_rows
                            keys = list(pydict.keys())
                            for r_i in range(nrows):
                                if stop_evt.is_set() or time.time() >= deadline:
                                    break
                                row = {k: pydict[k][r_i] for k in keys}
                                ext = extract_parquet_fields(row, tag, ds_id)
                                if not ext:
                                    continue
                                if args.english_only and not is_fluent_english(ext[3]):
                                    continue
                                if keywords:
                                    lo = (ext[1] + " " + ext[3][:650]).lower()
                                    if not any(kw in lo for kw in keywords):
                                        continue
                                try:
                                    write_q.put(ext, timeout=1.5)
                                except queue.Full:
                                    if stop_evt.is_set():
                                        break
                    except Exception:
                        pass
                    finally:
                        try:
                            if os.path.exists(tmp_pq):
                                os.remove(tmp_pq)
                        except Exception:
                            pass

            pq_workers = max(4, min(12, args.max_mbps // 30))
            for i in range(pq_workers):
                t = threading.Thread(target=parquet_worker, args=(i,), daemon=True)
                t.start()
                threads.append(t)

    for t in threads:
        t.join()

    stop_evt.set()
    writer_t.join(timeout=15)
    shutil.rmtree(tmp_dir, ignore_errors=True)

    el = max(0.5, time.time() - t_start)
    mbps = (stats["net_bytes"] * 8.0 / 1_000_000.0) / el
    print(f"MACH_DONE|staged={args.stage_pending}|docs={stats['docs']}|dps={stats['docs']/el:.1f}|mb={stats['bytes']/(1024*1024):.2f}|mbps={mbps:.1f}|sec={el:.1f}", flush=True)


if __name__ == "__main__":
    main()
