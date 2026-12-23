import json,collections,sys
rows=json.load(open(sys.argv[2])); out=sys.argv[1]
def area(p):
    s=p.split('/')
    if s[0]=='Providers': return 'Providers/'+s[1]
    if s[0] in ('OASIS Architecture','ONODE','OASIS Omniverse','STAR ODK'): return s[0]
    return s[0]
n=len(rows); u=sum(r['unit'] for r in rows); i=sum(r['integration'] for r in rows); h=sum(r['harness'] for r in rows)
all3=sum(r['unit'] and r['integration'] and r['harness'] for r in rows)
L=[]
L+=["# Test coverage inventory","",
"Policy (David, 2026-12-05): every project, provider and component has a unit test project, an integration test project and a test",
"harness project; then code coverage goes towards 100%. Owner: Tess (Claude). Generated 2026-12-05 from the parent repository and",
"the submodule commits it pins (`.csproj` files; archived, sample and template projects left out).","",
"## Totals","",
"| Kind | Done/total |","|---|---|",
f"| Unit test project | {u}/{n} |",f"| Integration test project | {i}/{n} |",f"| Test harness project | {h}/{n} |",
f"| All three | {all3}/{n} |","| Line coverage measured | 0/{} (coverlet report not set up yet) |".format(n),"",
"A test project counts when its name is the component's name plus `.UnitTests`/`.Tests`, `.IntegrationTests` or `.TestHarness`.",
"The test counts are `[Fact]`, `[Theory]`, `[Test]`, `[TestCase]` and `[TestMethod]` attributes in that project. They show how much",
"testing exists, not line coverage. Not covered here yet: the npm SDKs (`@oasisomniverse/web4-api` to `web10-api`), the",
"JavaScript sites and the Python tools, which will be added as their own rows.","",
"## By area","","| Area | Components | Unit | Integration | Harness |","|---|---|---|---|---|"]
a=collections.defaultdict(lambda:[0,0,0,0])
for r in rows:
    x=a[area(r['path'])]; x[0]+=1; x[1]+=r['unit']; x[2]+=r['integration']; x[3]+=r['harness']
for k,v in sorted(a.items(), key=lambda kv:(-kv[1][0],kv[0])): L.append(f"| {k} | {v[0]} | {v[1]}/{v[0]} | {v[2]}/{v[0]} | {v[3]}/{v[0]} |")
L+=["","## Every component","","Unit and integration columns give the number of test methods; harness projects are console programs, shown as `yes`. `-` means the project does not exist.","",
"| Component | Path | Unit | Integration | Harness |","|---|---|---|---|---|"]
def c(r,k): return ('-' if not r[k] else 'yes' if k=='harness' else str(r['tests'][k]))
for r in sorted(rows,key=lambda r:r['path'].lower()):
    L.append(f"| {r['project']} | `{r['path'].rsplit('/',1)[0]}` | {c(r,'unit')} | {c(r,'integration')} | {c(r,'harness')} |")
open(out,'w',encoding='utf-8',newline='\n').write('\n'.join(L)+'\n')
print(u,i,h,all3,n)
