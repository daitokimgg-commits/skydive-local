(a=>{
"use strict";
if(window!==top || location.origin!==a.origin || a.url && location.href!==a.url)return {error:'origin'};
const all=(sel,node=document)=>Array.from(node.querySelectorAll(sel));
const clean=s=>(s||'').replace(/\s+/g,' ').trim();
const text=e=>clean(e?.innerText);
const shown=e=>e&&e.isConnected&&e.getClientRects().length&&getComputedStyle(e).visibility==='visible'&&getComputedStyle(e).opacity!=='0'&&!e.closest('[inert],[hidden],[aria-hidden=true]');
const enabled=e=>shown(e)&&!e.matches(':disabled,[aria-disabled=true]')&&getComputedStyle(e).pointerEvents!=='none';
const label=e=>clean(e?.getAttribute('aria-label')||e?.title||text(e));
const controls=(node=document)=>all('button,a[href],[role=button]',node).filter(enabled);
const notice=text(document.body).slice(0,1200);
if(all('iframe[title*="challenge" i],iframe[src*="captcha" i],#captcha,.g-recaptcha,[data-testid=captcha]').some(e=>shown(e)&&e.getBoundingClientRect().height>40) ||
 /не робот|подтвердите,? что вы (?:человек|не робот)|проверяем ваш браузер|пройдите проверку|введите код с картинки|вы не бот|confirm you are human|are you a robot|verify you are human|captcha required/i.test(notice))return {error:'human'};
if(!document.body||document.readyState==='loading')return {error:'loading'};
if(/доступ (?:ограничен|заблокирован)|access denied|доступ к сайту временно закрыт/i.test(notice))return {error:'blocked'};
if(a.kind==='page')return {ok:true};
if(a.kind==='card'){
 if(!window.isSecureContext||!document.hasFocus()||!/^(?:\/(?:checkout|payment|pay|my\/checkout|lk\/basket|order))(?:\/|$)/i.test(location.pathname))return {error:'form'};
 const inputs=all('input[autocomplete]').filter(e=>enabled(e)&&!e.readOnly&&/^(?:text|tel|number)$/.test(e.type)&&/^cc-(number|name|exp|exp-month|exp-year)$/.test(e.autocomplete));
 const pan=inputs.filter(e=>e.autocomplete==='cc-number');
 if(pan.length!==1||!pan[0].form||!inputs.some(e=>e.autocomplete.startsWith('cc-exp')))return {error:'form'};
 const form=pan[0].form;
 if(new URL(form.action).origin!==a.origin||!/^post$/i.test(form.method)||!/(?:оплат|по карте|банковск|номер карты|способ оплаты|card number)/i.test(text(form)))return {error:'form'};
 const fields=inputs.filter(e=>e.form===form);
 for(const e of fields){
  const r=e.getBoundingClientRect();
  if(e.value||!e.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2))||fields.filter(f=>f.autocomplete===e.autocomplete).length!==1)return {error:'form'};
 }
 if(!a.data)return {ok:true};
 const valueSetter=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
 for(const el of fields){
  if(!a.data[el.autocomplete]||!el.isConnected||el.form!==form||new URL(form.action).origin!==a.origin)continue;
  valueSetter.call(el,a.data[el.autocomplete]);
  el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));
 }
 return {ok:pan[0].value.replace(/\D/g,'')===a.data['cc-number']};
}
if(a.kind==='access'||a.kind==='signup'){
 if(a.kind==='access'&&all('input[type=password],input[autocomplete=email],input[type=tel]').some(enabled))return {ok:true,inCart:true};
 const pattern=a.kind==='signup'?/^(?:зарегистрироваться|создать аккаунт|создать учетную запись|create account|sign up)$/i:/^(?:войти|вход|войти в аккаунт|вход или регистрация|аккаунт|sign in|войти или зарегистрироваться)$/i;
 const b=controls().filter(t=>pattern.test(label(t)));
 if(b.length!==1||b[0].form&&all('input[type=checkbox]:required',b[0].form).some(e=>!e.checked))return {error:'manual'};
 return aim(b[0],a.kind);
}
if(a.kind==='login'){
 const fields=all('input[type=password]').filter(enabled);
 if(fields.length!==1||!fields[0].matches(':-webkit-autofill')||fields[0].autocomplete==='new-password'||shown(document.querySelector('input[autocomplete=one-time-code]')))return {error:'login'};
 const b=controls(fields[0].form||document).filter(b=>/^(?:войти|вход|sign in|log in|войти в аккаунт)$/i.test(label(b)));
 if(b.length!==1||fields[0].form&&new URL(fields[0].form.action).origin!==a.origin)return {error:'login'};
 return aim(b[0],'login');
}
if(a.kind==='register'||a.kind==='delivery'){
 if(a.kind==='register'&&!/(?:регистраци|созда(?:ние|ть) аккаунт|создать учетную запись|sign up)/i.test(text(document.body)))return {error:'registration'};
 if(a.kind==='delivery'&&(!/checkout|basket|order|delivery|address|cart/i.test(location.pathname)||!/достав|получатель|адрес|shipping/i.test(notice+text(document.querySelector('main')).slice(0,1200))))return {error:'address'};
 const filled=[],missing=[];
 for(const e of all('input:not([type]),input[type=text],input[type=tel],input[type=email],input[type=search],input[type=number],textarea').filter(enabled)){
  if(e.readOnly||e.form&&new URL(e.form.action).origin!==a.origin)continue;
  const title=clean([e.autocomplete,e.name,e.id,e.placeholder,e.getAttribute('aria-label'),...Array.from(e.labels||[],l=>l.innerText)].join(' ')).toLowerCase();
  if(/карт[аыу]|card|cc-|billing|банков|код|security|cvv|парол|pass|коммент|промо|voucher|otp|поиск товара|search-query|поле поиска|куп[оа]н|payment|оплат|получения денег|подарок|сообщение/i.test(title))continue;
  let key=(/address-level2|город|city/.test(title)?'city':/почтовый индекс|postal-code|zipcode/.test(title)?'zip':/квартир|офис|apartment|address-line2|flat/.test(title)?'apt':/подъезд|entrance/.test(title)?'entry':/этаж|floor/.test(title)?'floor':/^(?:.*\s)?(?:дом|building|house)(?:\s|$)/.test(title)&&!/улиц|street|адрес/.test(title)?'house':/e-mail|email|электронн|почт/.test(title)?'email':/телефон|\btel\b|phone/.test(title)?'phone':/фамили|family-name|lastname/.test(title)&&!/имя/.test(title)?'surname':/отчество|additional-name/.test(title)&&!/имя/.test(title)?'middle':/полное имя|фио|фамилия имя|имя и фамилия|имя получателя|full.?name|^name\b/.test(title)?'name':/имя|first.?name|given-name/.test(title)?'first':/улиц|street|address-line1/.test(title)&&!/дом|адрес/.test(title)?'street':/адрес|address/.test(title)?'address':'');
  if(a.kind==='register'&&(!e.closest('form,[role=dialog]')||!/регистраци|создать аккаунт|войти|sign up/i.test(text(e.closest('form,[role=dialog]')))))continue;
  if(!key||!a.data[key]||filled.includes(key))continue;
  const value=a.data[key];
  if(e.value===value){filled.push(key);continue;}
  if(e.value){missing.push(key);continue;}
  const proto=e instanceof HTMLTextAreaElement?HTMLTextAreaElement.prototype:HTMLInputElement.prototype;
  Object.getOwnPropertyDescriptor(proto,'value').set.call(e,value);
  e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));
  if(e.value===value)filled.push(key);else missing.push(key);
 }
 return {ok:filled.length>0,count:filled.length,conflict:missing.length};
}
const money=/([\d][\d \u00a0\u2009\u202f]*(?:[.,]\d{1,2})?)\s*(?:₽|руб\.?(?![а-я]))/gi;
const amounts=t=>Array.from(t.matchAll(money),m=>Number(m[1].replace(/\s/g,'').replace(',','.'))).filter(n=>Number.isFinite(n)&&n>0&&n<1e9);
const same=link=>link&&link.origin===location.origin&&link.pathname.startsWith(a.prefix)&&!link.username&&!link.password;
const pay=/^(?:оплатить(?: заказ| покупку)?|купить сейчас|оплатить онлайн|подтвердить (?:заказ|покупку)|заказать|оформить заказ|place order|pay now|pay|buy now)(?:\s+(?:за\s*)?[\d .,]+(?:₽|руб\.?))?$/i;
const add=/^(?:\+? ?в корзину|добавить (?:товар )?в корзину|добавить|положить в корзину|add to cart)$/i;
const hasCart=node=>controls(node).some(b=>/^(?:ношу |уже )?(?:в корзине|перейти в корзину|добавлено в корзину|увеличить количество)/i.test(label(b)));
function aim(e,key,meta={}){
 if(!e||!enabled(e))return {error:'missing'};
 if(e.tagName==='A'&&e.origin!==location.origin)return {error:'origin'};
 if(e.form&&new URL(e.form.action).origin!==location.origin)return {error:'origin'};
 const sig=JSON.stringify([location.href,key,label(e),e.tagName,e.id,e.href||'',e.form?.action||'',meta]);
 if(!a.commit)e.scrollIntoView({block:'center',inline:'center',behavior:'instant'});
 const r=e.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
 const topEl=document.elementFromPoint(x,y);
 if(!topEl||!e.contains(topEl)||x<0||y<0||x>=innerWidth||y>=innerHeight)return {error:'obscured'};
 if(a.commit){
    if(sig!==a.sig||Math.abs(a.x-x)>2||Math.abs(a.y-y)>2||document.visibilityState!=='visible')return {error:'changed'};
    e.click();return {ok:true,clicked:true};
 }
 return {ok:true,x,y,dpr:devicePixelRatio,sig,...meta};
}
function review(node){
 const labelOf=e=>clean((e.getAttribute('aria-label')||'')+' '+(e.title||'')+' '+text(e));
 const pick=(pattern,scope)=>all(pattern,scope).find(shown);
 const sellerZone=pick('[data-seller],[data-widget*=ellerInfo],[data-widget=webCurrentSeller],[data-auto*=seller-info],[data-zone-name=businessInfo],[class*=sellerInfo],[class*=seller-info],[class*=seller-card]',node);
 const sellerLink=all('a[href]',sellerZone||node).find(l=>shown(l)&&l.origin===location.origin&&/^\/(?:seller|supplier|shop|business|brands\/seller)\//i.test(l.pathname));
 let vendor=clean(sellerZone?.getAttribute('data-seller')||labelSafe(sellerLink)||text(pick('[data-seller-name],[class*=sellerName],[class*=seller-name]',sellerZone||node))).slice(0,84);
 function labelSafe(e){return e?label(e):'';}
 function score(s){const hit=s.match(/(?:^|[^\d.,])([1-4][.,]\d{1,2}|5[.,]0{1,2}|[1-5](?=\s*(?:\/\s*5|из 5|★)))(?=$|[\s\/★·,])/);return hit?Number(hit[1].replace(',','.')):0;}
 function votes(s){const hit=s.match(/(\d{1,3}(?:[ ]?\d{3})*)\s*(?:оцен|отзыв|голос|reviews?)/i);return hit?Number(hit[1].replace(/\s/g,'')):0;}
 const vTexts=sellerZone?labelOf(sellerZone):'';
 const specific=pick('[data-seller-rating],[class*=sellerRating],[class*=seller-rating],[aria-label*="ейтинг продавца"]',sellerZone||node);
 const sellerRating=specific?score(labelOf(specific)):score(vTexts.match(/(?:рейтинг продавца|оценка магазина|рейтинг магазина)[^\d]{0,20}\d[.,]\d{1,2}/i)?.[0]||'');
 const productZone=all('[data-product-rating],[itemprop=aggregateRating],[data-widget=webReviewProductScore],[class*=productRating],[class*=product-card__rating],[aria-label*="ейтинг товара"],[data-auto=rating], [class*=rating], [class*=Rating]',node).find(e=>shown(e)&&!sellerZone?.contains(e)&&!e.matches('[data-seller-rating],[class*=sellerRating],[class*=seller-rating]')&&score(labelOf(e)));
 let itemRating=productZone?score(labelOf(productZone)):0;
 let itemVotes=productZone?votes(labelOf(productZone))||votes(text(productZone.parentElement)):0;
 if(!itemRating&&!sellerZone&&node!==document.body){let near=text(node).match(/\b[1-5][.,]\d{1,2}\s*[· ]*\d[\d ]*\s*(?:оцен|отзыв)/i);if(near){itemRating=score(near[0]);itemVotes=votes(near[0]);}}
 const sellerVotes=votes(vTexts);
 return {seller:vendor,sellerRating,sellerVotes,itemRating,itemVotes,verifiedSeller:/документы (?:магазина )?проверены|проверенный продавец|информация о продавце проверена/i.test(vTexts),legal:(vTexts.match(/(?:ИНН\s*\d{10,12}|ОГРН(?:ИП)?\s*\d{13,15})/i)?.[0]||'')};
}
if(a.kind==='review')return {ok:true,...review(document.body)};
function product(node,bestLink){
 let titles=all('[data-auto=snippet-title],[itemprop=name],.product-card__name,h3,h2,[data-name="title"]',node).map(text);
 titles.push(...[bestLink,...all('a[href]',node).filter(l=>same(l)&&l.pathname===bestLink.pathname)].flatMap(l=>[l.title,l.getAttribute('aria-label'),l.querySelector('img')?.alt,text(l)]));
 let name=titles.filter(t=>t&&t.length>=3&&t.length<=225&&!amounts(t).length&&!/^(?:вау-цены|хит продаж|скидк|распродажа|реклама|завтра|сегодня|послезавтра|спонсор)/i.test(t)).sort((x,y)=>y.length-x.length)[0];
 if(!name)return null;
 const prices=all('span,b,strong,ins,div,p',node).filter(e=>shown(e)&&!e.closest('del,s,strike,[class*=old-price],[class*=oldPrice]')&&!getComputedStyle(e).textDecorationLine.includes('line-through')&&!/(?:плат[её]ж|рассрочк|в месяц|\/мес|частями|долями|за 2 недели)/i.test(text(e.parentElement).length<76?text(e.parentElement):text(e))&&e.childElementCount<=1&&text(e).length<55&&amounts(text(e)).length&&!/(рассрочк|мес|платеж|частями|кешбэк|балл|скидка|выгода)/i.test(text(e))).flatMap(e=>amounts(text(e)));
 const discounted=/(?:с картой|с wb кошельком|по карте|по озон карте|цена с картой|яндекс пэй|с кошельком)/i.test(text(node));
 const normal=discounted&&text(node).match(/([\d   ]+)\s*₽\s*(?:без (?:карты|кошелька)|обычн\w* цен\w*)/i);
 const regular=normal?amounts(normal[0])[0]:0;
 const conditional=discounted&&!regular;
 const price=regular||prices[0]||0;
 if(!price)return null;
 let buttons=controls(node).filter(b=>add.test(label(b))||
    (a.origin==='https://www.wildberries.ru'&&b.matches('a.j-add-to-basket,a[class*=cartButton]')&&b.pathname==='/lk/basket')||
    (a.origin==='https://www.ozon.ru'&&b.tagName==='BUTTON'&&b.querySelector('svg')&&/^(?:сегодня|завтра|послезавтра|через \d+ (?:часа?|минут)|\d{1,2} [а-я]{3,8})$/i.test(label(b))));
 const item={url:bestLink.href,title:clean(name).slice(0,210),price,conditional,...review(node),inCart:hasCart(node),canAdd:buttons.length===1};
 return {item,button:buttons[0],link:bestLink};
}
if(a.kind==='detail'||a.kind==='detailAdded'){
    const original=new URL(a.item.url);
    if(original.origin!==location.origin||original.pathname!==location.pathname)return {error:'changed'};
    const area=document.querySelector('main')||document.body;
    const heading=all('h1',area).filter(shown);
    const key=t=>clean(t).toLowerCase().replace(/ё/g,'е').replace(/[^a-zа-я0-9]/g,'');
    if(heading.length!==1||key(text(heading[0]))!==key(a.item.title))return {error:'missing'};
    const root=area.querySelector('[data-widget=webAddToCart], [data-auto=buybox], [data-zone-name=buybox],.product-page__aside,[data-sky-offer]')||area;
    if(all('select:required,:invalid,[aria-invalid=true]',root).some(shown)||/выберите (размер|вариант|цвет)|нет в наличии|распродан/i.test(text(root).slice(0,600)))return {error:'manual'};
    const block=root.closest('aside,[data-widget=webSale],.product-page__aside,[data-sky-offer]')||root;
    if(hasCart(root))return {ok:true,inCart:true};
    if(a.kind==='detailAdded')return {ok:false};
    const priceScope=all('[data-widget=webPrice],[data-auto=price],.price-block,[data-sky-price]',area).filter(shown);
    const region=priceScope.length===1?priceScope[0]:block;
    const full=text(region);
    const price=[...new Set(amounts(full))];
    if(price.length!==1||price[0]!==a.item.price||/рассрочк|мес\.|частями|плат[её]ж/i.test(full))return {error:'changed'};
    const conditional=/с картой|по карте|с кошельком|по озон карте|яндекс пэй/i.test(full);
    if(conditional!==a.item.conditional)return {error:'changed'};
    const vendor=review(area).seller;
    if(a.item.seller&&key(a.item.seller)!==key(vendor))return {error:'changed'};
    const buttons=controls(root).filter(e=>add.test(label(e))&&!e.closest('article,[data-auto=snippet],[data-product-id]'));
    if(buttons.length!==1)return {error:'missing'};
    return aim(buttons[0],a.kind,{sku:original.pathname,title:text(heading[0]),price:price[0],vendor,conditional});
}
if(/^(?:search|add|added|product)$/.test(a.kind)){
 const products=new Map();
 for(const l of all('a[href]').filter(l=>same(l)&&shown(l)).slice(0,420)){
   if(products.has(l.pathname))continue;
   let node=l.closest('article,[data-index],[data-auto=snippet],[data-product-id],.product-card,[data-sku]');
   if(!node||!amounts(text(node)).length)node=l.parentElement;
   for(let j=0;node&&j<7&&node!==document.body;j++,node=node.parentElement){
     if(all('a[href]',node).some(t=>same(t)&&t.pathname!==l.pathname))break;
     if(!amounts(text(node)).length)continue;
     const p=product(node,l);if(!p)continue;
     products.set(l.pathname,p);
     if(p.item.canAdd||p.item.inCart||node.tagName==='ARTICLE')break;
   }
   if(products.size>=68)break;
 }
 if(a.kind==='search')return {ok:true,items:[...products.values()].map(p=>p.item)};
 const p=products.get(new URL(a.item.url).pathname);
 if(!p||new URL(p.item.url).origin!==new URL(a.item.url).origin||p.item.title!==a.item.title)return {error:'missing'};
 if(p.item.price!==a.item.price||p.item.seller!==a.item.seller||p.item.conditional!==a.item.conditional)return {error:'changed'};
 if(p.item.inCart)return {ok:true,inCart:true};
 if(a.kind==='added')return {ok:false};
 if(a.kind==='product')return aim(p.link,a.kind,p.item);
 return aim(p.button,a.kind,p.item);
}
if(a.kind==='checkout'){
 const buttons=controls().filter(b=>/^(?:перейти к оформлению(?: заказа)?|перейти к заказу|к оформлению|продолжить оформление|перейти к доставке|выбрать способ доставки|proceed to checkout)$/i.test(label(b)));
 return buttons.length===1?aim(buttons[0],a.kind):{error:'manual'};
}
if(a.kind==='payment'){
 const buttons=controls().filter(b=>pay.test(label(b)));
 if(buttons.length!==1)return {error:'multiple'};
 const button=buttons[0];
 const totals=[...new Set(all('span,div,strong,p,section,dt,li,tr',document).filter(e=>shown(e)&&text(e).length<85&&/^(?:итого(?: к оплате)?|к оплате|всего к оплате|сумма заказа|итоговая сумма|итог|order total|total)\s*[:\-]?\s*[\d .,]+(?:₽|руб\.?)$/i.test(text(e))).flatMap(e=>amounts(text(e))).concat(amounts(label(button))))];
 if(totals.length!==1)return {error:'total'};
 const goods=[...new Set(all('[data-auto=snippet-title],.product-card__name,[itemprop=name],[data-product-name],a[href]',document).filter(l=>shown(l)&&(l.tagName!=='A'||same(l))).map(l=>text(l)||l.getAttribute('data-product-name')||l.querySelector('img')?.alt).filter(n=>n&&n.length>2&&n.length<140&&!amounts(n).length))].slice(0,12);
 if(!goods.length)return {error:'goods'};
 return aim(button,'pay',{total:totals[0],goods,action:label(button),...review(document.body)});
}
return {error:'operation'};
})
