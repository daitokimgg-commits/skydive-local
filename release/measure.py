"""Run from the checkout. The sample directory is never a live profile."""
from pathlib import Path
import argparse, csv, hashlib, json, math, random, subprocess, sys
root = Path(__file__).resolve().parents[1]
cases = 'speech intent file volume word slides film anime product clock'.split()
parser = argparse.ArgumentParser()
parser.add_argument('app', type=Path)
parser.add_argument('--models',type=Path,default=root/'Models')
parser.add_argument('--samples',type=int,default=20,choices=range(1,51))
parser.add_argument('--output',type=Path,default=root/'work'/'perf33')
opt=parser.parse_args()
out=opt.output.resolve()
out.mkdir(parents=True,exist_ok=True)
exe=(opt.app/'Skydive.exe').resolve()
binary=exe.with_suffix('.dll')
digest=hashlib.sha256(binary.read_bytes()).hexdigest()
rows=[]
for run in range(opt.samples):
    order=cases[:]
    random.Random(33000+run).shuffle(order)
    for case in order:
        folder=out/f'{case}-{run+1:02}'
        folder.mkdir(exist_ok=True)
        args=[str(exe),'--test',str(opt.models.resolve()),str(folder),'perf33-'+case]
        check=subprocess.run(args,cwd=out,timeout=60)
        if check.returncode:
            print(case,'failed',folder,flush=True)
            sys.exit(1)
        item=json.loads((folder/'measurement.json').read_text(encoding='utf-8-sig'))
        assert item['name']==case and 'ALL PASS' in (folder/'tests.txt').read_text(encoding='utf-8-sig')
        rows.append([case,run+1,item['cold'],item['warm']])
    print(f'{run+1}/{opt.samples} done',flush=True)
assert hashlib.sha256(binary.read_bytes()).hexdigest()==digest
with (out/'measurements.csv').open('w',encoding='utf-8',newline='') as f:
    w=csv.writer(f)
    w.writerow(['case','pair','cold_ms','warm_ms'])
    w.writerows(rows)
report={'dll_sha256':digest,'pairs_per_case':opt.samples,'unit':'milliseconds','quantile':'nearest rank','cases':{}}
for name in cases:
    result=[]
    for col in (2,3):
        data=sorted(row[col] for row in rows if row[0]==name)
        result.extend(round(data[math.ceil(q*len(data))-1],4) for q in (0.50,0.95))
    report['cases'][name]=dict(zip(('cold_p50','cold_p95','warm_p50','warm_p95'),result))
(out/'performance.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
