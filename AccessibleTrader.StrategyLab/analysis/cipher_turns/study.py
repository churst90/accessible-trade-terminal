"""Hindsight swing turns (ZigZag on closes) vs every Cipher signal: how often each signal sat
at a turn (against the base rate) and what followed it (entry at the next open).
usage: study.py <dump name> <start> <zigzag pct> <near window bars> <horizons,comma>"""
import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from common import *
f, start, zzp, W, H = sys.argv[1], sys.argv[2], float(sys.argv[3]), int(sys.argv[4]), [int(x) for x in sys.argv[5].split(',')]
d=load(f); d=d[start:]; n=len(d); c=d['close'].values
piv=zz_close(c,zzp)
lows=[i for i,t in piv if t=='L']; highs=[i for i,t in piv if t=='H']
nearL=mark_near(n,lows,W); nearH=mark_near(n,highs,W)
print(f"{f} from {start}: {n} bars, {len(lows)} swing lows and {len(highs)} swing highs at {zzp:.0%} (closes); 'near' = within {W} bars")
print(f"  base rate: {nearL.mean():.1%} of all bars are near a swing low, {nearH.mean():.1%} near a swing high\n")
below=(d['close']<d['ema200']).values; mfneg=(d['mf']<0).values
R={h:fwd(d,h) for h in H}
def report(name, m, near, bull=True):
    k=m.sum()
    if k==0: print(f"  {name:48s} none"); return
    prec=(m&near).sum()/k
    line=f"  {name:48s} n={k:4d}  at a turn {prec:5.1%} (lift {prec/near.mean():4.1f}x)"
    for h in H:
        r=R[h]; ok=~np.isnan(r)&m
        win=(r[ok]>0).mean() if bull else (r[ok]<0).mean()
        line+=f" | {h}b {np.nanmedian(r[ok]):+6.1%} med, {np.nanmean(r[ok]):+6.1%} mean, {'up' if bull else 'down'} {win:4.0%}"
    print(line)
ev=lambda k: d[k].values
bd=ev('B big green (buy dot)'); sd=ev('B big red (sell dot)'); ag=ev('A green dot'); bt=ev('A blue triangle'); blood=ev('A blood diamond'); yx=ev('A yellow X')
def after(sig, conf, w):  # conf fires on or within w bars AFTER sig; mark on the confirming bar (tradable)
    out=np.zeros(n,bool)
    for i in np.where(sig)[0]:
        j=np.where(conf[i:i+w+1])[0]
        if len(j): out[i+j[0]]=True
    return out
print("BUYING (turn = swing LOW)")
report("every bar (nothing)", np.ones(n,bool), nearL)
report("every bar below EMA200", below.copy(), nearL)
report("WT below -60 (deep oversold, no dot yet)", (d['wt']<-60).values, nearL)
report("B big green dot", bd, nearL)
report("  ...below EMA200", bd&below, nearL)
report("  ...above EMA200", bd&~below, nearL)
report("  ...money flow red", bd&mfneg, nearL)
report("  ...money flow green", bd&~mfneg, nearL)
report("  ...WT below -75 at the dot", bd&(d['wt']<-75).values, nearL)
report("B big green, then A green dot/blue tri ≤5 bars", after(bd, ag|bt, 5), nearL)
report("A green dot", ag, nearL)
report("A blue triangle", bt, nearL)
print("\nSELLING (turn = swing HIGH; 'down' = share of trades where price fell)")
report("every bar (nothing)", np.ones(n,bool), nearH, bull=False)
report("WT above +60 (overbought, no dot yet)", (d['wt']>60).values, nearH, bull=False)
report("B big red dot", sd, nearH, bull=False)
report("  ...above EMA200", sd&~below, nearH, bull=False)
report("  ...below EMA200", sd&below, nearH, bull=False)
report("  ...money flow red", sd&mfneg, nearH, bull=False)
report("A blood diamond", blood, nearH, bull=False)
report("  ...money flow red", blood&mfneg, nearH, bull=False)
report("A yellow X", yx, nearH, bull=False)
report("B big red, then A blood diamond ≤5 bars", after(sd, blood, 5), nearH, bull=False)
