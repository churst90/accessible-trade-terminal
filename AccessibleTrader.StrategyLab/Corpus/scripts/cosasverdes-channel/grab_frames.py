"""Grab one or two still frames around chart moments, downloading only a short low-resolution
section of each video and deleting it straight after.

Usage:
    python3 -I grab_frames.py MOMENTS.json FRAMES_DIR WORK_DIR LOG.jsonl --yt-dlp-python PY

MOMENTS.json: [{"video", "date", "t" (seconds), ...}, ...]
For each moment a NEW directory WORK_DIR/<video>_<t>/ receives a 30-second section (video only,
height <= 480) via yt-dlp --download-sections; frames are taken 6 s and 24 s in, scaled to at most
854 px wide (480p) and saved as JPEG (quality lowered until <= 150 KB) to
FRAMES_DIR/<date>_<video>_<mmss>.jpg.  The second frame is kept only if it differs visibly from
the first (mean absolute grey-level difference > 6 on a 64x36 thumbnail).  The section directory is
deleted whatever happens.  Polite: 10-20 s between moments, 15-minute back-off on HTTP 429 or a
bot check, stop after three in a row.  Resumable from LOG.  Nothing is executed from WORK_DIR.
"""
import argparse, glob, io, json, os, random, shutil, subprocess, time
from PIL import Image, ImageChops, ImageStat


def mmss(t):
    return "%02d%02d" % (t // 60, t % 60) if t < 6000 else "%03d%02d" % (t // 60, t % 60)


def save_jpeg(img, path, limit=150_000):
    img = img.convert("RGB")
    if img.width > 854:
        img = img.resize((854, round(img.height * 854 / img.width)), Image.LANCZOS)
    for q in (82, 75, 68, 60, 52, 45):
        buf = io.BytesIO()
        img.save(buf, "JPEG", quality=q, optimize=True)
        if buf.tell() <= limit:
            break
    with open(path, "wb") as f:
        f.write(buf.getvalue())
    return buf.tell()


def differs(a, b):
    ta = a.convert("L").resize((64, 36))
    tb = b.convert("L").resize((64, 36))
    return ImageStat.Stat(ImageChops.difference(ta, tb)).mean[0] > 6


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("moments"); ap.add_argument("frames"); ap.add_argument("work"); ap.add_argument("log")
    ap.add_argument("--yt-dlp-python", required=True)
    a = ap.parse_args()
    os.makedirs(a.frames, exist_ok=True); os.makedirs(a.work, exist_ok=True)
    done = set()
    if os.path.exists(a.log):
        for l in open(a.log):
            if l.strip():
                r = json.loads(l)
                if r["status"] in ("ok", "unavailable"):
                    done.add((r["video"], r["t"]))
    refusals = 0
    first = True
    for m in json.load(open(a.moments)):
        key = (m["video"], m["t"])
        if key in done:
            continue
        if not first:
            time.sleep(random.uniform(10, 20))
        first = False
        d = os.path.join(a.work, "%s_%d" % key)
        os.makedirs(d, exist_ok=True)
        rec = dict(video=m["video"], t=m["t"], date=m["date"])
        try:
            start, end = max(0, m["t"]), m["t"] + 30
            # One alternative format after a 403 (googlevideo refuses some format/client pairs).
            for fmt in ("bv*[height<=480]", "bv*[height<=480][protocol*=m3u8]/18"):
                cmd = [a.yt_dlp_python, "-I", "-m", "yt_dlp", "--js-runtimes", "node", "--no-playlist",
                       "--sleep-requests", "1", "-f", fmt, "--download-sections",
                       "*%d-%d" % (start, end), "-o", os.path.join(d, "sec.%(ext)s"),
                       "https://www.youtube.com/watch?v=" + m["video"]]
                r = subprocess.run(cmd, capture_output=True, text=True, timeout=600)
                out = (r.stdout + r.stderr).lower()
                vids = [p for p in glob.glob(os.path.join(d, "sec.*")) if not p.endswith(".part")]
                if vids or "403" not in out:
                    break
                for p in glob.glob(os.path.join(d, "*")):
                    os.remove(p)
                time.sleep(random.uniform(5, 10))
            if not vids:
                if "429" in out or ("confirm you" in out and "bot" in out):
                    rec.update(status="refused", detail=out[-300:])
                    refusals += 1
                elif "unavailable" in out or "private" in out or "members" in out:
                    rec.update(status="unavailable", detail=out[-300:])
                else:
                    rec.update(status="error", detail=out[-300:])
            else:
                refusals = 0
                imgs = []
                for off in (6, 24):
                    png = os.path.join(d, "f%d.png" % off)
                    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(off), "-i", vids[0],
                                    "-frames:v", "1", png], capture_output=True, timeout=120)
                    if os.path.exists(png):
                        imgs.append((off, Image.open(png).copy()))
                kept = []
                for i, (off, img) in enumerate(imgs):
                    if i == 1 and kept and not differs(imgs[0][1], img):
                        continue
                    t = m["t"] + off
                    name = "%s_%s_%s.jpg" % (m["date"], m["video"], mmss(t))
                    size = save_jpeg(img, os.path.join(a.frames, name))
                    kept.append(dict(file=name, t=t, bytes=size))
                rec.update(status="ok" if kept else "error", frames=kept)
        except Exception as e:
            rec.update(status="error", detail=str(e)[:300])
        finally:
            shutil.rmtree(d, ignore_errors=True)
        with open(a.log, "a") as f:
            f.write(json.dumps(rec) + "\n")
        print(rec["status"], m["video"], m["t"], [k["file"] for k in rec.get("frames", [])], flush=True)
        if refusals:
            if refusals >= 3:
                print("three refusals in a row: stopping politely", flush=True)
                return
            time.sleep(900 * refusals)


if __name__ == "__main__":
    main()
