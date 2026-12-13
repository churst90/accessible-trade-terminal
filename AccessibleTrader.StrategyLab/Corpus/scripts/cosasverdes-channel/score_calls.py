"""Score Cosasverdes' normalised calls against daily prices, per calls/cosasverdes-calls-SCORING-RULE.md.

Usage:
    python3 -I score_calls.py CALLS.json LAB_DATA_DIR CANDLES_DIR OUT.csv SUMMARY.json

CALLS.json: list of merged records (extracted call + normalised fields), each with at least
call_id, video, date, ts, asset, quote, kind, direction, targets, range, legs, invalidation,
invalidation_event, window_end, condition, condition_objective, path_group, path_rank, path_prob,
favourite, unscorable_reason.
LAB_DATA_DIR is read only.  Nothing here touches the network.
"""
import csv, datetime as dt, json, math, os, sys
import numpy as np

LAB = {"BTC", "ETH", "ADA", "XRP", "SOL", "DOGE", "LTC", "BCH"}
TOL = 0.005


def D(s):
    return dt.date.fromisoformat(s)


class Series:
    def __init__(self, rows, source):
        rows = sorted(rows)
        self.dates = [r[0] for r in rows]
        self.o = np.array([r[1] for r in rows]); self.h = np.array([r[2] for r in rows])
        self.l = np.array([r[3] for r in rows]); self.c = np.array([r[4] for r in rows])
        self.ix = {d: i for i, d in enumerate(self.dates)}
        self.source = source

    def at_or_before(self, d):
        # index of the last bar on or before date d
        lo, hi = 0, len(self.dates) - 1
        if d < self.dates[0]:
            return None
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if self.dates[mid] <= d:
                lo = mid
            else:
                hi = mid - 1
        return lo


def load_all(asset, lab, candles, cache={}):
    if asset in cache:
        return cache[asset]
    out = []
    if asset in LAB:
        p = os.path.join(lab, "bitstamp_%s_USDT_1d.json" % asset)
        js = json.load(open(p))
        rows = [(D(b["Date"][:10]), b["Open"], b["High"], b["Low"], b["Close"]) for b in js["Bars"]]
        out.append(Series(rows, os.path.basename(p)))
    else:
        for src in ("binance", "kucoin"):
            p = os.path.join(candles, "%s_%s_USDT_1d.json" % (src, asset))
            if os.path.exists(p):
                js = json.load(open(p))
                rows = [(D(b[0]), b[1], b[2], b[3], b[4]) for b in js["bars"]]
                if rows:
                    out.append(Series(rows, os.path.basename(p)))
    cache[asset] = out
    return out


def load(asset, lab, candles, made=None):
    """The first source (Bitstamp, then Binance, then KuCoin) whose history covers `made`."""
    ss = load_all(asset, lab, candles)
    if not ss:
        return None
    if made is not None:
        for s in ss:
            if s.dates[0] < made:
                return s
    return ss[0]


def first_true(mask):
    i = int(np.argmax(mask)) if len(mask) else 0
    return i if len(mask) and mask[i] else None


def target_outcome(S, a, b, up, T, inv, inv_event):
    """bars a..b inclusive. Returns (hit, day_index or None)."""
    if a > b:
        return None, None
    h, l, c = S.h[a:b + 1], S.l[a:b + 1], S.c[a:b + 1]
    hit = first_true(h >= (1 - TOL) * T) if up else first_true(l <= (1 + TOL) * T)
    bad = None
    if inv is not None:
        if inv_event == "touch":
            bad = first_true(l <= inv) if up else first_true(h >= inv)
        else:
            bad = first_true(c < inv) if up else first_true(c > inv)
    if hit is None:
        return False, bad
    if bad is not None and bad <= hit:
        return False, bad
    return True, hit


def base_rate_target(S, up, dist, invdist, inv_event, L, start_from):
    n = len(S.dates)
    s0 = S.at_or_before(start_from) or 0
    hits = tot = 0
    for s in range(s0, n - L - 1):
        ref = S.c[s]
        T = ref * (1 + dist) if up else ref * (1 - dist)
        inv = None if invdist is None else (ref * (1 - invdist) if up else ref * (1 + invdist))
        ok, _ = target_outcome(S, s + 1, s + L, up, T, inv, inv_event)
        hits += bool(ok); tot += 1
    return hits / tot if tot else None


def base_rate_direction(S, up, L, start_from):
    s0 = S.at_or_before(start_from) or 0
    n = len(S.dates)
    if n - L - 1 <= s0:
        return None
    ref = S.c[s0:n - L - 1]; end = S.c[s0 + L:n - 1]
    return float(np.mean(end > ref)) if up else float(np.mean(end < ref))


def poisson_binomial_tail(ps, k):
    dp = np.zeros(len(ps) + 1); dp[0] = 1.0
    for p in ps:
        dp[1:] = dp[1:] * (1 - p) + dp[:-1] * p
        dp[0] *= (1 - p)
    return float(dp[k:].sum())


def score(call, lab, candles):
    out = dict(outcome="UNRESOLVED", reason=None, price_source=None, ref_close=None, scored_target=None,
               hit_date=None, base_rate=None, window_days=None)
    if call.get("kind") == "unscorable" or call.get("unscorable_reason"):
        out["reason"] = call.get("unscorable_reason") or "unscorable"
        return out
    if call.get("quote") != "USD":
        out["reason"] = "pair or non-USD quote"
        return out
    S = load(call["asset"], lab, candles, D(call["date"]))
    if S is None:
        out["reason"] = "no price data for " + str(call["asset"])
        return out
    out["price_source"] = S.source
    made = D(call["date"])
    try:
        end = D(call["window_end"])
    except Exception:
        out["reason"] = "bad window_end"; return out
    L = (end - made).days
    if L <= 0:
        out["reason"] = "window ends on or before the upload date"; return out
    out["window_days"] = L
    i0 = S.at_or_before(made)
    if i0 is None:
        out["reason"] = "no price on the upload date"; return out
    ref_i = i0
    # condition
    cond = call.get("condition")
    if cond:
        if not call.get("condition_objective"):
            out["reason"] = "condition not objective"; return out
        lvl = cond.get("level")
        if not isinstance(lvl, (int, float)) or cond.get("side") not in ("above", "below"):
            out["reason"] = "condition has no level"; return out
        # the condition may be on another asset (e.g. "if BTC reaches 33K, KDA goes to 2")
        C = load(cond["asset"], lab, candles, D(call["date"])) if cond.get("asset") and cond["asset"] != call["asset"] else S
        if C is None:
            out["reason"] = "no price data for condition asset " + str(cond.get("asset")); return out
        ci0, cie = C.at_or_before(made), C.at_or_before(end)
        if ci0 is None or cie is None or C.dates[-1] < end:
            out["reason"] = "window ends after last bar"; return out
        a, b = ci0 + 1, cie
        if cond.get("event") == "touch":
            m = C.h[a:b + 1] >= lvl if cond["side"] == "above" else C.l[a:b + 1] <= lvl
        else:
            m = C.c[a:b + 1] > lvl if cond["side"] == "above" else C.c[a:b + 1] < lvl
        f = first_true(m)
        if f is None:
            out["outcome"] = "NOT TRIGGERED"; return out
        trig = C.dates[a + f]
        ref_i = S.at_or_before(trig)
        out["triggered_on"] = trig.isoformat()
        end = trig + dt.timedelta(days=L)
    if S.dates[-1] < end:
        out["reason"] = "window ends after last bar"; return out
    ie = S.at_or_before(end)
    a, b = ref_i + 1, ie
    ref = float(S.c[ref_i]); out["ref_close"] = ref
    kind = call["kind"]
    up = call.get("direction") == "up"
    if kind == "target":
        tg = [t for t in (call.get("targets") or []) if isinstance(t, (int, float))]
        side = [t for t in tg if (t > ref if up else t < ref)]
        if not side:
            out["reason"] = "every target on the wrong side of price at call time" if tg else "no target"
            return out
        T = min(side) if up else max(side)
        out["scored_target"] = T
        inv = call.get("invalidation")
        if isinstance(inv, (int, float)) and not (inv < ref if up else inv > ref):
            inv = None
            out["reason"] = "invalidation on the wrong side, ignored"
        ok, day = target_outcome(S, a, b, up, T, inv if isinstance(inv, (int, float)) else None,
                                 call.get("invalidation_event") or "close")
        out["outcome"] = "HIT" if ok else "MISS"
        if day is not None:
            out["hit_date"] = S.dates[a + day].isoformat() if ok else None
        dist = abs(T / ref - 1)
        invdist = abs(inv / ref - 1) if isinstance(inv, (int, float)) else None
        out["base_rate"] = base_rate_target(S, up, dist, invdist, call.get("invalidation_event") or "close", L,
                                            dt.date(2019, 1, 1))
    elif kind == "direction":
        if call.get("direction") not in ("up", "down"):
            out["reason"] = "no direction"; return out
        endc = float(S.c[ie])
        out["outcome"] = "HIT" if (endc > ref if up else endc < ref) else "MISS"
        out["base_rate"] = base_rate_direction(S, up, L, dt.date(2019, 1, 1))
    elif kind == "range":
        r = call.get("range")
        if not r or len(r) != 2:
            out["reason"] = "no range"; return out
        # an open side (null, 0 or a huge number) means unbounded on that side
        lo = r[0] if isinstance(r[0], (int, float)) else -math.inf
        hi = r[1] if isinstance(r[1], (int, float)) else math.inf
        if lo > hi:
            lo, hi = hi, lo
        cs = S.c[a:b + 1]
        out["outcome"] = "HIT" if bool(np.all((cs >= lo) & (cs <= hi))) else "MISS"
    elif kind == "two_leg":
        lg = call.get("legs")
        if not lg or len(lg) != 2:
            out["reason"] = "no legs"; return out
        A, B = lg
        upA = A > ref
        okA, dA = target_outcome(S, a, b, upA, A, None, "close")
        if not okA:
            out["outcome"] = "MISS"; return out
        okB, dB = target_outcome(S, a + dA + 1, b, B > A, B, None, "close")
        out["outcome"] = "HIT" if okB else "MISS"
    else:
        out["reason"] = "unknown kind"
    return out


def main():
    calls = json.load(open(sys.argv[1]))
    lab, candles, out_csv, summ = sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5]
    rows = []
    for c in calls:
        r = score(c, lab, candles)
        rows.append({**c, **r})
    # path sets that point both ways
    groups = {}
    for r in rows:
        if r.get("path_group"):
            groups.setdefault(r["path_group"], set()).add(r.get("direction"))
    for r in rows:
        g = r.get("path_group")
        r["covers_both_sides"] = bool(g and {"up", "down"} <= groups[g])
        fav = r.get("favourite") and not (isinstance(r.get("path_prob"), (int, float)) and r["path_prob"] < 0.5)
        r["favourite"] = bool(fav)
    # repeats collapse (Addendum A.3)
    seen = []
    for r in sorted(rows, key=lambda x: (x["date"], x["call_id"])):
        r["repeat_of"] = None
        if r["outcome"] in ("HIT", "MISS") and r["kind"] == "target" and r.get("scored_target"):
            for s in seen:
                if (s["asset"] == r["asset"] and s["direction"] == r["direction"] and
                        abs(s["scored_target"] / r["scored_target"] - 1) <= 0.02 and
                        0 <= (D(r["date"]) - D(s["date"])).days <= 30):
                    r["repeat_of"] = s["call_id"]; break
            if not r["repeat_of"]:
                seen.append(r)
    cols = ["call_id", "video", "date", "ts", "asset", "quote", "kind", "direction", "targets", "scored_target",
            "invalidation", "invalidation_event", "window_end", "window_basis", "window_days", "condition",
            "condition_objective", "path_group", "path_rank", "path_prob", "favourite", "covers_both_sides",
            "outcome", "reason", "ref_close", "triggered_on", "hit_date", "base_rate", "price_source", "repeat_of",
            "unscorable_reason", "note", "timeframe", "confidence_words", "quote_text"]
    with open(out_csv, "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="ignore")
        w.writeheader()
        for r in sorted(rows, key=lambda x: (x["date"], x["call_id"])):
            r2 = dict(r)
            r2["quote_text"] = r.get("quote_said") or ""
            for k in ("targets", "condition"):
                r2[k] = json.dumps(r.get(k)) if r.get(k) not in (None, []) else ""
            if isinstance(r2.get("base_rate"), float):
                r2["base_rate"] = round(r2["base_rate"], 4)
            w.writerow(r2)

    def tally(sel):
        sc = [r for r in sel if r["outcome"] in ("HIT", "MISS")]
        hits = sum(r["outcome"] == "HIT" for r in sc)
        ps = [r["base_rate"] for r in sc if isinstance(r.get("base_rate"), float)]
        hits_b = sum(r["outcome"] == "HIT" for r in sc if isinstance(r.get("base_rate"), float))
        return dict(n=len(sel), scored=len(sc), hit=hits, miss=len(sc) - hits,
                    not_triggered=sum(r["outcome"] == "NOT TRIGGERED" for r in sel),
                    unresolved=sum(r["outcome"] == "UNRESOLVED" for r in sel),
                    hit_rate=round(hits / len(sc), 4) if sc else None,
                    with_base=len(ps), expected_hits=round(sum(ps), 2),
                    hits_with_base=hits_b,
                    p_at_least=round(poisson_binomial_tail(ps, hits_b), 5) if ps else None,
                    p_at_most=round(1 - poisson_binomial_tail(ps, hits_b + 1), 5) if ps else None)
    S = {}
    tgt = [r for r in rows if r["kind"] == "target"]
    S["all_rows"] = tally(rows)
    S["target_calls"] = tally(tgt)
    S["target_calls_favourite"] = tally([r for r in tgt if r["favourite"]])
    S["target_calls_no_repeats"] = tally([r for r in tgt if not r.get("repeat_of")])
    S["target_btc"] = tally([r for r in tgt if r["asset"] == "BTC"])
    S["target_alts"] = tally([r for r in tgt if r["asset"] != "BTC"])
    S["direction_calls"] = tally([r for r in rows if r["kind"] == "direction"])
    S["range_calls"] = tally([r for r in rows if r["kind"] == "range"])
    S["two_leg_calls"] = tally([r for r in rows if r["kind"] == "two_leg"])
    S["by_year_target"] = {y: tally([r for r in tgt if r["date"][:4] == y]) for y in sorted({r["date"][:4] for r in tgt})}
    S["path_sets_covering_both_sides"] = len({r["path_group"] for r in rows if r["covers_both_sides"]})
    S["path_sets"] = len({r["path_group"] for r in rows if r.get("path_group")})
    from collections import Counter
    S["unresolved_reasons"] = Counter(r["reason"] for r in rows if r["outcome"] == "UNRESOLVED").most_common(25)
    json.dump(S, open(summ, "w"), indent=1)
    print(json.dumps({k: v for k, v in S.items() if k != "by_year_target"}, indent=1))


if __name__ == "__main__":
    main()
