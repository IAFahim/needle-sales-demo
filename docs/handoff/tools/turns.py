import subprocess,sys,numpy as np
def ch(f,c):
    raw=subprocess.run(["ffmpeg","-v","error","-i",f,"-af",f"pan=mono|c0=c{c}","-f","s16le","-ac","1","-ar","8000","-"],capture_output=True).stdout
    return np.frombuffer(raw,dtype=np.int16).astype(float)
def db(x,n=400):
    m=len(x)//n; r=np.sqrt((x[:m*n].reshape(m,n)**2).mean(1)); return 20*np.log10(r+1)-90.3
def segs(on,ms=50,minlen=200,gap=350):
    S=[]
    for i in np.nonzero(on)[0]:
        t=i*ms
        if S and t-S[-1][1]<=gap: S[-1][1]=t+ms
        else: S.append([t,t+ms])
    return [(a/1000,b/1000) for a,b in S if b-a>=minlen]
f=sys.argv[1]; upto=float(sys.argv[2])
a,b=db(ch(f,0)),db(ch(f,1)); n=min(len(a),len(b)); a,b=a[:n],b[:n]
A=segs((a>-40)&(a>b-10)); C=segs((b>-40)&(b>a-10))
ev=sorted([(s,e,'AGENT ') for s,e in A]+[(s,e,'CALLEE') for s,e in C])
for s,e,w in ev:
    if s<upto: print(f"  {s:6.1f}-{e:6.1f} {w} {e-s:5.1f}s")
tot=n*0.05
print(f"  len {tot:.0f}s agent {sum(e-s for s,e in A):.0f}s in {len(A)} bits, callee {sum(e-s for s,e in C):.0f}s in {len(C)} bits")
ov=0
for s,e in A:
    for s2,e2 in C: ov+=max(0,min(e,e2)-max(s,s2))
print(f"  overlap {ov:.1f}s; first sound {ev[0][2].strip()} at {ev[0][0]:.1f}s")
# gaps where nobody talks > 2s
allseg=sorted([(s,e) for s,e,_ in ev]); last=0; gaps=[]
for s,e in allseg:
    if s-last>2: gaps.append((round(last,1),round(s,1)))
    last=max(last,e)
print("  silences over 2s:",gaps[:12])
