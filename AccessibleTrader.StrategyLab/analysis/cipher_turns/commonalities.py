"""What the swing lows and highs had in common, and whether their depth clusters at fib levels."""
import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from common import *
FIBS=(0.382,0.5,0.618,0.786)
near_fib=lambda x: min(abs(x-q) for q in FIBS)<=0.05
for f,start,p,W in [('bitstamp_BTC_USDT_1d','2014-06-01',0.25,7),('bitstamp_BTC_USDT_4h','2017-06-01',0.10,6)]:
    d=load(f)[start:]; c=d['close'].values; piv=zz_close(c,p); n=len(d)
    wt=d['wt'].values; mf=d['mf'].values; e200=d['ema200'].values; e50=d['ema50'].values
    bd=d['B big green (buy dot)'].values; sd=d['B big red (sell dot)'].values
    L=[];Hh=[]
    for k in range(2,len(piv)):
        i,t=piv[k]; j,_=piv[k-1]; m,_=piv[k-2]
        a=max(0,i-W); b=min(n,i+W+1)
        retr=(c[j]-c[i])/(c[j]-c[m]) if t=='L' else (c[i]-c[j])/(c[m]-c[j])
        rec=dict(deep=(wt[a:b].min()<-60) if t=='L' else (wt[a:b].max()>60),
                 dot=bd[a:b].any() if t=='L' else sd[a:b].any(),
                 mfred=mf[i]<0, below200=c[i]<e200[i], below50=c[i]<e50[i], retr=retr)
        (L if t=='L' else Hh).append(rec)
    print(f"{f}: {len(L)} swing lows, {len(Hh)} swing highs ({p:.0%} ZigZag)")
    for name,S_ in [('LOWS',L),('HIGHS',Hh)]:
        r=np.array([x['retr'] for x in S_]); g=lambda k: np.mean([x[k] for x in S_])
        print(f"  {name}: wave past ±60 within {W} bars {g('deep'):.0%} | big dot within {W} bars {g('dot'):.0%} | money flow red at the turn {g('mfred'):.0%} | below EMA200 {g('below200'):.0%} | below EMA50 {g('below50'):.0%}")
        print(f"        retracement of the leg before: quartiles {np.percentile(r,25):.2f} / {np.median(r):.2f} / {np.percentile(r,75):.2f}  (within 0.05 of a fib level: {np.mean([near_fib(x) for x in r]):.0%})")
u=np.random.default_rng(1).uniform(0.3,1.6,20000)
print(f"  control: a retracement drawn evenly between 0.30 and 1.60 lands within 0.05 of a fib level {np.mean([near_fib(x) for x in u]):.0%} of the time")
