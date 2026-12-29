"""Background-only smoke suite. No live desktop input, microphone, or visible UI."""
from pathlib import Path
import argparse, json, os, subprocess, sys, time
sys.stdout.reconfigure(encoding="utf-8")
root=Path(__file__).resolve().parents[1]
cases={'sources33','session34','sky35','layout34','mixer34','library34','project33','smoke33','desktop-dictation-asr'}
p=argparse.ArgumentParser()
p.add_argument('app',type=Path)
p.add_argument('out',type=Path)
p.add_argument('scenarios',nargs='+',choices=sorted(cases))
opts=p.parse_args()
out=opts.out.resolve()
if (root/'work').resolve() not in out.parents:raise ValueError("use a work/ subdirectory for tests")
flags=subprocess.CREATE_NO_WINDOW|subprocess.BELOW_NORMAL_PRIORITY_CLASS
exe=str((opts.app.resolve()/'Skydive.exe'))
out.mkdir(parents=True,exist_ok=True)
records=[]
for n,name in enumerate(opts.scenarios,1):
    case=out/(str(n).zfill(2)+'-'+name)
    case.mkdir()
    if name=='project33':
        (case/'real').mkdir()
        (case/'real'/'item.txt').write_text('fixture')
        subprocess.run(['pwsh','-NoProfile','-NonInteractive','-Command',
            "New-Item -ItemType Junction -Path ./junction -Target (Resolve-Path ./real).Path -ErrorAction Stop | Out-Null"],cwd=case,check=True,creationflags=flags)
    launch=time.monotonic()
    try:
        result=subprocess.run([exe,'--test',str(root/'Models'),str(case),name],cwd=out,timeout=60,creationflags=flags)
        log=(case/'tests.txt').read_text(encoding="utf-8-sig").splitlines()
        ok=result.returncode==0 and log[-1]=='ALL PASS' and not any(l.startswith(('SKIP','FAIL')) for l in log)
        lines=[l for l in log if l.startswith(('FAIL','SKIP','Scoped UIA',' --->','INFO '))]
    except (subprocess.TimeoutExpired,OSError) as exc:
        ok=False;log=[];lines=[type(exc).__name__]
    entry=dict(case=name,ok=ok,checks=sum(s.startswith('PASS ') for s in log),seconds=round(time.monotonic()-launch,2),details=lines)
    records.append(entry)
    print(name,ok,entry['checks'],' '.join(lines)[:230],flush=True)
    (out/'results.json').write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
sys.exit(0 if all(i['ok'] for i in records) else 1)
