"""Whisper transcripts for public videos that have no YouTube captions.

Usage:
    python3 -I whisper_fallback.py IDS.txt DL_ROOT AUDIO_ROOT LOG.jsonl --yt-dlp-python PY
        [--whisper ~/voice/venv/bin/whisper] [--model large-v3-turbo]

For each id: the audio stream only (lowest-bitrate m4a) goes into a NEW directory
AUDIO_ROOT/<id>_audio/, openai-whisper writes audio.json + audio.vtt into DL_ROOT/<id>/, and the
audio directory is deleted straight after, whatever happened.  Waits for the GPU to be free
(another job's whisper) before transcribing.  10-20 s between downloads, 15-minute back-off on
HTTP 429 / bot check.  Resumable from LOG.  Nothing is executed from a download directory.
"""
import argparse, glob, json, os, random, shutil, subprocess, time


def gpu_busy():
    try:
        r = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                           capture_output=True, text=True, timeout=30)
        return int(r.stdout.split()[0]) > 1500
    except Exception:
        return False


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ids"); ap.add_argument("dl"); ap.add_argument("audio"); ap.add_argument("log")
    ap.add_argument("--yt-dlp-python", required=True)
    ap.add_argument("--whisper", default=os.path.expanduser("~/voice/venv/bin/whisper"))
    ap.add_argument("--model", default="large-v3-turbo")
    a = ap.parse_args()
    done = set()
    if os.path.exists(a.log):
        done = {json.loads(l)["id"] for l in open(a.log) if l.strip() and json.loads(l)["status"] == "obtained"}
    for vid in open(a.ids).read().split():
        if vid in done:
            continue
        ad = os.path.join(a.audio, vid + "_audio")
        os.makedirs(ad, exist_ok=True)
        out = os.path.join(a.dl, vid)
        os.makedirs(out, exist_ok=True)
        rec = dict(id=vid, retrieved=time.strftime("%Y-%m-%d"))
        try:
            time.sleep(random.uniform(10, 20))
            # googlevideo refuses some format/client pairs with a 403; try other audio-only formats
            for fmt in ("worstaudio[ext=m4a]/worstaudio", "140", "251/250/249"):
                r = subprocess.run([a.yt_dlp_python, "-I", "-m", "yt_dlp", "--js-runtimes", "node", "--no-playlist",
                                    "--sleep-requests", "1", "-f", fmt,
                                    "-o", os.path.join(ad, "audio.%(ext)s"), "https://www.youtube.com/watch?v=" + vid],
                                   capture_output=True, text=True, timeout=7200)
                files = [p for p in glob.glob(os.path.join(ad, "audio.*")) if not p.endswith(".part")]
                if files or "403" not in (r.stdout + r.stderr):
                    break
                for p in glob.glob(os.path.join(ad, "*")):
                    os.remove(p)
                time.sleep(random.uniform(10, 20))
            if not files:
                o = (r.stdout + r.stderr).lower()
                rec.update(status="not obtained", reason="audio download failed", detail=o[-300:])
                if "429" in o or ("confirm you" in o and "bot" in o):
                    time.sleep(900)
            else:
                while gpu_busy():
                    time.sleep(60)
                w = subprocess.run([a.whisper, files[0], "--model", a.model, "--language", "en",
                                    "--output_format", "all", "--output_dir", out, "--verbose", "False"],
                                   capture_output=True, text=True, timeout=6 * 3600)
                for ext in ("srt", "tsv", "txt"):
                    p = os.path.join(out, "audio." + ext)
                    if os.path.exists(p):
                        os.remove(p)
                if os.path.exists(os.path.join(out, "audio.json")):
                    rec.update(status="obtained", method="Whisper " + a.model)
                else:
                    rec.update(status="not obtained", reason="whisper failed", detail=(w.stderr or "")[-300:])
        finally:
            shutil.rmtree(ad, ignore_errors=True)
        with open(a.log, "a") as f:
            f.write(json.dumps(rec) + "\n")
        print(rec["status"], vid, rec.get("reason", ""), flush=True)


if __name__ == "__main__":
    main()
