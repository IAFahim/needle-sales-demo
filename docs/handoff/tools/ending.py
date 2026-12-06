import subprocess,sys,numpy as np
sys.argv=[sys.argv[0]]+sys.argv[1:]
exec(open(sys.argv[2]).read().split("f=sys.argv[1]")[0])  # reuse ch/db/segs from turns.py
f=sys.argv[1]
a,b=db(ch(f,0)),db(ch(f,1)); n=min(len(a),len(b)); a,b=a[:n],b[:n]
A=segs((a>-40)&(a>b-10)); C=segs((b>-40)&(b>a-10)); tot=n*0.05
ev=sorted([(s,e,'AGENT ') for s,e in A]+[(s,e,'CALLEE') for s,e in C])
print(f"  length {tot:.1f}s")
for s,e,w in ev:
    if s>tot-40: print(f"  {s:6.1f}-{e:6.1f} {w} {e-s:4.1f}s")
last=max(e for s,e,_ in ev); print(f"  last speech ends {last:.1f}s, then {tot-last:.1f}s to end of recording")
# all gaps between agent turn end and next callee start (response latency), and callee end -> agent start
lat_c=[];lat_a=[]
for i in range(len(ev)-1):
    s,e,w=ev[i]; s2,e2,w2=ev[i+1]
    if w!=w2 and 0<=s2-e<5: (lat_c if w2=='CALLEE' else lat_a).append(s2-e)
import statistics as st
for nm,l in (("callee replies after agent",lat_c),("agent replies after callee",lat_a)):
    if l: print(f"  {nm}: n={len(l)} median {st.median(l):.2f}s p90 {sorted(l)[int(len(l)*.9)]:.2f}s max {max(l):.2f}s")
