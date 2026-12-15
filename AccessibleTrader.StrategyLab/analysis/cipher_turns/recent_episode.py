"""Every big Cipher B dot and every Cipher A marker on the 1h and 30m charts since 2026-12-06 (the 51k top)."""
import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from common import *
for f in ['bitstamp_BTC_USDT_1h','mexc_BTC_USDT_30m']:
    d=load(f)['2026-12-06':]
    print('=====',f, ' max high', d['high'].idxmax(), round(d['high'].max()), ' min low', d['low'].idxmin(), round(d['low'].min()))
    for t,r in d.iterrows():
        ks=[k for k in EV if r[k] and 'small' not in k]
        if ks: print(t, f"{r['close']:8.0f} wt {r['wt']:6.1f} mf {r['mf']:6.1f} |", ', '.join(ks))
