# 100 municipalities whose home page opened at the last survey: same shares of region and size as Italy. No request is made.
import sqlite3,sys,json,random,collections,re
d=sqlite3.connect(f'file:{sys.argv[1]}?mode=ro',uri=True); N=100
rows=d.execute("""select m.istat_code,m.name,m.size_class,m.population,p.region_code,r.name,s.website,s.website_http_status,s.website_platform,s.website_generator,s.website_dns,s.result
 from municipality m join province p on p.istat_code=m.province_code join region r on r.istat_code=p.region_code left join survey s using(istat_code)""").fetchall()
SKIP_IP={'89.31.72.32','89.31.79.85','89.31.75.224','193.43.177.235','217.64.201.219','92.223.222.37'}
SKIP={'094052','116001','021014','021073','037002','037005','037008','037017','037019','037025','037028','037048','037052','037055'}
why=collections.Counter(); frame=[]
for r in rows:
    dns=json.loads(r[10] or '[]')
    if not r[6]: w='no website known'
    elif r[7]!=200: w='home page closed or not answering ('+str(r[11])+')'
    elif r[8]=='halley' or '/hh/' in r[6]: w='halley: left to the workflow'
    elif r[0] in SKIP or SKIP_IP&set(dns) or any(x.startswith('93.56.55.') for x in dns) or re.search('plone|volto',r[9] or '',re.I): w='not to be contacted from here'
    else: frame.append(r); continue
    why[w]+=1
print('Italy',len(rows),'frame',len(frame),dict(why))
strata=collections.Counter((r[4],r[2]) for r in rows); have=collections.defaultdict(list)
for r in frame: have[(r[4],r[2])].append(r)
quota={k:n*N/len(rows) for k,n in strata.items()}; take={k:int(v) for k,v in quota.items()}
for k in sorted(quota,key=lambda k:take[k]-quota[k])[:N-sum(take.values())]: take[k]+=1
rnd=random.Random(20261225); out=[]
for k in sorted(take):
    pool=sorted(have[k]); n=min(take[k],len(pool)); out+=rnd.sample(pool,n)
    if n<take[k]: print('short stratum',k,take[k],len(pool))
json.dump([dict(istat=r[0],name=r[1],size=r[2],population=r[3],region=r[5],website=r[6],platform=r[8] or r[9]) for r in out],open(sys.argv[2],'w'),ensure_ascii=False,indent=1)
print(len(out),collections.Counter(r[2] for r in out),collections.Counter(r[5] for r in out)); print(collections.Counter((r[8] or r[9] or '?')[:30] for r in out).most_common())
