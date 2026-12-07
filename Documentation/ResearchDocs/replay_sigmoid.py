import numpy as np,pandas as pd,zipfile,json,io,itertools
from pathlib import Path
import argparse
parser=argparse.ArgumentParser()
parser.add_argument('data_zip',type=Path)
parser.add_argument('--out',type=Path,default=Path.cwd()/'sigmoid_replay_output')
args=parser.parse_args()
ROOT=args.out; ROOT.mkdir(parents=True,exist_ok=True)
BASE=Path(__file__).resolve().parent
D=zipfile.ZipFile(args.data_zip)
def js(z,n):return json.loads(z.read(n))
def csv(z,n):return pd.read_csv(io.BytesIO(z.read(n)))
def intervals(t,p,good):
 dt=np.diff(t); v=np.diff(p,axis=0)/dt[:,None]; s=np.linalg.norm(v,axis=1); ok=good[:-1]&good[1:]&(dt>1e-6)&(dt<=.035)&np.isfinite(s)&(s<=20);return t[:-1],t[1:],v,s,ok
def feat(q,w=.05):
 a,b,v,s,ok=q; ov=np.maximum(0,np.minimum(b,0)-np.maximum(a,-.25)); valid=ok&(ov>0); cov=ov[valid].sum()/.25
 if not valid.any():return None
 j=np.argmax(np.where(valid,s,-1)); peak=s[j]; end=min(b[j],0); ov2=np.maximum(0,np.minimum(b,end)-np.maximum(a,end-w))*ok
 if ov2.sum()<.8*w:return None
 vec=(v*ov2[:,None]).sum(axis=0)/ov2.sum(); phi=np.degrees(np.arctan2(vec[1],np.hypot(vec[0],vec[2])));return peak,phi,cov
def avgvec(q):
 a,b,v,s,ok=q; ov=np.maximum(0,np.minimum(b,0)-np.maximum(a,-.25))*ok; return (v*ov[:,None]).sum(axis=0)/max(ov.sum(),1e-8)
gt=pd.read_csv(BASE/'sigmoid_gt_features.csv')
k=1.23;slope=.732;intercept=4.4
refs={}; motions=[]
for n in D.namelist():
 if not n.endswith('/ab_metadata.json'):continue
 p=n.rsplit('/',1)[0]; ab=js(D,n); task=js(D,p+'/task_metadata.json'); r=task['reference'];d=int(task['block']['distanceM']);refs[d]=(r['appliedSpeedMps'],r['appliedElevationDeg'],r['startPosition']['y'],abs(r['targetCenter']['z']-r['startPosition']['z']),r['radiusM']); df=csv(D,next(x for x in D.namelist() if x.startswith(p+'/') and x.endswith('_controller.csv'))); t=df.time.values-ab['releaseRealtime']; pos=df[['world_px','world_py','world_pz']].values;good=(df.is_tracked.values==1)&((df.tracking_state.values.astype(int)&1)!=0)&np.isfinite(pos).all(1);q=intervals(t,pos,good); f=feat(q);v0=np.array(list(ab['baselineVelocity'].values()));
 # Require valid release bracket and contiguous data, no gaps around release.
 j=np.searchsorted(t,0); 
 if f is None or f[2]<.9 or j==0 or j==len(t) or not q[-1][j-1] or np.linalg.norm(v0)<.1:continue
 motions.append((p,d,t,pos,good,v0,q,f))
print('VR',len(motions),'REF',refs,flush=True)
# Precompute synthetic motions for two families; original time-scaled, or tilt to GT mean phi.
rows=[]
for i,(p,d,t,pos,good,v0,q,f) in enumerate(motions):
 for target,(rv,ra,h,xwall,radius) in sorted(refs.items()):
  lam={5:12/1.22,10:12*1.13/1.22,15:12}[target]/f[0]; ts=t/lam; qs=intervals(ts,pos,good); fs=feat(qs)
  if fs is None or fs[2]<.9:continue
  old=avgvec(q);new=avgvec(qs); fac=np.linalg.norm(new)/max(np.linalg.norm(old),.001); pitch=lambda a:np.degrees(np.arctan2(a[1],np.hypot(a[0],a[2]))); v=np.linalg.norm(v0)*fac; basepitch=pitch(v0)+pitch(new)-pitch(old)
  # Actual scaled post-release interval impulses clipped at release, stop at first bad sample/3 low samples.
  a,b,vec,s,ok=qs; post=[]; low=0
  for aa,bb,ss,valid in zip(a,b,s,ok):
   if bb<=0:continue
   if bb>.5 or not valid:break
   if ss<.5:
    low+=1
    if low>=3:break
   else:low=0;post.append((bb,ss,bb-max(0,aa)))
  for family in ['speed_only','speed_and_direction']:
   tilt=0 if family=='speed_only' else float(gt[gt.distance==target].phi.mean()-fs[1]); rows.append(dict(i=i,source=p,split='test' if i%4==0 else 'train',distance=target,family=family,peak=fs[0],phi=fs[1]+tilt,base=v,pitch=basepitch+tilt,refv=rv,refa=ra,h=h,wall=xwall,radius=radius,post=post))
print('synthetics',len(rows),flush=True)
# Vectorized integration, 2 ms; impulses scheduled to recorded sample times; floor terminates; sample height over normalized forward distance.
N=len(rows); arr=lambda key:np.array([r[key] for r in rows]); dt=.002; T=1000; h=arr('h');wall=arr('wall');rad=arr('radius');base=arr('base');pitch=arr('pitch');phi=arr('phi');peak=arr('peak');rv=arr('refv');ra=np.radians(arr('refa'));family=arr('family');dist=arr('distance');split=arr('split'); grid=np.linspace(.05,1,20); gx=wall[:,None]*grid; gy=h[:,None]+gx*np.tan(ra[:,None])-4.905*(gx/(rv*np.cos(ra))[:,None])**2
def make_imp(power,gain):
 imp=np.zeros((T,N));
 for j,r in enumerate(rows):
  for t,s,dur in r['post']:
   imp[min(T-1,int(np.ceil(t/dt))),j]+=min(100.,gain*s*(s/5.)**(power-1))*dur
 return imp

def sim(mode,imp):
 if mode=='direction':delta=np.clip(intercept+slope*phi-pitch,0,15)
 elif mode=='fixed5':delta=np.full(N,5.)
 else:delta=np.zeros(N)
 angle=np.radians(np.clip(pitch+delta,-85,85)); vx=base*np.cos(angle);vy=base*np.sin(angle);x=np.zeros(N);y=h.copy();active=np.ones(N,bool);hit=np.zeros(N,bool);added=np.zeros(N);Y=np.full((N,len(grid)),np.nan);maxdv=np.zeros(N)
 for j in range(T):
  if not active.any():break
  dv=np.minimum(np.maximum(0,12.5-added),imp[j])*active; speed=np.hypot(vx,vy); vx+=dv*vx/np.maximum(speed,1e-8);vy+=dv*vy/np.maximum(speed,1e-8);added+=dv; maxdv=np.maximum(maxdv,dv)
  oldx=x.copy();oldy=y.copy();x+=vx*dt*active;y+=(vy*dt-4.905*dt*dt)*active;vy-=9.81*dt*active
  floor=(y<rad)&active;frac=np.where(floor,np.clip((oldy-rad)/np.maximum(oldy-y,1e-9),0,1),1);xx=oldx+(x-oldx)*frac
  crossing=(gx>oldx[:,None])&(gx<=xx[:,None])&active[:,None];yy=oldy[:,None]+(y-oldy)[:,None]*(gx-oldx[:,None])/np.maximum((x-oldx)[:,None],1e-9);Y[crossing]=yy[crossing];reach=(xx>=wall)&active;hit|=reach;active&=~(floor|reach)
 err=np.where(np.isfinite(Y),Y-gy,1+np.maximum(gy-rad[:,None],0));return np.sqrt(np.mean(err**2,axis=1)),hit,added,maxdv,delta,Y[:,-1]
M=max(len(r['post']) for r in rows); times=np.zeros((M,N)); speeds=times.copy(); durations=times.copy()
for j,r in enumerate(rows):
 for i,(t,s,d) in enumerate(r['post']):times[i,j]=t;speeds[i,j]=s;durations[i,j]=d
 if r['post']:times[len(r['post']):,j]=r['post'][-1][0]
def trial(delta,imp,cap=12.5):
 angle=np.radians(np.clip(pitch+delta,-85,85));vx=base*np.cos(angle);vy=base*np.sin(angle);x=np.zeros(N);y=h.copy();active=np.ones(N,bool);hit=np.zeros(N,bool);added=np.zeros(N);Y=np.full((N,len(grid)),np.nan);maxdv=np.zeros(N);prev=np.zeros(N)
 def advance(d):
  nonlocal x,y,vx,vy,active,hit,Y
  floor=(vy+np.sqrt(np.maximum(0,vy**2+19.62*np.maximum(0,y-rad))))/9.81;wt=(wall-x)/np.maximum(vx,1e-8); actual=np.maximum(0,np.minimum(d,np.minimum(floor,wt)))*active
  tx=(gx-x[:,None])/np.maximum(vx[:,None],1e-8);cross=(tx>=-1e-9)&(tx<=actual[:,None]+1e-9)&active[:,None]&~np.isfinite(Y); heights=y[:,None]+vy[:,None]*tx-4.905*tx**2;Y[cross]=heights[cross]
  hit|=active&(wt<=d+1e-9)&(wt<=floor+1e-9);active&=(d<floor-1e-9)&(d<wt-1e-9);x+=vx*actual;y+=vy*actual-4.905*actual**2;vy-=9.81*actual
 for j in range(M):
  advance(times[j]-prev);prev=times[j];dv=np.minimum(np.maximum(0,cap-added),imp[j])*active;speed=np.hypot(vx,vy);vx+=dv*vx/np.maximum(speed,1e-8);vy+=dv*vy/np.maximum(speed,1e-8);added+=dv;maxdv=np.maximum(maxdv,dv)
 advance(np.full(N,5.));err=np.where(np.isfinite(Y),Y-gy,1+np.maximum(gy-rad[:,None],0));return np.sqrt(np.mean(err**2,axis=1)),hit,added,maxdv,Y[:,-1]

def S(x,c,w):
 return (np.tanh((x-c)/w)-np.tanh(-c/w))/(1-np.tanh(-c/w))
q=np.cumsum(speeds*.12*(np.exp(-np.maximum(0,times-durations)/.12)-np.exp(-times/.12)),axis=0)
req=17*S(q,.3,.12); inc=np.diff(req,axis=0,prepend=0); imp=np.minimum(100*durations,np.maximum(inc,0)); delta=10*S(peak,10.5,2); delta=np.clip(delta,0,np.maximum(0,85-pitch))
for name,a,b in [('A0B0',delta*0,imp*0),('A1B0',delta,imp*0),('A0B1',delta*0,imp),('A1B1',delta,imp)]:
 r=trial(a,b,cap=17); o=pd.DataFrame(dict(family=family,distance=dist,split=split,peak=peak,base=base,delta=a,reach=r[1],rmse=r[0],added=r[2],wallheight=r[4],maxdv=r[3]));o['algorithm']=name; print(name,o[o.split=='test'].groupby(['family','distance']).mean(numeric_only=True).round(3).to_string(),flush=True);
 if name=='A0B0': allres=o
 else: allres=pd.concat([allres,o])
allres.to_csv(ROOT/'sigmoid_replay_results.csv',index=False)
