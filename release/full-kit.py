"""Build the portable and full offline kits from pinned public Qwen blobs only."""
from pathlib import Path
import hashlib, json, os, shutil, sys, zipfile

release=Path(__file__).resolve().parent
version='3.5.11'
root=release.parent
dest=root/'dist'/('Sky-'+version)
out=root/'dist'/version
weights=dest/'Qwen'
weights.mkdir(parents=True,exist_ok=True)
modelpath=Path(os.getenv("OLLAMA_MODELS",str(Path.home()/'.ollama/models')))
manifest=(release/'qwen35-4b.json').read_bytes()
assert hashlib.sha256(manifest).hexdigest()=='d8b0f5e9760cd1682034f292d7ef72ec46f432149be0df7574bf2d6e92e38c04'
m=json.loads(manifest)
def digest(file):
    with file.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()
for layer in m['layers']+[m['config']]:
    sha=layer['digest'].split(':')[1]
    name='sha256-'+sha
    dst=weights/name
    if not dst.exists():
        shutil.copyfile(modelpath/'blobs'/name,dst)
    if dst.stat().st_size!=layer['size'] or digest(dst)!=sha:
        raise ValueError(name)
    if layer['mediaType'].endswith('.license'):
        shutil.copyfile(dst,dest/'Qwen-LICENSE.txt')
(weights/'4b').write_bytes(manifest)
if '--stage' in sys.argv:sys.exit(0)
shutil.copyfile(out/'Skydive Setup.exe',dest/'Skydive Setup.exe')
shutil.copyfile(out/'Sky Offline.msi',dest/'Sky Offline.msi')
(dest/'Установка.txt').write_text('''Sky 3.5.11 для Windows x64
Распакуй архив целиком. Запусти Skydive Setup.exe. Папка Qwen должна остаться рядом с ним.
Для диалога и зрения оставь пункт «Локальный ИИ Qwen» включённым. При отсутствии сети отключи загрузку дополнительных компонентов. Для магазинов нужен WebView2.
Если Windows не открывает EXE, запусти Sky Offline.msi. Эта альтернатива устанавливает Sky, речь и движок. Для переноса весов после MSI запусти «Установить модель.cmd» из распакованной папки.
Для повторной загрузки из сети открой «Sky — локальная модель» в Пуске.
''',encoding='utf-8-sig')
(dest/'Установить модель.cmd').write_text('@echo off\n"%LOCALAPPDATA%\\SkydiveLocal\\Sky MSI\\Skydive.exe" --prepare-models "%~dp0Qwen"\n',encoding='ascii')
checks=[]
for name,base in [('Full',dest),('Portable',out/'app')]:
    target=out.parent/f'Sky-{version}-{name}.zip'
    with zipfile.ZipFile(target,'w',allowZip64=True) as z:
        for p in sorted(base.rglob('*')):
            if not p.is_file():continue
            if name=='Full' and p.parent!=weights and p.name not in ['Skydive Setup.exe','Sky Offline.msi','Установка.txt','Qwen-LICENSE.txt','Установить модель.cmd']:continue
            z.write(p,p.relative_to(base).as_posix(),compress_type=zipfile.ZIP_STORED if name=='Full' else zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(target) as z:
        assert z.testzip() is None
        print(name,len(z.namelist()),target.stat().st_size,flush=True)
    checks.append(digest(target)+'  '+target.name)
(out.parent/f'Sky-{version}-SHA256.txt').write_text('\n'.join(checks)+'\n',encoding='ascii')
