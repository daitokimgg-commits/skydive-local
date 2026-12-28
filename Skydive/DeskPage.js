(a=>{
"use strict";
if(window!==top||location.href!==a.url||!window.isSecureContext)return {error:'changed'};
const list=(s,e=document)=>Array.from(e.querySelectorAll(s));
const clean=s=>(s||'').trim().replace(/\s+/g,' ');
const visible=e=>e.isConnected&&e.getClientRects().length&&e.getBoundingClientRect().width>1&&e.getBoundingClientRect().height>1&&getComputedStyle(e).visibility==='visible'&&getComputedStyle(e).pointerEvents!=='none'&&getComputedStyle(e).opacity!=='0'&&!e.closest('[inert],[hidden],[aria-hidden=true],[aria-disabled=true]')&&!e.matches(':disabled,[aria-disabled=true]');
const named=e=>clean((e.getAttribute('aria-labelledby')||'').split(/\s+/).filter(Boolean).map(id=>document.getElementById(id)?.textContent).join(' '));
const caption=e=>clean(e.tagName==='INPUT'?(/^(submit|button)$/.test(e.type)?e.value:''):e.innerText);
const text=e=>named(e)||clean(e.getAttribute('aria-label')||caption(e)||e.title||e.querySelector('img')?.alt||e.querySelector('svg title')?.textContent);
const hints=e=>{
 const bag=[e.getAttribute('data-tooltip'),e.getAttribute('aria-description'),e.getAttribute('data-testid'),e.id];
 for(const el of [e,...list('svg,use,i,img,[data-icon],[data-lucide]',e).slice(0,6)]){
  const href=el.tagName.toLowerCase()==='use'?(el.getAttribute('href')||el.getAttribute('xlink:href')||''):'';
  bag.push(el.getAttribute('data-icon'),el.getAttribute('data-lucide'),el.getAttribute('aria-label'),el.getAttribute('title'),href.split('#').at(-1));
  for(const name of el.classList)if(/^(?:fa[srb]?|bi|icon|ico|mdi|lucide|ri|button|btn|material-symbols)[-_]/i.test(name))bag.push(name);
 }
 return bag.filter(t=>t&&t.length<140).map(t=>t.replace(/^(?:(?:icon|ico|action|button|btn|toolbar|svg|symbol|fa[srb]?|mdi|lucide|material-symbols|ri|bi)[-_])+/i,'').replace(/[-_](?:btn|button|icon|outline|fill|solid|line|outlined)$/i,''));
};
const key=s=>clean(s).toLowerCase().replace(/ё/g,'е').replace(/[^a-zа-я0-9]/g,'');
const field=e=>[e.name,e.id,e.placeholder,e.getAttribute('aria-label'),...Array.from(e.labels||[],l=>l.innerText)].join(' ').toLowerCase();
const risk=/оплат|корзин|купить|заказ|удали|отправ|оформи|оформлен|подтверд|принять|соглас|подпис|вход|войти|регист|отключ|скачать|установ|авториз|платеж|платёж|удален|разрешить|подарить|логин|выйти|login|sign.?in|log.?in|log.?out|pay|cart|accept|subscribe|delete|remove|confirm|checkout|purchase|order|buy|send|verify|register|download|install/i;
if(list('iframe[src*=captcha i],iframe[title*=challenge i],[data-sitekey],.g-recaptcha,#captcha').some(visible)||/не робот|вы человек|пройдите проверку|проверяем ваш браузер|are you human/i.test(document.body?.innerText.slice(0,600)||''))return {error:'human'};
if(list('input[type=password],input[autocomplete^=cc-],input[autocomplete=one-time-code]').some(visible)||/\/(checkout|auth|payment|order|cart|login|signin|register|transfer)(\/|$)/i.test(location.pathname))return {error:'protected'};
const region=({header:'header,[role=banner]',footer:'footer,[role=contentinfo]',nav:'nav,[role=navigation],[role=menu]',aside:'aside,[role=complementary]',main:'main,[role=main]',dialog:'dialog,[role=dialog]'})[a.scope];
const modal=list('dialog[open],[role=dialog][aria-modal=true]').filter(visible);
const inScope=e=>(!region||e.closest(region))&&(!modal.length||modal.some(m=>m.contains(e)));
const links=list('a[href],button,input[type=button],input[type=submit],[role=button],[role=tab],[role=link],summary,[role=menuitem]').filter(e=>visible(e)&&inScope(e));
const safe=e=>{
    if(!visible(e)||!inScope(e)||risk.test([text(e),caption(e),e.title,e.name,e.getAttribute('aria-label'),e.getAttribute('formaction')].join(' '))||hints(e).some(t=>risk.test(t)))return false;
    if(e.form&&(new URL(e.form.action).origin!==location.origin||risk.test(e.form.action)))return false;
if(e.form&&e.type==='submit'&&(a.mode!=='search'||e.form.method!=='get'||e.hasAttribute('formmethod')||e.hasAttribute('formaction')))return false;
if(e.closest('a[href]')&&e.closest('a[href]')!==e)return false;
    if(e.tagName==='A'&&(e.origin!==location.origin||e.download||risk.test(e.pathname)||e.hasAttribute('download')))return false;
    return true;
};
let chosen,values=[],label='';
if(a.mode==='inventory'){
const names=Array.from(new Set(links.filter(safe).map(text).filter(s=>s&&s.length<=42&&!/[\d@]{4}|https?:|@/.test(s)))).slice(0,10);
return names.length?{ok:true,label:names.join(' · ')}:{error:'missing'};
}
if(a.mode==='search'||a.mode==='range'){
    const inputs=list('input:not([type]),input[type=search],input[type=text],input[type=number]').filter(e=>visible(e)&&!e.readOnly&&!/pass|парол|телефон|e-?mail|email|address|адрес|секрет|карты|код|сумма заказа/i.test(field(e)));
    if(a.mode==='search'){
        const targets=inputs.filter(e=>inScope(e)&&(e.type==='search'||e.getAttribute('role')==='searchbox'||e.closest('[role=search],search')||/(?:поиск|найти|search|\bquery\b|\bq\b)/i.test(field(e)+' '+named(e))));
        if(targets.length!==1)return {error:'search'};
        let input=targets[0],root=input.form||input.closest('[role=search]')||input.parentElement;
        if(!root||input.form&&(input.form.method.toLowerCase()!=='get'||new URL(input.form.action).origin!==location.origin))return {error:'search'};
        const submit=links.filter(e=>root.contains(e)&&safe(e)&&(/^(?:искать|найти|поиск|search|find|go|показать результаты)$/i.test(text(e))||a.searchKeys?.map(key).includes(key(text(e)))||!text(e)&&e.type==='submit'));
        if(submit.length>1||!submit.length&&(!input.form||list('button,input[type=submit]',root).some(e=>e.type==='submit')))return {error:'search'};
        chosen=submit[0]||input;values=[[input,a.text]];label='Поиск';
    }else{
        const low=inputs.filter(e=>/(минимальн|цена от|price.?min|min.?price|price.?from|от руб|^ *от *$)/i.test(field(e))||e.placeholder==='От');
        const high=inputs.filter(e=>/(максимальн|цена до|price.?max|max.?price|price.?to|до руб|^ *до *$)/i.test(field(e))||e.placeholder==='До');
        if(a.low>0&&low.length!==1||a.high>0&&high.length!==1)return {error:'range'};
        if(a.low>0)values.push([low[0],String(a.low)]);
        if(a.high>0)values.push([high[0],String(a.high)]);
        if(!values.length||values.length===2&&values[0][0]===values[1][0])return {error:'range'};
        const root=values[0][0].closest('form,aside,[data-filter],[role=search]')||values[0][0].parentElement?.parentElement;
        if(!root||!/(цена|стоимость|price|₽|руб)/i.test(root.innerText+' '+values.map(v=>field(v[0])).join(' '))||values.some(v=>!root.contains(v[0])))return {error:'range'};
        const apply=links.filter(e=>root.contains(e)&&safe(e)&&/^(?:применить(?: фильтры)?|показать(?: \d+)?(?: товар[а-я]*| результат[а-я]*)?|apply(?: filters)?|show results|найти)$/i.test(text(e)));
        if(apply.length>1)return {error:'range'};
        chosen=apply[0]||values[0][0];label='Цена';
    }
}else if(a.mode==='result'){
    const found=[],seen=new Set();
    for(const node of list('article,[role=listitem],li[class*=result],[data-result],main h3,main h2,[class*=product-card]')){
        const e=node.closest('a[href]')||node.querySelector('a[href]');
        if(!e||!safe(e)||!text(e)||seen.has(e.href))continue;
        seen.add(e.href);found.push(e);
    }
    chosen=found[a.number-1];label=chosen&&text(chosen);
}else{
    const options=new Set(a.keys.map(key).filter(Boolean));
 const matches=e=>{
  if(!safe(e))return false;
  const raw=text(e).replace(/\ufe0f/g,'');
  if(raw&&options.has(key(raw)))return true;
  if(raw&&Array.from(raw).length===1&&(a.glyphs||'').includes(raw))return true;
  if(raw&&/[a-zа-я]{2}/i.test(raw)&&!/^(button|icon|изображение|кнопка)$/i.test(raw))return false;
  return hints(e).some(t=>options.has(key(t)));
 };
 const exact=links.filter(e=>safe(e)&&key(a.text)&&key(text(e))===key(a.text));
const hits=exact.length?exact:links.filter(matches);
 if(hits.length!==1)return {error:hits.length?'many':'missing'};
    chosen=hits[0];label=text(chosen)||hints(chosen).find(t=>options.has(key(t)))||a.text;
}
if(!chosen||!safe(chosen)||values.some(v=>!safe(v[0])))return {error:'missing'};
const sig=JSON.stringify([a.mode,location.href,label,chosen.href||'',chosen.id,chosen.tagName,hints(chosen),chosen.form?.action,chosen.innerText?.slice(0,80),values.map(v=>[field(v[0]),v[0].value])]);
if(!a.commit)chosen.scrollIntoView({block:'center',behavior:'instant'});
const r=chosen.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
if(!chosen.contains(document.elementFromPoint(x,y)))return {error:'covered'};
if(!a.commit)return {ok:true,label:label.slice(0,68),sig,x,y,dpr:devicePixelRatio};
if(a.sig!==sig||Math.abs(x-a.x)>3||Math.abs(y-a.y)>3||document.visibilityState!=='visible')return {error:'changed'};
for(const [e,v] of values){
    if(!safe(e)||e.form&&new URL(e.form.action).origin!==location.origin)return {error:'changed'};
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,v);
    e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));
}
if(!safe(chosen)||values.some(v=>v[0].value!==v[1])||location.href!==a.url)return {error:'changed'};
if(chosen.tagName!=='INPUT'||/^(button|submit)$/.test(chosen.type))chosen.click();
else if(a.mode==='search'&&chosen.form&&chosen.form.method.toLowerCase()==='get')chosen.form.requestSubmit();
return {ok:true,label:label.slice(0,68),typedOnly:chosen.tagName==='INPUT'&&a.mode==='range'};
})
