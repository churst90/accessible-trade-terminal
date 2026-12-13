"""Build Corpus/manifest-cosasverdes-channel.json: one item per video in the channel inventory,
obtained or not.

Usage:
    python3 -I build_manifest.py INV_DIR INDEX.json EXTRACT_GLOB FRAMES_DIR OUT.json

INV_DIR holds videos.txt / streams.txt / shorts.txt (yt-dlp flat-playlist lines
id|duration|title|availability|live_status|upload_date|view_count) and skip_music.txt (ids
deliberately not transcribed: music and non-trading uploads).  INDEX.json is the fetch/convert
index (id, date, title, duration, status, reason, kind, method, txt, words, retrieved).
EXTRACT_GLOB matches the reader JSONL files; their "summary" records give a kind tag and the
call/rule/chart counts are recorded per video.  Paths in the manifest are relative to Corpus/.
"""
import collections, glob, hashlib, json, os, re, sys

inv_dir, index_p, ext_glob, frames_dir, out_p = sys.argv[1:6]
CORPUS = os.path.dirname(os.path.abspath(out_p))

tabs = {}
for tab in ("streams", "videos", "shorts"):
    for line in open(os.path.join(inv_dir, tab + ".txt"), encoding="utf-8"):
        if line.strip():
            f = line.rstrip("\n").split("|")
            tabs.setdefault(f[0], dict(tab=tab, inv_duration=None if f[1] == "NA" else int(float(f[1])),
                                       inv_title="|".join(f[2:-4])))
skip = set(open(os.path.join(inv_dir, "skip_music.txt")).read().split())
ix = {x["id"]: x for x in json.load(open(index_p, encoding="utf-8"))}

summ, counts = {}, collections.defaultdict(collections.Counter)
for p in sorted(glob.glob(ext_glob)):
    for line in open(p, encoding="utf-8"):
        if not line.strip():
            continue
        r = json.loads(line)
        v = r.get("video")
        if not v:
            continue
        counts[v][r.get("type")] += 1
        if r.get("type") == "summary":
            summ[v] = r
frames = collections.defaultdict(list)
for f in sorted(os.listdir(frames_dir)):
    m = re.match(r"\d{4}-\d\d-\d\d_(.{11})_\d+\.jpg$", f)
    if m:
        frames[m.group(1)].append("frames/cosasverdes/" + f)

ASSETS = ["bitcoin", "btc", "ethereum", "eth", "kadena", "kda", "bepro", "trias", "verasity", "vra", "xrp",
          "solana", "cardano", "flux", "multivac", "mtv", "near", "polygon", "matic", "doge", "spx", "dxy"]


def hms(s):
    return None if s is None else "%d:%02d:%02d" % (s // 3600, s % 3600 // 60, s % 60)


items = []
for vid, t in tabs.items():
    x = ix.get(vid, {})
    title = x.get("title") or t["inv_title"]
    dur = x.get("duration") or t["inv_duration"]
    tags = [{"streams": "livestream-replay", "videos": "upload", "shorts": "short"}[t["tab"]]]
    if vid in summ and summ[vid].get("kind"):
        tags.append(summ[vid]["kind"])
    low = (title or "").lower()
    tags += sorted({a for a in ASSETS if re.search(r"\b%s\b" % a, low)})
    it = dict(id=vid, source="cosasverdes", school="structure", channel="cosasverdes",
              title=title, url="https://www.youtube.com/watch?v=" + vid,
              publish_date=None if x.get("date", "0000-00-00") == "0000-00-00" else x.get("date"),
              duration_s=dur, duration=hms(dur), tab=t["tab"], access=x.get("availability") or "public",
              retrieved=x.get("retrieved"), tags=tags)
    if vid in skip:
        it.update(obtained=False, method=None, transcript=None, vtt=None, sha256=None, words=None,
                  not_obtained_reason="skipped: music / non-trading upload")
    elif x.get("txt"):
        rel = os.path.relpath(x["txt"], CORPUS)
        data = open(x["txt"], "rb").read()
        meth = x.get("method") or {"ASR": "YouTube automatic captions (ASR)",
                                   "manual": "YouTube uploaded subtitles"}.get(x.get("kind"), x.get("kind"))
        it.update(obtained=True, method=meth, transcript=rel, vtt=rel[:-4] + ".vtt",
                  sha256=hashlib.sha256(data).hexdigest(), words=len(data.decode("utf-8").split()))
    else:
        why = x.get("reason")
        if not why:
            why = "not obtained (throttled): not attempted - the fetch was stopped after YouTube bot-checks"
        elif why in ("http-429", "bot-check"):
            why = "not obtained (throttled): YouTube refused (%s)" % why
        elif why.startswith("no English captions"):
            why = "no English captions on YouTube; Whisper fallback not obtained (audio download refused by a bot-check or failed)"
        it.update(obtained=False, method=None, transcript=None, vtt=None, sha256=None, words=None,
                  not_obtained_reason=why)
    c = counts.get(vid)
    if c:
        it["extracted"] = dict(calls=c["call"], rules=c["rule"], charts=c["chart"], self_scores=c["self_score"])
    if vid in summ:
        it["summary"] = summ[vid].get("summary")
        it["method_density"] = summ[vid].get("method_density")
    it["frames"] = frames.get(vid, [])
    items.append(it)
items.sort(key=lambda i: (i["publish_date"] or "0000", i["id"]))
ok = [i for i in items if i["obtained"]]
hours = sum(i["duration_s"] or 0 for i in ok) / 3600
out = dict(generated_by="scripts/cosasverdes-channel/build_manifest.py",
           channel="https://www.youtube.com/@cosasverdes", channel_id="UCbmx_RjElY1E_dlY_N-n1Ag",
           counts=dict(inventory=len(items), obtained=len(ok), not_obtained=len(items) - len(ok),
                       hours_obtained=round(hours, 1), words=sum(i["words"] for i in ok),
                       frames=sum(len(i["frames"]) for i in items),
                       by_method=dict(collections.Counter(i["method"] for i in ok)),
                       not_obtained_reasons=dict(collections.Counter(i["not_obtained_reason"] for i in items
                                                                     if not i["obtained"]))),
           items=items)
json.dump(out, open(out_p, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps(out["counts"], indent=1))
