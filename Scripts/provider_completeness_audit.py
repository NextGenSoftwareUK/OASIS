import os,re,sys,json,collections
root=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','Providers')
skipdirs={'bin','obj','node_modules','.git','packages','TestProjects','Tests','Template','Shared'}
sig=re.compile(r'^\s*public\s+(?:override\s+|virtual\s+|async\s+|new\s+)*(?:[\w<>\[\],\.\?\s]+?)\s+(\w+)\s*\(',re.M)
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
        for dp,dn,fn in os.walk(pp):
            dn[:]=[d for d in dn if d not in skipdirs and 'Test' not in d]
            for f in fn:
                if not f.endswith('.cs') or 'Test' in f:continue
                try:t=open(os.path.join(dp,f),encoding='utf-8',errors='ignore').read()
                except:continue
                if 'IOASIS' not in t and 'OASISProvider' not in t and 'OASISStorage' not in t:pass
                for n,b in methods(t):
                    body=re.sub(r'\s+',' ',b)
                    st = bool(stubrx.search(body)) and len(body)<420
                    cur=ms.get(n)
                    # a method counts real if any overload real
                    ms[n]= 'real' if (cur=='real' or not st) else 'stub'
        res[cat+'/'+prov]=ms
json.dump(res,open(sys.argv[1] if len(sys.argv)>1 else 'provider_matrix.json','w'))
print('done',len(res))
