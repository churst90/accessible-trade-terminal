"""Cody's top-down Cipher method, as pre-registered in docs/CIPHER_TOPDOWN_PREREG.md (commit 76197849).

Usage: CIPHER_DUMP_DIR=<.../fresh-2026-12-15/topdown/dump> topdown.py [--counts]

--counts prints the trade counts of the eight primary tests and stops before any outcome.
Higher-timeframe values come from the last bar that had CLOSED by the 1h bar's close (merge_asof on
close time), so nothing here can see a weekly, daily or 4h bar still in progress.
"""
import sys
import numpy as np, pandas as pd
from common import S

H = 72
OOS_END = pd.Timestamp('2024-08-31 23:00')
INS_START = pd.Timestamp('2024-09-03')
SEED = 20261215
LEN = {'1w': pd.Timedelta(days=7), '1d': pd.Timedelta(days=1), '4h': pd.Timedelta(hours=4), '1h': pd.Timedelta(hours=1)}


def raw(asset, tf):
    d = pd.read_csv(f'{S}{asset}_USDT_{tf}.csv', parse_dates=['time'])
    d['mf'] = d['B.Money Flow Wave']; d['wt'] = d['B.Wave Trend']; d['sig'] = d['B.Wave Trend 2']
    d['ema10'] = d['close'].ewm(span=10, adjust=False).mean()
    on = lambda c: d[c].notna() & d[c].shift(1).isna()
    d['big_red'] = on('B.Overbought Cross Down'); d['big_green'] = on('B.Oversold Crossover')
    d['small_red'] = on('B.WaveTrend Cross Bear'); d['small_green'] = on('B.WaveTrend Cross Bull')
    d['blood'] = on('A.Blood Diamond')
    d['closed_at'] = d['time'] + LEN[tf]
    return d


def htf(base, d, tf, cols):
    """Attach the last CLOSED value of each column of timeframe tf to every row of base."""
    h = d[['closed_at'] + cols].rename(columns={c: f'{tf}_{c}' for c in cols}).sort_values('closed_at')
    return pd.merge_asof(base.sort_values('closed_at'), h, on='closed_at', direction='backward',
                         allow_exact_matches=True)


def frame(asset, tf='1h'):
    b = raw(asset, tf)
    w = raw(asset, '1w'); w['n_weeks'] = np.arange(1, len(w) + 1)
    dd = raw(asset, '1d'); dd['mf_prev'] = dd['mf'].shift(1)
    b = htf(b, w, '1w', ['mf', 'n_weeks'])
    b = htf(b, dd, '1d', ['mf', 'mf_prev', 'close', 'ema10'])
    if tf == '1h':
        f4 = raw(asset, '4h'); b = htf(b, f4, '4h', ['mf', 'wt', 'sig'])
    b = b.sort_values('time').reset_index(drop=True)
    b['ret'] = b['close'].shift(-H) / b['open'].shift(-1) - 1
    b['ret24'] = b['close'].shift(-24) / b['open'].shift(-1) - 1
    b['mf_up48'] = (b['mf'] > 0).rolling(48).max().shift(1) == 1
    b['mf_dn48'] = (b['mf'] < 0).rolling(48).max().shift(1) == 1
    return b


def rules(b):
    need = ['1w_mf', '1d_mf', '1d_mf_prev', '1d_close', '1d_ema10', '4h_wt', '4h_sig', 'mf', 'wt', 'ret']
    ok = b[need].notna().all(axis=1) & (b['1w_n_weeks'] >= 60) & b['mf'].shift(1).notna() & b['mf'].shift(48).notna()
    mfdn = b['mf'] < b['mf'].shift(1)
    r = {}
    r['S.W'] = b['1w_mf'] < 0
    r['S.D'] = (b['1d_mf'] < 0) & (b['1d_mf'] < b['1d_mf_prev'])
    r['S.C'] = (b['4h_wt'] < b['4h_sig']) & (b['4h_wt'] > -60)
    r['S.Z'] = b['1d_close'] < b['1d_ema10']
    r['S.F'] = b['mf_up48'] & mfdn
    r['S.T'] = b['big_red'] | (b['blood'] & (b['mf'] <= 0))
    r['L.W'] = b['1w_mf'] > 0
    r['L.D'] = (b['1d_mf'] > 0) & (b['1d_mf'] > b['1d_mf_prev'])
    r['L.C'] = (b['4h_wt'] > b['4h_sig']) & (b['4h_wt'] < 60)
    r['L.Z'] = b['1d_close'] > b['1d_ema10']
    r['L.F'] = b['mf_dn48'] & (b['mf'] > b['mf'].shift(1))
    r['L.T'] = b['big_green']
    r['K.env'] = (b['4h_mf'] < 0) & (b['1d_mf'] < 0)
    return ok, {k: v.fillna(False).astype(bool) for k, v in r.items()}


def setup(r, side, drop=(), trig=None):
    env = np.ones(len(r['S.W']), bool); sig = env.copy()
    for f in 'WDCZ':
        if f not in drop: env &= r[f'{side}.{f}'].values
    sig = env.copy()
    if 'F' not in drop: sig &= r[f'{side}.F'].values
    sig &= (r[f'{side}.T'].values if trig is None else trig)
    return sig, env


def space(idx, h=H):
    out, last = [], -10**9
    for i in idx:
        if i - last >= h: out.append(i); last = i
    return np.array(out, int)


def draw_means(pool, n, ret, draws, rng, h=H):
    if n == 0 or len(pool) == 0: return np.array([])
    N = ret.shape[0]; means = np.empty(draws)
    for k in range(draws):
        blocked = np.zeros(N, bool); got = []
        for i in rng.permutation(pool):
            if blocked[i]: continue
            got.append(i); blocked[max(0, i - h + 1):i + h] = True
            if len(got) == n: break
        means[k] = ret[got].mean()
    return means


def test(name, sig, pool_mask, ret, sign, draws, h=H):
    idx = space(np.flatnonzero(sig), h)
    pool = np.flatnonzero(pool_mask)
    x = sign * ret[idx]
    rng = np.random.default_rng(SEED)
    m = draw_means(pool, len(idx), sign * ret, draws, rng, h)
    p = (np.sum(m >= x.mean()) + 1) / (len(m) + 1) if len(x) and len(m) else np.nan
    return dict(test=name, n=len(x), mean=x.mean() if len(x) else np.nan, median=np.median(x) if len(x) else np.nan,
                win=(x > 0).mean() if len(x) else np.nan, net=x.mean() - 0.001 if len(x) else np.nan,
                ctrl=m.mean() if len(m) else np.nan, p=p)


def window(b, sample):
    t = b['time']; endok = (t + pd.Timedelta(hours=H)) <= OOS_END + pd.Timedelta(hours=1)
    if sample == 'oos': return (t <= OOS_END) & endok
    if sample == 'ins': return t >= INS_START
    return pd.Series(True, index=b.index)


def holm(ps):
    order = np.argsort(ps); m = len(ps); adj = np.empty(m); run = 0
    for k, j in enumerate(order):
        run = max(run, min(1, (m - k) * ps[j])); adj[j] = run
    return adj


def main():
    counts_only = '--counts' in sys.argv
    btc = frame('BTC'); eth = frame('ETH')
    eth4 = raw('ETH', '4h'); eth4['ret'] = eth4['close'].shift(-H) / eth4['open'].shift(-1) - 1
    rows = []
    for asset, b, sample in (('BTC', btc, 'oos'), ('ETH', eth, 'all')):
        ok, r = rules(b); win = window(b, sample).values & ok.values; ret = b['ret'].values
        sS, eS = setup(r, 'S'); sL, eL = setup(r, 'L')
        sK = r['K.env'].values & b['big_red'].values
        rows += [(f'S {asset}', sS & win, eS & win, ret, -1), (f'L {asset}', sL & win, eL & win, ret, 1),
                 (f'K {asset}', sK & win, r['K.env'].values & win, ret, -1)]
    okb = btc['wt'].notna() & btc['ret'].notna(); wb = window(btc, 'oos').values & okb.values
    rows.append(('P BTC 1h', btc['small_red'].values & (btc['wt'].values < 0) & wb, wb, btc['ret'].values, -1))
    oke = (eth4['wt'].notna() & eth4['ret'].notna()).values
    rows.append(('P ETH 4h', eth4['small_red'].values & (eth4['wt'].values < 0) & oke, oke, eth4['ret'].values, -1))
    order = ['S BTC', 'S ETH', 'L BTC', 'L ETH', 'K BTC', 'K ETH', 'P BTC 1h', 'P ETH 4h']
    rows = sorted(rows, key=lambda x: order.index(x[0]))
    print('Primary tests, trade counts (one at a time, 72-bar spacing):')
    for k, (name, sig, pool, ret, sign) in enumerate(rows, 1):
        print(f'  P{k} {name:10s} trades={len(space(np.flatnonzero(sig)))}  control pool={pool.sum()}')
    if counts_only: return
    res = [test(f'P{k} {name}', sig, pool, ret, sign, 5000) for k, (name, sig, pool, ret, sign) in enumerate(rows, 1)]
    df = pd.DataFrame(res)
    df['holm'] = holm(df['p'].fillna(1).values)
    df.loc[df['n'] < 20, 'holm'] = np.nan
    pd.set_option('display.width', 200)
    print('\nPRIMARY (signed 72-bar return; positive = the trade won; ctrl = mean of 5000 same-environment draws)')
    print(df.to_string(index=False, float_format=lambda v: f'{v:.4f}'))

    print('\nSECONDARY (reported, not counted; 1000 draws each)')
    sec = []
    for asset, b, sample in (('BTC', btc, 'oos'), ('ETH', eth, 'all'), ('BTC-insample', btc, 'ins')):
        ok, r = rules(b); win = window(b, sample).values & ok.values; ret = b['ret'].values
        for side, sign in (('S', -1), ('L', 1)):
            sig, env = setup(r, side)
            sec.append(test(f'{side} {asset} vs ALL bars', sig & win, win, ret, sign, 1000))
            if asset == 'BTC-insample': sec.append(test(f'{side} {asset}', sig & win, env & win, ret, sign, 1000)); continue
            for f in 'WDCZF':
                s2, e2 = setup(r, side, drop=(f,))
                sec.append(test(f'{side} {asset} drop {f}', s2 & win, e2 & win, ret, sign, 1000))
            sec.append(test(f'{side} {asset} 24h', sig & win, env & win, b['ret24'].values, sign, 1000, h=24))
        if asset != 'BTC-insample':
            for tn, tr in (('big red only', b['big_red'].values), ('blood only', (b['blood'] & (b['mf'] <= 0)).values)):
                s2, e2 = setup(r, 'S', trig=tr)
                sec.append(test(f'S {asset} {tn}', s2 & win, e2 & win, ret, -1, 1000))
        else:
            sK = r['K.env'].values & b['big_red'].values
            sec.append(test('K BTC-insample', sK & win, r['K.env'].values & win, ret, -1, 1000))
    for name, b, wmask in (('BTC 1h', btc, wb), ('ETH 4h', eth4, oke)):
        state = (b['wt'] < 0).values & (b['wt'] < b['B.Wave Trend 2']).values & wmask
        sec.append(test(f'P {name} vs wave<0 & falling', b['small_red'].values & (b['wt'].values < 0) & wmask, state, b['ret'].values, -1, 1000))
        sec.append(test(f'P-mirror {name} small green above 0', b['small_green'].values & (b['wt'].values > 0) & wmask, wmask, b['ret'].values, 1, 1000))
    print(pd.DataFrame(sec).to_string(index=False, float_format=lambda v: f'{v:.4f}'))


if __name__ == '__main__':
    main()
