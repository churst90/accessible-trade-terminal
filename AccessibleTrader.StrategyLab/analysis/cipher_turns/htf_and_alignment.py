"""1h dots and blood diamonds split by 4h/daily money flow (last CLOSED higher bar only),
and how Cipher A's markers line up in time with Cipher B's big dots."""
import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from common import *
h1=load('bitstamp_BTC_USDT_1h'); h4=load('bitstamp_BTC_USDT_4h'); d1=load('bitstamp_BTC_USDT_1d')
h1=h1['2024-10-01':]
def htf(src, length, col):
    s=src[col].copy(); s.index=s.index+length    # a higher bar's value is known only once it closes
    return s.reindex(h1.index+pd.Timedelta(hours=1), method='ffill').values
mf4=htf(h4,pd.Timedelta(hours=4),'mf'); mfd=htf(d1,pd.Timedelta(days=1),'mf')
b4=htf(h4,pd.Timedelta(hours=4),'close')<htf(h4,pd.Timedelta(hours=4),'ema200')
bd_=htf(d1,pd.Timedelta(days=1),'close')<htf(d1,pd.Timedelta(days=1),'ema200')
mf1=h1['mf'].values
r24=fwd(h1,24); r72=fwd(h1,72)
def row(name,m,bull):
    ok=m&~np.isnan(r72); k=ok.sum()
    if k==0: print(f"  {name:62s} none"); return
    w24=((r24[ok]>0) if bull else (r24[ok]<0)).mean(); w72=((r72[ok]>0) if bull else (r72[ok]<0)).mean()
    print(f"  {name:62s} n={k:5d}  24h {np.median(r24[ok]):+6.2%} med, {'up' if bull else 'down'} {w24:4.0%} | 72h {np.median(r72[ok]):+6.2%} med, {'up' if bull else 'down'} {w72:4.0%}")
allred=(mf1<0)&(mf4<0)&(mfd<0); allgreen=(mf1>0)&(mf4>0)&(mfd>0)
sd=h1['B big red (sell dot)'].values; bd=h1['B big green (buy dot)'].values; blood=h1['A blood diamond'].values
print("BTC 1h, Oct 2024 to Dec 2026 (Bitstamp). Shorting: 'down' = share of trades where price fell.")
row("every hour", np.ones(len(h1),bool), False)
row("money flow red on 1h, 4h AND daily", allred, False)
row("  ...and price below the 4h and daily EMA200", allred&b4&bd_, False)
row("1h big red dot", sd, False)
row("1h big red dot, money flow red on 4h and daily", sd&(mf4<0)&(mfd<0), False)
row("1h big red dot, all three money flows red", sd&allred, False)
row("1h blood diamond", blood, False)
row("1h blood diamond, all three money flows red", blood&allred, False)
row("1h blood diamond, money flow red 4h+daily, below both EMA200s", blood&(mf4<0)&(mfd<0)&b4&bd_, False)
print("Buying:")
row("every hour", np.ones(len(h1),bool), True)
row("money flow green on 1h, 4h AND daily", allgreen, True)
row("1h big green dot", bd, True)
row("1h big green dot, money flow green on 4h and daily", bd&(mf4>0)&(mfd>0), True)
row("1h big green dot, money flow red on 4h and daily", bd&(mf4<0)&(mfd<0), True)
print("\nHow Cipher A lines up with Cipher B's big dots (all history, each timeframe)")
for f,start in [('bitstamp_BTC_USDT_1d','2014-06-01'),('bitstamp_BTC_USDT_4h','2017-06-01'),('bitstamp_BTC_USDT_1h','2024-10-01')]:
    d=load(f)[start:]
    sd=np.where(d['B big red (sell dot)'])[0]; bd=np.where(d['B big green (buy dot)'])[0]
    rd=d['A red diamond'].values; bl=np.where(d['A blood diamond'])[0]; yd=d['A yellow diamond'].values
    same_rd=np.mean([rd[i] for i in sd]); same_yd=np.mean([yd[max(0,i-1):i+2].any() for i in bd])
    lag=[(bl[bl>i][0]-i) for i in sd if (bl>i).any()]
    print(f"  {f.split('_')[-1]:3s}: big red dots with an A red diamond on the same bar {same_rd:.0%}; big green dots with an A yellow diamond within 1 bar {same_yd:.0%}")
    print(f"        bars from a big red dot to the next blood diamond: median {np.median(lag):.0f}; blood diamonds print with the wave at median {np.median(d['wt'].values[bl]):+.0f} (sell dots need +60)")
