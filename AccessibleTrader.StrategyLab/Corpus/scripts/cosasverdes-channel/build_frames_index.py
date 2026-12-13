"""Build frames/cosasverdes/INDEX.csv: one row per kept frame.

Usage:
    python3 -I build_frames_index.py FRAME_INPUTS_GLOB FRAME_READS_GLOB OUT.csv

FRAME_INPUTS_GLOB: the JSONL lists given to the frame readers (file, video, t, date, and the
transcript context: asset_hint, timeframe_hint, what, levels_said, quote).
FRAME_READS_GLOB: the readers' JSONL output (what is visible on the chart: asset, exchange,
timeframe, scale, price-axis range, last price, drawn objects, readable levels, notes).
Transcript columns say what Tim said at that moment; chart columns say what a reader could see.
"""
import csv, glob, json, sys

inputs, reads = {}, {}
for p in glob.glob(sys.argv[1]):
    for l in open(p, encoding="utf-8"):
        if l.strip():
            r = json.loads(l)
            inputs[r["file"]] = r
for p in glob.glob(sys.argv[2]):
    for l in open(p, encoding="utf-8"):
        if l.strip():
            r = json.loads(l)
            reads[r["file"]] = r


def j(v):
    if v is None:
        return ""
    if isinstance(v, (list, dict)):
        return json.dumps(v, ensure_ascii=False)
    return str(v)


cols = ["file", "video", "date", "t_seconds", "at", "url", "chart_visible", "asset", "exchange", "timeframe",
        "scale", "price_axis_range", "last_price", "levels_readable", "drawn_objects", "matches_transcript",
        "notes", "said_asset", "said_timeframe", "said_levels", "said_what", "said_quote"]
rows = []
for f, i in inputs.items():
    r = reads.get(f, {})
    t = int(i["t"])
    rows.append(dict(file=f, video=i["video"], date=i["date"], t_seconds=t, at="%d:%02d" % (t // 60, t % 60),
                     url="https://www.youtube.com/watch?v=%s&t=%ds" % (i["video"], t),
                     chart_visible=j(r.get("chart_visible")), asset=j(r.get("asset")), exchange=j(r.get("exchange")),
                     timeframe=j(r.get("timeframe")), scale=j(r.get("scale")),
                     price_axis_range=j(r.get("price_axis_range")), last_price=j(r.get("last_price")),
                     levels_readable=j(r.get("levels_readable")), drawn_objects=j(r.get("drawn_objects")),
                     matches_transcript=j(r.get("matches_transcript")), notes=j(r.get("notes")) or "not read",
                     said_asset=j(i.get("asset_hint")), said_timeframe=j(i.get("timeframe_hint")),
                     said_levels=j(i.get("levels_said")), said_what=j(i.get("what")), said_quote=j(i.get("quote"))))
rows.sort(key=lambda r: (r["date"], r["video"], r["t_seconds"]))
with open(sys.argv[3], "w", newline="", encoding="utf-8") as f:
    w = csv.DictWriter(f, fieldnames=cols)
    w.writeheader()
    w.writerows(rows)
print(len(rows), "rows;", sum(1 for r in rows if r["notes"] != "not read"), "read;",
      sum(1 for r in rows if r["chart_visible"] == "True"), "chart visible")
