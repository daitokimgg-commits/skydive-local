'use strict';
// This file is shared by the service worker and the extension's own popup.
const SkyRules = (() => {
  const clean = (s,n=140) => String(s??'').replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g,' ').replace(/\s+/g,' ').trim().slice(0,n);
  const protectedHost = /(^|\.)(?:localhost|local|internal|onion|lan|home|invalid|accounts?|login|auth|oauth|pay|wallet|payments?|bank|onlinebank|paypal|stripe|sberbank|sber|gosuslugi|tbank|tinkoff|alfabank|vtb|bankofamerica|mail|webmail|passwords)(\.|$)/i;
  function site(value) {
    try {
      const u=new URL(value);
      if(u.protocol!=='https:' || u.port || u.username || u.password ||
         !/^(?:[a-z0-9][a-z0-9-]*\.)+[a-z]{2,36}$/i.test(u.hostname) ||
         protectedHost.test(u.hostname) || /(^|\.)xn--/i.test(u.hostname)) return '';
      return u.origin;
    } catch {return '';}
  }
  const risky=/(?:^|[/.?&=:_\s-])(?:auth|sign[ -]?(?:in|up|out)|register|login|logout|exit|payment|pay|cart|basket|checkout|order|buy|download|subscribe|account|settings|password|profile|credential|authorize|oauth|token|key|secret|session|code|confirm|delete|remove|send|upload|purchase|action|redirect|logout|recover|reset|add|next_url|return_url|edit|transaction|callback|transfer|install)(?:$|[/.?&=:_\s-])/i;
  function safePage(raw) {
    if(!site(raw))return false;
    try {
      const u=new URL(raw);
      const path=decodeURIComponent(u.pathname+u.search+u.hash);
      return path.length<=2000 && !risky.test(path) && !/[\u0000-\u001f\\]|%[0-9a-f]{2}|https?:\/\/|(?:\.exe|\.msi|\.ps1|\.js|\.zip|\.cmd|\.scr|\.bat|\.iso|\.dll|\.vbs|\.apk|\.dmg)(?:[?#]|$)/i.test(path);
    } catch {return false;}
  }
  function cleanLink(raw) {
    if(!safePage(raw))return '';
    const u=new URL(raw);
    u.hash='';
    for(const k of [...u.searchParams.keys()])if(/^(?:utm_.+|gclid|fbclid|yclid|ymclid|mc_cid|mc_eid|_ga|referrer|ref_src|ref_url|ref|igshid|srsltid|tracking|source)$/i.test(k))u.searchParams.delete(k);
    if(/[^\s]+@[^\s]+|[a-zA-Z0-9_\-]{36,}|(?:\d\D*){15,}/.test(decodeURIComponent(u.href)))return '';
    return u.href;
  }
  const providers=[
    ['product',['ozon.ru','www.ozon.ru'],'/search/','text'],
    ['product',['www.wildberries.ru','wildberries.ru'],'/catalog/0/search.aspx','search'],
    ['product',['market.yandex.ru'],'/search','text'],
    ['product',['www.dns-shop.ru'],'/search/','q'],
    ['product',['www.mvideo.ru'],'/product-list-page','q'],
    ['product',['www.citilink.ru'],'/search/','text'],
    ['product',['www.ebay.com'],'/sch/i.html','_nkw'],
    ['product',['www.amazon.com'],'/s','k'],
    ['product',['www.bestbuy.com'],'/site/searchpage.jsp','st'],
    ['product',['www.chitai-gorod.ru'],'/search','phrase'],
    ['product',['www.ikea.com'],'/us/en/search/','q'],
    ['product',['www.lego.com'],'/en-us/search','q'],
    ['product',['store.steampowered.com'],'/search/','term'],
    ['film',['www.kinopoisk.ru','kinopoisk.ru'],'/index.php','kp_query'],
    ['film',['www.ivi.ru'],'/search','q'],
    ['film',['www.imdb.com'],'/find/','q'],
    ['film',['www.themoviedb.org'],'/search','query'],
    ['film',['www.justwatch.com'],'/ru/поиск','q'],
    ['anime',['shikimori.one','shikimori.me'],'/animes','search'],
    ['anime',['myanimelist.net'],'/anime.php','q'],
    ['anime',['anilist.co'],'/search/anime','search'],
    ['anime',['www.crunchyroll.com'],'/search','q'],
    ['site',['www.youtube.com'],'/results','search_query'],
    ['site',['ru.wikipedia.org','en.wikipedia.org'],'/w/index.php','search'],
    ['site',['www.google.com'],'/search','q'],
    ['site',['yandex.ru'],'/search/','text']
  ];
  function profile(origin) {
    const host=new URL(origin).hostname;
    return providers.find(r=>r[1].includes(host));
  }
  function search(origin,kind,text) {
    if(!site(origin)||!text?.trim()||text.length>160)return '';
    const spec=profile(origin);
    if(!spec||kind!=='site'&&kind!==spec[0])return '';
    const u=new URL(spec[2],origin);
    u.searchParams.set(spec[3],text.trim());
    return safePage(u.href)?u.href:'';
  }
  function tokens(t) {
    return clean(t,240).toLowerCase().replaceAll('ё','е').match(/[\p{L}\d]+/gu)||[];
  }
  function modelTokens(value) {
    // Match G-102, G102 and G 102, without accepting G1020 or 16 GB as 16 TB.
    const normalized=clean(value,320).normalize('NFKC').toLowerCase()
      .replace(/мыш(?:ку|ка|ки|ь|и)(?=\s|$)/gu,'мышь').replace(/клавиатур[уаы](?=\s|$)/gu,'клавиатура')
      .replace(/(?:логитек|лоджитеч)/gu,'logitech').replace(/эйрподс|аирподс/gu,'airpods').replace(/плейстейшн/gu,'playstation')
      .replace(/айфон(?:а|ы)?/gu,'iphone').replace(/логитеч|лоджитек/gu,'logitech')
      .replace(/самсунг/gu,'samsung').replace(/сяоми/gu,'xiaomi')
      .replace(/гб/gu,'gb').replace(/тб/gu,'tb');
    return tokens(normalized).flatMap(w=>w.match(/[\p{L}]+|\d+/gu)||[]);
  }
  function shopping(value,limit=0){
    let hint=clean(value,110).replace(/^(?:сравни(?: цены)?(?: на)?|найди(?: товар)?|покажи(?: цены)?(?: на)?|купить)\s+/iu,'');
    const m=hint.match(/\s+(?:до|не дороже|дешевле|максимум)\s*(\d[\d ]{0,10}(?:[.,]\d{1,2})?)\s*(тыс(?:яч[иу]?)?\.?|к|k)?\s*(?:₽|руб(?:лей|\.)?)?$/iu);
    if(m){
      const amount=Number(m[1].replaceAll(' ','').replace(',','.'))*(m[2]?1000:1);
      if(amount>0&&amount<=100000000){limit=limit>0?Math.min(limit,amount):amount;hint=hint.slice(0,m.index).trim();}
    }
    return {hint,limit};
  }
  function prices(label) {
    const matches=String(label).replace(/(\d{1,3})[.,](\d{3})(?=\s*(?:₽|руб|RUB))/giu,'$1 $2').replace(/[\u202f\u00a0\u2009\u2007]/g,' ').replace(/ +/g,' ').matchAll(/(?:^|[^\d.,])(\d{1,3}(?: \d{3})+|\d{1,8})(?:[,.](\d{1,2}))?\s*(?:₽|руб(?:\.|лей|ля|ль)?|RUB)(?![а-яa-z])/giu);
    return [...new Set([...matches].map(m=>Number(m[1].replaceAll(' ','')+'.'+(m[2]||0))).filter(x=>x>0&&x<=100000000))];
  }
  // Do not infer price from a card containing several prices, old prices or instalments.
  function rank(items,kind,query,limit=0) {
    const product=kind==='product';
    if(product)({hint:query,limit}=shopping(query,limit));
    const words=product?modelTokens(query):tokens(query),rows=[],used=new Set();
    if(!words.length)return [];
    for(const item of items) {
      if(item.role!=='link'||!item.url)continue;
      const name=product?modelTokens(item.label):tokens(item.label);
      if(!words.every(w=>name.includes(w)))continue;
      if(kind==='product'&&/(?:реклама|sponsored|в месяц|рассрочк|в кредит|частями|\/мес)/iu.test(item.detail||item.label))continue;
      if(product&&/(?:аксессуары|чехол|стекло для|плёнка для|кабель для|коврик для|запчасти для|зарядка для)/iu.test(item.label)&&!/(?:аксессуар|чехол|стекло|плёнк|кабель|коврик|запчаст|зарядк)/iu.test(query))continue;
      const values=prices(item.detail||item.label);
      const price=values.length===1?values[0]:null;
      if(limit>0&&(!price||price>limit))continue;
      if(used.has(item.url))continue;
      used.add(item.url);
      rows.push({...item,price,score:name.length-words.length});
    }
    return rows.sort((a,b)=>kind==='product'?(a.price??Infinity)-(b.price??Infinity)||a.score-b.score:a.score-b.score);
  }
  return {site,safePage,cleanLink,clean,search,profile,rank,tokens,prices,shopping};
})();
