"""Turn a YouTube subtitle track (or a Whisper JSON) into the two corpus files.

Usage:
    python3 -I vtt_convert.py IN.vtt|IN.json OUT_BASENAME

Writes OUT_BASENAME.txt (plain prose with a [mm:ss] marker about every 30 s; minutes do not wrap,
so [93:10] is 93 min 10 s) and OUT_BASENAME.vtt (a compact timed track).

YouTube's ASR track repeats every line as it scrolls and carries a timing tag on every word, which
makes it about ten times the size of the words.  The compact track keeps one cue per new line of
speech, with the time that line started; the per-word tags and the rolling repeats are dropped.
Nothing is reworded.  Manual (uploader) tracks are compacted the same way, which for them only
removes styling.  The txt is built from exactly the same cue list, so the two always agree.
"""
import json
import re
import sys

MARK_EVERY = 30
TS = re.compile(r"^(?:(\d+):)?(\d\d):(\d\d)\.(\d+) --> (?:(\d+):)?(\d\d):(\d\d)\.(\d+)")
TAG = re.compile(r"<[^>]+>")


def secs(h, m, s, ms):
    return int(h or 0) * 3600 + int(m) * 60 + int(s) + int(ms) / 1000.0


def cues_from_vtt(src):
    cues, prev = [], ""
    cur = 0.0
    with open(src, encoding="utf-8", errors="replace") as f:
        for line in f:
            line = line.rstrip("\n")
            m = TS.match(line)
            if m:
                cur = secs(*m.group(1, 2, 3, 4))
                continue
            if not line.strip() or line.startswith(("WEBVTT", "Kind:", "Language:", "NOTE")) or line.strip().isdigit():
                continue
            text = TAG.sub("", line)
            for a, b in (("&nbsp;", " "), ("&amp;", "&"), ("&gt;", ">"), ("&lt;", "<"), ("&#39;", "'"), ("&quot;", '"')):
                text = text.replace(a, b)
            text = " ".join(text.split())
            if not text or text == prev:
                continue
            if cues and text in cues[-1][1]:
                continue
            prev = text
            cues.append([cur, text])
    return cues


def cues_from_whisper(src):
    with open(src, encoding="utf-8") as f:
        segs = json.load(f)["segments"]
    return [[float(s["start"]), " ".join(s["text"].split())] for s in segs if s["text"].strip()]


def stamp(t):
    h = int(t // 3600)
    m = int(t % 3600 // 60)
    s = t % 60
    return "%02d:%02d:%06.3f" % (h, m, s)


def group(cues, span=10.0):
    """Merge consecutive lines into cues of at most `span` seconds (the timed track stays exact to
    the start of each group; it only loses the start time of lines inside a group)."""
    out = []
    for t, text in cues:
        if out and t - out[-1][0] < span:
            out[-1][1] += " " + text
        else:
            out.append([t, text])
    return out


def write(cues, base):
    vtt = ["WEBVTT", ""]
    grouped = group(cues)
    for i, (t, text) in enumerate(grouped):
        end = grouped[i + 1][0] if i + 1 < len(grouped) else t + 4
        if end <= t:
            end = t + 0.5
        vtt += ["%s --> %s" % (stamp(t), stamp(end)), text, ""]
    with open(base + ".vtt", "w", encoding="utf-8") as g:
        g.write("\n".join(vtt))
    out, last = [], -999
    for t, text in cues:
        ti = int(t)
        if ti - last >= MARK_EVERY:
            out.append("\n[%02d:%02d] %s" % (ti // 60, ti % 60, text))
            last = ti
        else:
            out.append(" " + text)
    txt = "".join(out).strip() + "\n"
    with open(base + ".txt", "w", encoding="utf-8") as g:
        g.write(txt)
    return txt


if __name__ == "__main__":
    src, base = sys.argv[1], sys.argv[2]
    cues = cues_from_whisper(src) if src.endswith(".json") else cues_from_vtt(src)
    txt = write(cues, base)
    print(len(txt.split()), "words")
