"""Fetch public daily candles for call scoring, for assets the lab's strategy-lab-data lacks.

Usage:
    python3 -I fetch_candles.py OUT_DIR SYMBOL [SYMBOL ...]

For each SYMBOL (e.g. KDA) fetches both Binance spot SYMBOLUSDT (data-api.binance.vision) and
KuCoin spot SYMBOL-USDT (api.kucoin.com) where they exist; the scorer uses the first that covers
the call date (Binance preferred).  Writes OUT_DIR/<source>_<SYMBOL>_USDT_1d.json as
{"source", "symbol", "fetched_utc", "bars": [[date, open, high, low, close, volume], ...]} with
UTC dates.  One request at a time with a 2-4 s pause; no keys, no login.  OUT_DIR must be a new,
dedicated download directory; nothing is ever executed from it.
"""
import json, os, random, sys, time, urllib.request, datetime

UA = {"User-Agent": "Mozilla/5.0 (research; AccessibleTrader StrategyLab corpus scoring)"}


def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def day(ms):
    return datetime.datetime.fromtimestamp(ms / 1000, datetime.timezone.utc).strftime("%Y-%m-%d")


def binance(sym):
    bars, start = [], 1483228800000  # 2017-01-01
    while True:
        url = ("https://data-api.binance.vision/api/v3/klines?symbol=%sUSDT&interval=1d&limit=1000&startTime=%d"
               % (sym, start))
        try:
            rows = get(url)
        except Exception as e:
            if bars:
                break
            return None, str(e)
        if not isinstance(rows, list) or not rows:
            break
        bars += [[day(r[0]), float(r[1]), float(r[2]), float(r[3]), float(r[4]), float(r[5])] for r in rows]
        if len(rows) < 1000:
            break
        start = rows[-1][0] + 86400000
        time.sleep(random.uniform(2, 4))
    return (bars, None) if bars else (None, "no rows")


def kucoin(sym):
    bars, end = [], int(time.time())
    while True:
        startAt = end - 1500 * 86400
        url = ("https://api.kucoin.com/api/v1/market/candles?type=1day&symbol=%s-USDT&startAt=%d&endAt=%d"
               % (sym, startAt, end))
        try:
            js = get(url)
        except Exception as e:
            return (bars, None) if bars else (None, str(e))
        rows = js.get("data") or []
        # an empty recent window does not end the walk: a delisted pair still has older history
        # kucoin row: [time, open, close, high, low, volume, turnover], newest first
        bars += [[day(int(r[0]) * 1000), float(r[1]), float(r[3]), float(r[4]), float(r[2]), float(r[5])] for r in rows]
        if bars and not rows:
            break
        end = startAt
        if startAt < 1483228800:
            break
        time.sleep(random.uniform(2, 4))
    bars = sorted({b[0]: b for b in bars}.values())
    return (bars, None) if bars else (None, "no rows")


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    syms = []
    for arg in sys.argv[2:]:
        syms += open(arg[1:]).read().split() if arg.startswith("@") else [arg]   # @file = symbols file
    for sym in syms:
        for name, fn in (("binance", binance), ("kucoin", kucoin)):
            if os.path.exists(os.path.join(out, "%s_%s_USDT_1d.json" % (name, sym))):
                continue
            bars, err = fn(sym)
            time.sleep(random.uniform(2, 4))
            if bars:
                path = os.path.join(out, "%s_%s_USDT_1d.json" % (name, sym))
                json.dump({"source": name, "symbol": sym + "/USDT", "fetched_utc": datetime.datetime.utcnow().isoformat() + "Z",
                           "bars": bars}, open(path, "w"))
                print(sym, name, len(bars), bars[0][0], bars[-1][0], flush=True)
                continue
            print(sym, name, "failed:", (err or "")[:120], flush=True)


if __name__ == "__main__":
    main()
