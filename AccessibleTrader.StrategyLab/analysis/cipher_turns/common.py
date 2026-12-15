import pandas as pd, numpy as np
import os
S=os.environ.get('CIPHER_DUMP_DIR', os.path.join(os.path.dirname(__file__), '../../../strategy-lab-data/fresh-2026-12-15/dump')) + '/'
EV={'B big red (sell dot)':'B.Overbought Cross Down','B big green (buy dot)':'B.Oversold Crossover',
    'B small green (cross up)':'B.WaveTrend Cross Bull','B small red (cross down)':'B.WaveTrend Cross Bear',
    'A blood diamond':'A.Blood Diamond','A red X':'A.Red X','A red diamond':'A.Red Diamond','A yellow X':'A.Yellow X',
    'A green dot':'A.Green Dot','A blue triangle':'A.Blue Triangle','A yellow diamond':'A.Yellow Diamond'}
def load(f):
    d=pd.read_csv(S+f+'.csv',parse_dates=['time']).set_index('time')
    for k,c in EV.items(): d[k]=d[c].notna() & d[c].shift(1).isna()
    for n in (10,20,50,200): d[f'ema{n}']=d['close'].ewm(span=n,adjust=False).mean()
    d['wt']=d['B.Wave Trend']; d['mf']=d['B.Money Flow Wave']
    return d

def zigzag(d, pct):
    """Swing pivots on highs/lows: a high is a pivot once price falls pct below it (and vice versa).
    Hindsight labels: each pivot is only known after the reversal."""
    hi=d['high'].values; lo=d['low'].values; n=len(d)
    piv=[]; trend=0; ext_i=0; ext=hi[0]; lo_i=0; lo_v=lo[0]; hi_i=0; hi_v=hi[0]
    for i in range(1,n):
        if trend>=0:
            if hi[i]>hi_v: hi_v,hi_i=hi[i],i
            if trend==0 and lo[i]<lo_v: lo_v,lo_i=lo[i],i
            if lo[i]<=hi_v*(1-pct) and (trend==1 or hi_i>lo_i):
                piv.append((hi_i,'H',hi_v)); trend=-1; lo_v,lo_i=lo[i],i; continue
        if trend<=0:
            if lo[i]<lo_v: lo_v,lo_i=lo[i],i
            if trend==0 and hi[i]>hi_v: hi_v,hi_i=hi[i],i
            if hi[i]>=lo_v*(1+pct) and (trend==-1 or lo_i>hi_i):
                piv.append((lo_i,'L',lo_v)); trend=1; hi_v,hi_i=hi[i],i
    return piv

def zz_close(c, pct):
    """ZigZag on closes. Returns list of (index, 'H'/'L'). Hindsight labels."""
    piv=[]; trend=0; hi_i=lo_i=0
    for i in range(1,len(c)):
        if c[i]>c[hi_i]: hi_i=i if trend!=-1 else hi_i
        if c[i]<c[lo_i]: lo_i=i if trend!=1 else lo_i
        if trend!=-1 and c[i]<=c[hi_i]*(1-pct) and (trend==1 or hi_i>lo_i or trend==0):
            if trend==0 and lo_i>hi_i: pass
            else:
                piv.append((hi_i,'H')); trend=-1; lo_i=i; continue
        if trend!=1 and c[i]>=c[lo_i]*(1+pct):
            piv.append((lo_i,'L')); trend=1; hi_i=i
        if trend==1 and c[i]>c[hi_i]: hi_i=i
        if trend==-1 and c[i]<c[lo_i]: lo_i=i
    return piv

def mark_near(n, idx, w):
    m=np.zeros(n,bool)
    for i in idx: m[max(0,i-w):i+w+1]=True
    return m

def fwd(d, h):
    o=d['open'].shift(-1); c=d['close'].shift(-h)
    return (c/o-1).values
