"""Summarize saved native physics results and freeze candidates using exploration only."""
from pathlib import Path
import json,csv,collections,datetime,sys
import numpy as np
ROOT=Path(__file__).parent
SESSIONS=['2026-11-04_23-56-45','2026-11-07_22-58-21','2026-11-07_23-26-10']
def read(path):return [json.loads(line) for line in path.open(encoding='utf8')]
def write(name,value): (ROOT/name).write_text(json.dumps(value,ensure_ascii=False,indent=2,default=lambda x:x.item()),encoding='utf8')
def summarize(rows):
    hist={h['index']:h for h in read(ROOT/f"histories_{rows[0]['session']}.jsonl")}
    groups=collections.defaultdict(list)
    for r in rows:groups[(r['rule'],r['mask'])].append(r)
    out=[]
    for (rule,mask),rs in groups.items():
        valid=[r for r in rs if not r.get('issue') and r['error']>=0]
        if not valid:continue
        d=np.array([r['error']-r['baseline'] for r in valid]);bm=[]
        for b in sorted(set(hist[r['index']]['block'] for r in valid)):
            bm.append(np.mean([r['error']-r['baseline'] for r in valid if hist[r['index']]['block']==b]))
        ci=np.quantile(np.random.default_rng(7110).choice(bm,(20000,len(bm)),replace=True).mean(axis=1),[.025,.975])
        out.append(dict(session=rs[0]['session'],rule=rule,mask=mask,n=len(valid),missing=len(rs)-len(valid),baseline=np.mean([r['baseline'] for r in valid]),mean=np.mean([r['error'] for r in valid]),delta=d.mean(),median_delta=np.median(d),improved=int(sum(d<0)),ci_low=ci[0],ci_high=ci[1],worst_delta=d.max(),ms_median=np.median([r['selectedMs'] for r in valid]),estimated=sum(r['estimated'] for r in valid)))
    return out
def savecsv(name,rows):
    with (ROOT/name).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
def freeze():
    if (ROOT/'freeze.json').exists():
        raise FileExistsError('Frozen candidates already exist. Run analyze.py summary to reproduce summaries.')
    rows=read(ROOT/f'explore_{SESSIONS[0]}.jsonl')
    features=[r for r in rows if r['rule'].split(':')[0] in ['peak','rise','stable','vertical']]
    s=summarize(features);savecsv('exploration_summary.csv',s)
    eligible=[x for x in s if x['n']==60];eligible.sort(key=lambda x:(x['mean'],x['mask'],x['rule']))
    selected=[]
    def pick(rs):
        if rs:
            best=min(rs,key=lambda x:(x['mean'],x['mask'],x['rule']))
            if (best['rule'],best['mask']) not in [(r['rule'],r['mask']) for r in selected]:selected.append(best)
    pick(eligible);pick([x for x in eligible if x['mask'] in [1,2,4]]);pick([x for x in eligible if x['mask'] not in [1,2,4]])
    for family in ['peak','rise','stable','vertical']:pick([x for x in eligible if x['rule'].split(':')[0]==family])
    for mask in [1,2,4]:pick([x for x in eligible if x['mask']==mask])
    # Include component ablations at every selected rule, making the combination test explicit.
    rules=list(dict.fromkeys(['fidelity','fixed:-110']+[x['rule'] for x in selected]))
    write('freeze.json',dict(frozen_at_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),primary=eligible[0],selected=selected,validation_rules=rules,validation_masks=list(range(1,8)),note='Both validation sessions were seen in the previous fixed-lag study. Revalidation, not a fresh blind holdout. No parameters changed after this freeze.'))
    for ss in SESSIONS[1:]:write(f'job_{ss}.json',dict(session=ss,mode='validate',rules=rules,masks=list(range(1,8))))
    # Internal leave-one-scenario-block-out selection, all search parameters reselected in each fold.
    histories=read(ROOT/f'histories_{SESSIONS[0]}.jsonl');block={h['index']:h['block'] for h in histories}
    g=collections.defaultdict(list)
    for r in features:g[(r['rule'],r['mask'])].append(r)
    folds=[]
    for b in sorted(set(block.values())):
        ranking=[]
        for key,rs in g.items():
            if len(rs)!=60 or any(r['error']<0 or r.get('issue') for r in rs):continue
            train=[r for r in rs if block[r['index']]!=b]
            ranking.append((np.mean([r['error'] for r in train]),key))
        _,key=min(ranking);test=[r for r in g[key] if block[r['index']]==b]
        folds.append(dict(block=b,rule=key[0],mask=key[1],n=len(test),delta=np.mean([r['error']-r['baseline'] for r in test])))
    write('internal_folds.json',folds)
    print('PRIMARY',eligible[0]);print('SELECTED',[(x['rule'],x['mask'],round(x['mean'],4)) for x in selected]);print('FOLDS',folds)
if __name__=='__main__':
    if len(sys.argv)==1 or sys.argv[1]=='freeze':freeze()
    else:
        out=[]
        for ss in SESSIONS:
            rows=read(ROOT/f"{'explore' if ss==SESSIONS[0] else 'validate'}_{ss}.jsonl")
            out+=summarize([r for r in rows if not r['rule'].startswith('sample:')])
        savecsv('all_summary.csv',out);write('all_summary.json',out)
        f=json.loads((ROOT/'freeze.json').read_text(encoding='utf8'))['primary'];print([s for s in out if s['rule']==f['rule'] and s['mask']==f['mask']])
