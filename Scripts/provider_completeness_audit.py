import os,re,sys,json,collections
root=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','Providers')
skipdirs={'bin','obj','node_modules','.git','packages','TestProjects','Tests','Template','Shared'}
sig=re.compile(r'^\s*public\s+(?:override\s+|virtual\s+|async\s+|new\s+)*(?:[\w<>\[\],\.\?\s]|<\([^()]*\)>)+?\s+(\w+)\s*\(',re.M)
stubrx=re.compile(r'(?i)not\s+(yet\s+)?(supported|implemented|available)|NotImplementedException|NotSupportedException|placeholder|\bstub\b|simulat|mock|dummy|fake|TODO|unsupported')
def strip_comments(t):
    t=re.sub(r'/\*.*?\*/','',t,flags=re.S)
    return re.sub(r'(?m)^\s*//.*$','',t)
def methods(t):
    t=strip_comments(t)
    for m in sig.finditer(t):
        name=m.group(1)
        if name in('if','for','while','switch','using','lock','catch','foreach','return','new'):continue
        i=t.find('{',m.end()); j=t.find(';',m.end()); k=t.find('=>',m.end())
        # expression-bodied
        if k!=-1 and (i==-1 or k<i) and (j==-1 or k<j):
            end=t.find(';',k); body=t[k:end if end!=-1 else k+300]
        elif i==-1 or (j!=-1 and j<i): continue
        else:
            d=0;p=i
            while p<len(t):
                c=t[p]
                if c=='{':d+=1
                elif c=='}':
                    d-=1
                    if d==0:break
                p+=1
            body=t[i:p+1]
        yield name,body
res={}
for cat in os.listdir(root):
    cp=os.path.join(root,cat)
    if not os.path.isdir(cp) or cat in ('Shared','Template'):continue
    for prov in os.listdir(cp):
        pp=os.path.join(cp,prov)
        if not os.path.isdir(pp):continue
        ms={}
        # honour <Compile Remove="..."/> in the provider's project files: removed files are not built
        import fnmatch,glob as _g
        removed=[]
        for _cp in _g.glob(os.path.join(pp,'*.csproj')):
            _x=open(_cp,encoding='utf-8',errors='ignore').read()
            for _blk in re.findall(r'<ItemGroup(?![^>]*Condition)[^>]*>(.*?)</ItemGroup>',_x,re.S):
                removed+=[r for r in re.findall(r'<Compile\s+Remove="([^"]+)"(?![^>]*Condition)',_blk) if '*' not in r.replace('ThreeFoldOASIS*','')]
        sources=[]
        for dp,dn,fn in os.walk(pp):
            dn[:]=[d for d in dn if d not in skipdirs and 'Test' not in d]
            for f in fn:
                if any(fnmatch.fnmatch(os.path.relpath(os.path.join(dp,f),pp).replace(os.sep,'/'),r.replace(chr(92),'/')) for r in removed): continue
                if not f.endswith('.cs') or 'Test' in f or '_Legacy' in f or re.search(r'(Public\w*(Source|Reader)|QuerySource)\.cs$',f):continue
                try:t=open(os.path.join(dp,f),encoding='utf-8',errors='ignore').read()
                except:continue
                sources.append(t)
        # A method that only returns another method's error (NoRecordStore<T>() and the like) is a refusal, not an implementation.
        refusals={m.group(1) for t in sources for m in re.finditer(r'(?:private|protected|internal)[^\n=({]*?OASISResult<\w+>\s+(\w+)<\w+>\([^)]*\)\s*(?==>|\{)',t)
                  if re.search(r'HandleError|IsError\s*=\s*true',t[m.end():m.end()+400])}
        # Async helpers that only wrap a refusal helper refuse too.
        refusals|={m.group(1) for t in sources for m in re.finditer(r'(?:private|protected|internal)[^\n=({]*?Task<OASISResult<\w+>>\s+(\w+)<\w+>\([^)]*\)\s*=>\s*(?:System\.Threading\.Tasks\.)?Task\.FromResult\(\s*(\w+)<',t)
                   if m.group(2) in refusals}
        onlyrefuses=re.compile(r'^(?:=>|\{(?: await Task\.CompletedTask;)? return)\s*(?:await )?(?:Task\.FromResult\()?(?:'+'|'.join(refusals or ['(?!)'])+r')<[^;]*;?\s*\}?$')
        for t in sources:
                for n,b in methods(t):
                    body=re.sub(r'\s+',' ',b)
                    st = (bool(stubrx.search(body)) and len(body)<420) or (len(body)<1500 and bool(re.search(r'IsError\s*=\s*true|HandleError\(|ErrorCode\s*=',body)) and not re.search(r'await |Http|\.Send|\.Post|\.Get\w*\(|Execute|Query|Command|new Web3|Client\.',body) and bool(re.search(r'(?i)not (yet )?(supported|implemented|available)|unsupported|read-only|no (on-chain )?identity|does not (support|execute)|cannot',body)))
                    st = st or bool(onlyrefuses.match(body.strip()))
                    # A body that hands the call to the shared EVM storage when configured is an implementation; its
                    # refusal text only describes the unconfigured case.
                    st = st and not re.match(r'(=> _(evm|store) != null \?|\{ if \(_(evm|store) != null\) return )',body.strip())
                    na = st and bool(re.search(r'(?i)read-only|readonly',body))
                    cur=ms.get(n)
                    # a method counts real if any overload real
                    new='real' if not st else ('unverified' if na else 'stub')
                    rank={'real':0,'na':1,'unverified':2,'stub':3}
                    ms[n]= new if cur is None or rank[new]<rank[cur] else cur
        res[cat+'/'+prov]=ms
# apply recorded N/A verdicts (backend limitations)
na_file=os.path.join(os.path.dirname(os.path.abspath(__file__)),'provider_na_reasons.json')
if os.path.exists(na_file):
    verdicts=json.load(open(na_file))
    ignore=set(verdicts.pop('_ignore',{}).get('names',[]))
    demote=verdicts.pop('_demote',{}).get('methods',{})
    vreal=verdicts.pop('_verified_real',{}).get('methods',{})
    fake=verdicts.pop('_fake_backend',{}).get('providers',{})
    retired=verdicts.pop('_retired',{}).get('providers',{})
    for key in [k for k in res if k.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.','') in retired]: del res[key]
    for key,ms in res.items():
        for n in list(ms):
            if n in ignore and ms[n]=='stub': del ms[n]
        for n in vreal.get(key.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.',''),[]):
            if n in ms: ms[n]='real'
        if key.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.','') in fake:
            for n in ms: ms[n]='unverified' if ms[n]=='real' else ms[n]
        for n in demote.get(key.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.',''),[]):
            if ms.get(n)=='real': ms[n]='unverified'
        for entry in verdicts.get(key.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.',''),[]):
            rx=re.compile(entry['pattern'])
            for n,s in ms.items():
                if rx.match(n) and ((s=='stub') or (s=='unverified' and entry.get('source'))): ms[n]='na' if entry.get('source') else 'unverified'
json.dump(res,open(sys.argv[1] if len(sys.argv)>1 else 'provider_matrix.json','w'))
print('done',len(res))

# ---- write the markdown matrix ----
import collections
doc=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','Docs','Devs','Provider-Completeness-Matrix.md')
rows=[];cnt=collections.Counter()
for p,v in sorted(res.items()):
    st=sorted(n for n,s in v.items() if s in ('stub','unverified')); na=sum(1 for s in v.values() if s=='na')
    for n in st:cnt[n]+=1
    rows.append((p,len(v)-len(st),len(v),st,na))
T=sum(r[2] for r in rows);NA=sum(r[4] for r in rows);S=sum(len(r[3]) for r in rows);R=T-S-NA
o=["# Provider Completeness Matrix\n",
"Generated by `Scripts/provider_completeness_audit.py` (static audit of every public method in each provider project under `Providers/`; tests, Template, Shared, commented code, superseded `*_Legacy*` files and the read-only CQL public-profile and query source classes (`*Public*Source.cs` / `*Public*Reader.cs` / `*QuerySource.cs`, e.g. QuestDbSymbolQuerySource, owned by COSMIC, deliberately read-only so PutAsync/DeleteAsync refuse by design and are not provider interface methods) are ignored).\n",
"Classification (heuristic): **real** = anything else; **N/A** = a verdict in `Scripts/provider_na_reasons.json` that cites an official doc or SDK source proving the backend cannot do it; a refusal message in our own code alone does not count (it is often a placeholder); **stub** = a body that only returns a refusal helper, or a short body returning not-supported/not-implemented/placeholder/simulated/mock/TODO. Each stub still needs a verdict: replace with a real SDK/API call, or N/A with a named backend limitation. Stubs count as not done.\n",
f"## Progress: {R+NA}/{T} methods done ({R} real + {NA} N/A); {S} stubs left; {len(rows)} providers; end-to-end tests 0/{T}\n",
"## Most common stub methods\n\n| Method | Providers |\n|---|---|"]
o+= [f"| {n} | {c} |" for n,c in cnt.most_common(40)]
o.append("\n## Per provider\n\n| Provider | Done/Total | Stubs |\n|---|---|---|")
for p,r,t,st,na in sorted(rows,key=lambda x:-len(x[3])):
    o.append(f"| {p.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.','')} ({p.split('/')[0]}) | {r}/{t} | {len(st)} |")
o.append("\n## Stub methods by provider\n")
for p,r,t,st,na in rows:
    if st:o.append(f"- **{p.split('/')[1].replace('NextGenSoftware.OASIS.API.Providers.','')}**: "+", ".join(st))
# cited N/A verdicts
_v=json.load(open(na_file)) if os.path.exists(na_file) else {}
_c=[(k,e['source'],e['reason']) for k,v in _v.items() if isinstance(v,list) for e in v if e.get('source')]
o.append('')
o.append('## N/A verdicts with an official source')
o.append('')
o += [f'- **{k}**: {r} Source: {s}' for k,s,r in _c] or ['- none yet']
open(doc,'w',encoding='utf-8',newline='\n').write("\n".join(o)+"\n")
print(R+NA,T,S)
