"""Build a narrow navigation dictionary from labelled public DOM controls.
Run --collect to refresh the observations, then run with no options to fit.
No screenshots, input values, cookies, user history or page scripts are used.
"""
import json
import re
import sys
from pathlib import Path
from collections import Counter
from urllib.parse import urlparse
from concurrent.futures import ThreadPoolExecutor

base = Path(__file__).resolve().parent
sample = base / "site_controls.json"
model = base.parent / "Skydive" / "SiteNav.json"
urls = [
    "https://www.python.org/", "https://docs.python.org/3/", "https://pypi.org/",
    "https://developer.mozilla.org/en-US/", "https://developer.mozilla.org/ru/",
    "https://www.wikipedia.org/", "https://ru.wikipedia.org/wiki/Заглавная_страница",
    "https://www.rust-lang.org/", "https://www.rust-lang.org/ru/",
    "https://www.djangoproject.com/", "https://www.w3.org/", "https://www.mozilla.org/en-US/",
    "https://www.npmjs.com/", "https://nodejs.org/en", "https://www.php.net/",
    "https://habr.com/ru/articles/", "https://www.khanacademy.org/", "https://www.openstreetmap.org/",
    "https://learn.microsoft.com/ru-ru/", "https://www.gnu.org/", "https://www.libreoffice.org/",
    "https://www.postgresql.org/", "https://www.sqlite.org/", "https://www.blender.org/",
]

def collect(url):
    from bs4 import BeautifulSoup
    import requests
    try:
        r = requests.get(url, headers={"User-Agent":"Skydive-UI-Examples/3.2 (public navigation labels)"},
                         timeout=12)
        r.raise_for_status()
        soup = BeautifulSoup(r.content,"html.parser")
        if soup.select_one("#captcha, .g-recaptcha, iframe[src*=captcha]"): return None
        controls = []
        for e in soup.select("button, a[href], summary, [role=button], [role=tab], input[type=submit]"):
            if e.has_attr("disabled") or e.find_parent(["template","noscript"]): continue
            refs = [soup.find(id=x) for x in e.get("aria-labelledby","").split()]
            name = " ".join(x.get_text(" ",strip=True) for x in refs if x)
            name = name or e.get("aria-label") or e.get("title") or e.get_text(" ",strip=True) or (e.get("value") if e.name=="input" else "")
            name = " ".join((name or "").split()).lower()
            if not name or len(name)>46 or not re.fullmatch(r"[a-zа-яё \-…/]+",name): continue
            if re.search(r"login|sign|log in|account|buy|download|register|войти|регист|скачать|accept|cookie",name): continue
            if re.search(r"\b(?:menu|nav|navigation|help|search|docs|documentation|about|community|news|blog|events|support|tutorial|learn|home|next|previous|settings|language|languages|меню|поиск|найти|помощь|справка|настройки|документация|новости|статьи|блог|сообщество|язык|главная)\b",name):
                controls.append(name)
        return {"host":urlparse(r.url).hostname,"path":urlparse(r.url).path,"labels":sorted(set(controls))}
    except Exception as e:
        print(urlparse(url).hostname, type(e).__name__)
        return None

if "--collect" in sys.argv:
    with ThreadPoolExecutor(max_workers=4) as pool:
        rows=[r for r in pool.map(collect,urls) if r and r["labels"]]
    if len(rows)<6: raise RuntimeError("Too few public pages reached. Kept the previous dataset.")
    sample.write_text(json.dumps(rows,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(len(rows), "pages",sum(len(r['labels']) for r in rows),"labels")


# Supervised intent labels for navigation only. Other controls are negatives.
groups = {
  "поиск":"поиск|найти|search|search docs|search page|submit this search",
  "меню":"главное меню|menu|toggle menu|toggle navigation|toggle navigation menu|view menu",
  "помощь":"help|get help|getting help|getting help faq|product help",
  "документация":"документация|docs|documentation|official documentation|python documentation|django documentation|pypi documentation",
  "сообщество":"сообщество|community|mdn community|global postgresql community|inside the django community",
  "главная":"home|php home",
  "события":"events|browse events|python events",
  "новости":"news|more news",
  "блог":"блог|blog|read our blog|pypi blog|hacks blog",
  "язык":"all languages|change language|choose language|other languages|select language|read wikipedia in your language",
  "о сайте":"about|about us|about django|about gnu|about mdn|about mozilla|about postgresql|about this site",
  "обучение":"learn|tutorial|a simple tutorial",
  "поддержка":"support",
  "статьи":"статьи",
}
truth={s:k for k,v in groups.items() for s in v.split("|")}
rows=json.loads(sample.read_text(encoding="utf-8"))
data=[(row["host"],s,truth.get(s,"-")) for row in rows for s in row["labels"]]
def fit(rows):
    # Multiclass perceptron with word, character trigram and full label features.
    # Compile its predictions to a bounded vocabulary for use in WebView2.
    import random
    weights={k:Counter() for k in ["-",*groups]}
    def features(s):
        return ["bias", "="+s]*2+["w:"+x for x in s.split()]+[s[i:i+3] for i in range(len(s)-2)]
    def predict(s):
        f=features(s)
        scores={k:sum(w[t] for t in f) for k,w in weights.items()}
        return max(scores,key=scores.get)
    rng=random.Random(32)
    rows=list(rows)
    for _ in range(40):
        rng.shuffle(rows)
        errors=0
        for _,s,y in rows:
            guess=predict(s)
            if guess!=y:
                f=features(s)
                weights[y].update(f)
                weights[guess].subtract(f)
                errors+=1
        if not errors: break
    return predict

test={"www.postgresql.org","www.php.net","www.libreoffice.org","www.sqlite.org","www.openstreetmap.org"}
train=[r for r in data if r[0] not in test]
check=[r for r in data if r[0] in test]
predict=fit(train)
hits=sum(predict(s)==y for _,s,y in check)
print("Withheld hosts",len(test),"correct including rejection",hits,"/",len(check))
print("Positives correct",sum(predict(s)==y for _,s,y in check if y!="-"),"/",sum(y!="-" for _,s,y in check))
print("Incorrect positive labels",sum(predict(s) not in ("-",y) for _,s,y in check))
predict=fit(data)
labels={}
for host,s,y in sorted(data):
    guess=predict(s)
    if guess=="-" or guess!=truth.get(s):continue
    labels.setdefault(guess,[])
    if s not in labels[guess]:labels[guess].append(s)
print("Compiled",len(labels),"classes",sum(map(len,labels.values())),"reviewed labels")
model.write_text(json.dumps(labels,indent=2,ensure_ascii=False,sort_keys=True)+"\n",encoding="utf-8")
