"""Train a small product classifier and a nearest-example title index, offline."""
import json, random, re
from collections import Counter
from pathlib import Path
from urllib.parse import urlparse
root=Path(__file__).resolve().parent
data=json.loads((root/"catalog_examples.json").read_text(encoding="utf-8"))
products=data["products"]

def features(text):
    words=re.findall(r"[a-zа-я0-9]+",text.lower().replace("ё","е"))
    return [w for w in set(words) if len(w)>2]+["^"+w[:5] for w in set(words[:4]) if len(w)>4]

def train(examples):
    # Sparse averaged multiclass perceptron. Whole tokens and initial category stems.
    classes=sorted({y for y,_,_ in examples})
    weights={k:Counter() for k in classes}
    total={k:Counter() for k in classes}
    rng=random.Random(320)
    for _ in range(12):
        rng.shuffle(examples)
        for label,title,_ in examples:
            f=features(title)
            pred=max(classes,key=lambda k:sum(weights[k][x] for x in f))
            if pred!=label:
                weights[label].update(f)
                weights[pred].subtract(f)
            for k in classes:total[k].update(weights[k])
    return {k:{w:round(t*100/(12*len(examples))) for w,t in sorted(v.items()) if t} for k,v in total.items()}

def classify(model,title):
    f=features(title)
    scores={k:sum(v.get(t,0) for t in f) for k,v in model.items()}
    return max(scores,key=scores.get)

# Do not split identical product labels across the test boundary.
held={s.lower() for _,s,_ in products[::5]}
training=[p for p in products if p[1].lower() not in held]
validation=[p for p in products if p[1].lower() in held]
model=train(training)
print("products",len(products),"held out",len(validation),"correct",sum(classify(model,s)==y for y,s,_ in validation))
aliases={
 "Дюна":["Dune"],"Дюна: Часть вторая":["Дюна 2","Дюна часть 2","Dune Part Two"],
 "Солярис":["Solaris"],"Матрица":["The Matrix"],"Интерстеллар":["Interstellar","интерстелар"],
 "Бегущий по лезвию 2049":["Blade Runner 2049"],"Бегущий по лезвию":["Blade Runner"],
 "Особое мнение":["Minority Report"]
}
anime={
 "Атака титанов":["Attack on Titan","Shingeki no Kyojin","атака титана","атака на титанов"],
 "Человек-бензопила":["Chainsaw Man","человек бензопила"],
 "Ванпанчмен":["One Punch Man","ван панч мен","ванпанчмэн"],
 "Ван-Пис":["One Piece","ван пис","уан пис"],
 "Клинок, рассекающий демонов":["Demon Slayer","Kimetsu no Yaiba","клинок рассекающий демонов"],
 "Наруто":["Naruto"],"Стальной алхимик":["Fullmetal Alchemist"],
 "Блич":["Bleach"],"Магическая битва":["Jujutsu Kaisen","дзюдзюцу кайсен"],
 "Черный клевер":["Black Clover"],"Твое имя":["Your Name","Kimi no Na wa"],
 "Унесённые призраками":["Spirited Away"],"Мой сосед Тоторо":["My Neighbor Totoro"]
}
def key(s):return re.sub(r"[\W_]+","",s.lower().replace("ё","е"))
index={}
cards=[]
for title,year,url in data["titles"]:
    assert urlparse(url).hostname=="wink.ru" and str(year) in url
    names=[title]+anime.get(title,aliases.get(title,[]))
    for alias in names:
        assert index.setdefault(key(alias),title)==title
    cards.append(dict(Name=title,Year=year,Url=url,Anime=title in anime,Series="/series/" in url,Aliases=names))
print("cinema",len(cards),"entries",len(index),"distinct title keys",sum(x["Anime"] for x in cards),"anime")
output={"Weights":train(products.copy()),"Cards":cards}
(root.parent/"Skydive"/"CatalogData.json").write_text(json.dumps(output,ensure_ascii=False,indent=1)+"\n",encoding="utf-8")
