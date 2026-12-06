import re,sys
s=open(sys.argv[1]).read(); t=s.split("/'! $CONFIG")[0]; inter={}; trans={}
for l in t.splitlines():
    l=l.strip()
    m=re.match(r'(\w+) --> \w+ : (.*)',l) or re.match(r'(\w+) : (?!enter)(.*)',l)
    if not m: continue
    src,lab=m.group(1),m.group(2)
    evs=re.match(r'\((.*?)\)',lab); evs=[e.strip() for e in evs.group(1).split(',')] if evs else ([re.match(r'[A-Z_]+',lab).group(0)] if re.match(r'[A-Z_]+',lab) else [])
    d=trans if '-->' in l else inter
    for e in evs: d[(src,e)]=1
print("same-state internal+transition clashes:",[k for k in inter if k in trans])
