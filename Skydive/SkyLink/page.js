'use strict';
// Serialized by chrome.scripting into the ISOLATED world. No eval, page messages or values from forms.
async function skyPage(msg) {
  const err=code=>({ok:false,code});
  const plain=(s,n=140)=>String(s||'').replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g,' ').replace(/\s+/g,' ').trim().slice(0,n);
  const pii=/(?:\d[ \-]?){13,19}|(?:[a-z0-9._%+-]+)@[\w.-]+\.[a-z]+|(?:otp|pin|token|password|секрет|пароль|код подтверждения)\s*[:=]\s*\S+/i;
  const text=(s,n)=>pii.test(s)?'':plain(s,n);
  const sensitive=/(?:passw|парол|секрет|secret|login|логин|почт|email|e-mail|телеф|phone|otp|one.time|pin.code|код из|код подтверж|card|карты|банк|iban|cvv|cvc|billing|token|адрес|address|payment|credit|debit|identity|passport|паспорт|two.factor|sms|смс|captcha|купон|recipient|получатель)/iu;
  const danger=/(?:отправ|оформ|купить|заказ|удали|подтв|оплат|корзин|плат[её]ж|подпис|войти|регистр|вход|скачать|установ|разреши|согласи|принять|сохранить|опублик|submit|send|order|buy|delete|subscribe|purchase|accept|save|sign.?in|log.?in|register|checkout|confirm|install|download|cancel|logout|allow)/iu;
  if(window!==window.top||location.origin!==msg.origin||!msg.origin.startsWith('https://'))return err('origin');
  if(document.readyState==='loading')return err('loading');
  const visible=(e,view=false)=>{
    if(!e||!e.isConnected||e.closest('[hidden],[inert],[aria-hidden=true]'))return false;
    const r=e.getBoundingClientRect();
    if(r.width<2||r.height<2||r.right<0||r.bottom+scrollY<0)return false;
    if(e.checkVisibility?!e.checkVisibility({checkVisibilityCSS:true,checkOpacity:true,opacityProperty:true,visibilityProperty:true}):getComputedStyle(e).visibility!=='visible')return false;
    if(!view)return true;
    const x=(Math.min(innerWidth,r.right)+Math.max(r.left,0))/2;
    const y=(Math.min(innerHeight,r.bottom)+Math.max(r.top,0))/2;
    const front=document.elementFromPoint(x,y);
    return !!front&&(front===e||e.contains(front));
  };
  const walls=()=>{
    const first=sel=>[...document.querySelectorAll(sel)].slice(0,12).find(e=>visible(e));
    const modal=first('dialog[open],[aria-modal=true],[role=dialog],.modal.show,.paywall,[data-paywall]');
    const head=plain([document.title,document.querySelector('h1')?.innerText,modal?.innerText,document.body?.childElementCount<5?document.body?.innerText?.slice(0,360):''].join(' '),840);
    if(first('iframe[src*="captcha" i],iframe[src*="challenges.cloudflare" i],.g-recaptcha,.h-captcha,input[name=captcha]')||
       /captcha|капч|подтвердите.{0,28}(?:человек|робот)|не робот|вы робот|verify you|are you human|just a moment|проверка браузера|проверяем ваш браузер|проверка безопасности|challenge-platform/iu.test(head))return 'captcha';
    if(first('input[autocomplete^=cc-],input[name*="cardnumber" i],input[autocomplete="one-time-code"]')||
       /3d.secure|подтверждение платежа|оплатить заказ|плат[её]жные данные|payment details|one.time password/iu.test(head))return 'protected';
    if(first('input[type=password]')||
       /войдите|нужна авторизация|требуется (?:вход|авторизация)|зарегистрируйтесь|sign in to|log in to|login required|enter your (?:email|password)|verify your account/iu.test(head)||
       modal&&/(?:войти|вход|создать аккаунт|регистрация|sign in|log ?in|register|sign up)/iu.test(modal.innerText))return 'login';
    if(/доступ (?:ограничен|запрещ|заблокирован)|access denied|request blocked|подписка для просмотра|только по подписке|недоступно в вашем регионе|not available in your|subscribe to continue|403 forbidden|too many requests|проверка возраста|подтвердите возраст/iu.test(head))return 'restricted';
    if(modal&&!modal.contains(document.activeElement)&&/cookie|файлы куки|разрешени|consent|agree to|privacy choices/iu.test(modal.innerText))return 'consent';
    return '';
  };
  if(msg.op==='detach'){
    globalThis.__sky35?.stop();return {ok:true};
  }
  let store=globalThis.__sky35;
  if(!store||store.activeKey!==msg.session){
    store?.stop();
    if(msg.op!=='scan')return err('stale');
    let timer,expire,closed=false;
    const state={activeKey:msg.session,nonce:crypto.randomUUID(),rev:1,href:location.href,map:new Map()};
    const dirty=()=>{
      if(closed)return;
      state.rev++;state.map.clear();
      if(timer)return;
      timer=setTimeout(()=>{
        timer=null;
        try{chrome.runtime.sendMessage({type:'dirty',nonce:state.nonce}).catch(()=>state.stop());}catch{state.stop();}
      },230);
    };
    const observer=new MutationObserver(dirty);
    observer.observe(document.documentElement,{subtree:true,childList:true,characterData:true,attributes:true,
      attributeFilter:['href','type','role','aria-label','aria-disabled','aria-expanded','disabled','hidden','inert','aria-hidden','autocomplete','name','placeholder','formaction','action','open']});
    const nav=()=>{state.href=location.href;dirty();};
    addEventListener('hashchange',nav);addEventListener('popstate',nav);
    state.refresh=()=>{if(observer.takeRecords().length||state.href!==location.href)nav();};
    state.touch=()=>{clearTimeout(expire);expire=setTimeout(()=>state.stop(),125000);};
    state.stop=()=>{closed=true;observer.disconnect();state.map.clear();clearTimeout(timer);clearTimeout(expire);
      removeEventListener('hashchange',nav);removeEventListener('popstate',nav);
      if(globalThis.__sky35===state)delete globalThis.__sky35;};
    store=globalThis.__sky35=state;
  }
  store.touch();store.refresh();
  const wall=walls();
  if(wall)return err(wall);
  const fieldSelector='textarea,input:not([type]),input[type=text],input[type=search]';
  const excluded='input[type=password],input[autocomplete^="cc-"],input[autocomplete="one-time-code"],[data-private],[data-sensitive]';
  const fieldName=e=>plain([e.type,e.name,e.id,e.autocomplete,e.placeholder,e.getAttribute('aria-label'),e.labels?.[0]?.innerText].join(' '),420);
  const isSensitive=e=>sensitive.test(fieldName(e))||e.matches(excluded)||e.closest('[data-private],[data-sensitive]')||e.form?.querySelector(excluded);
  const role=e=>e.matches('a[href]')?'link':e.matches('select')?'filter':e.matches(fieldSelector)?'field':e.matches('summary')?'disclosure':'button';
  const label=e=>text(e.getAttribute('aria-label')||e.labels?.[0]?.innerText||e.placeholder||
    (e.matches('textarea,select,input')?'':e.innerText)||e.title||e.querySelector('img')?.alt,136);
  const ok=e=>e?.ownerDocument===document&&!e.disabled&&!e.readOnly&&!e.matches('[aria-disabled=true],:disabled')&&!e.closest('[contenteditable=true]')&&visible(e);
  const draftable=e=>e.matches(fieldSelector)&&!isSensitive(e)&&!danger.test(label(e))&&
    !e.matches('[inputmode=numeric],[inputmode=tel],[inputmode=email],[inputmode=decimal]')&&
    (!e.autocomplete||/^(on|off)$/i.test(e.autocomplete));
  const filterable=e=>e.matches('select')&&!e.multiple&&!isSensitive(e)&&/(?:сортир|фильтр|жанр|размер|категор|цвет|порядок|по цене|бренд|sort|filter|genre|size|color|brand|category)/iu.test(fieldName(e));
  const link=e=>{
    try{
      const u=new URL(e.href);
      return u.origin===location.origin&&!u.username&&!u.password&&!e.hasAttribute('download')&&u.href!==location.href&&u.href.length<=1600?u.href:'';
    }catch{return '';}
  };
  const stamp=()=>({nonce:store.nonce,rev:store.rev});

  // Articles are read only in response to an explicit request. Do not retain paragraphs in storage.
  if(msg.op==='scan'&&['article','question','passages'].includes(msg.mode)){
    const root=document.querySelector('article,main,[role=main],.mw-parser-output')||document.body;
    const blocks=root.querySelectorAll('p,h1,h2,h3,h4,li,blockquote,dd,pre');
    const words=s=>(plain(s,1400).toLowerCase().replaceAll('ё','е').match(/[\p{L}\d]{2,}/gu)||[])
      .filter(x=>!['как','какой','это','что','почему','для','ли','на','об','из','не','или','чем','этой','этот','где','мне','когда','кто','the','is','and','of','to'].includes(x))
      .map(x=>x.length>=6?x.replace(/(?:иями|ами|ого|ему|ыми|его|ом|ов|ия|ий|ая|ет|ах|ую|ые|ый|ы|а|у|е|и|я|о)$/u,''):x);
    const needle=plain(msg.hint,220).toLowerCase().replaceAll('ё','е');
    const terms=[...new Set(words(needle))];
    const rows=[],seen=new Set();
    let heading='';
    for(let i=0;i<Math.min(4500,blocks.length);i++){
      const e=blocks[i];
      if(e.closest('nav,aside,footer,form,dialog,script,style,[role=button],[role=navigation],[role=dialog],[contenteditable],[data-sensitive],[data-private],[aria-hidden=true]')||
         e.matches('li,blockquote')&&e.querySelector('p,li')||!visible(e))continue;
      const full=text(e.innerText,6000);
      if(!full||seen.has(full))continue;
      seen.add(full);
      const isHead=/^H[1-4]$/.test(e.tagName);
      if(isHead)heading=full.slice(0,100);
      if(!isHead&&full.length<8)continue;
      const normalized=full.toLowerCase().replaceAll('ё','е');
      const set=new Set(words(full)),ht=new Set(words(heading));
      let score=terms.reduce((s,t)=>s+(set.has(t)?3:0)+(ht.has(t)?0.4:0),0);
      const at=needle?normalized.indexOf(needle):-1;
      if(at>=0)score+=12;
      if(!isHead&&score>0)score+=.6;
      const offset=at>58?at-58:0;
      const excerpt=(offset?'…':'')+full.slice(offset,offset+198)+(full.length>offset+198?'…':'');
      rows.push({e,full,heading,excerpt,score,i,isHead});
    }
    if(!rows.length)return err('empty');
    const best=rows.filter(x=>x.score>=1).sort((a,b)=>b.score-a.score);
    if(msg.mode==='passages'){
      if(!best.length)return err('notFound');
      store.map.clear();
      const items=best.slice(0,12).map(row=>{
        const ref=crypto.randomUUID();
        store.map.set(ref,{e:row.e,role:'paragraph',full:row.full});
        return {ref,role:'paragraph',label:row.excerpt};
      });
      return {ok:true,...stamp(),items,title:text(document.title,120)};
    }
    const selected=new Set();
    if(msg.mode==='question'&&best.length){
      for(const row of best.slice(0,5)){
        const n=rows.indexOf(row);
        selected.add(row);
        if(rows[n+1])selected.add(rows[n+1]);
      }
    }else{
      const body=rows.filter(r=>!r.isHead),count=Math.min(16,body.length);
      for(let i=0;i<count;i++)selected.add(body[Math.round(i*(body.length-1)/Math.max(count-1,1))]);
    }
    const ordered=[...selected].sort((a,b)=>a.i-b.i);
    if(!ordered.length)return err('empty');
    const cap=Math.floor(5000/ordered.length);
    const source=ordered.map(r=>(r.heading&&r.heading!==r.full?r.heading+' · ':'')+r.full.slice(0,cap)).map(t=>t.slice(0,cap+15)).join('\n');
    return {ok:true,...stamp(),text:source.slice(0,5500),title:text(document.title,120)};
  }
  if(msg.op==='show'&&store.map.get(msg.ref)?.role==='paragraph'){
    const {e,full}=store.map.get(msg.ref);
    if(store.rev!==msg.rev||store.nonce!==msg.nonce||!visible(e)||text(e.innerText,6000)!==full)return err('stale');
    e.scrollIntoView({block:'center',behavior:'instant'});
    if(!visible(e,true))return err('covered');
    e.animate([{backgroundColor:'#08a1ff60',outline:'2px solid #309bec'},{backgroundColor:'#08a1ff20',outline:'2px solid #68d2ff'}],{iterations:5,direction:'alternate',duration:800});
    return {ok:true,check:'visible'};
  }
  if(msg.mode==='video'||msg.op==='video'){
    const candidates=[...document.querySelectorAll('video')].filter(e=>visible(e)&&e.readyState>=1&&e.clientWidth>=140&&e.clientHeight>=80);
    if(candidates.length!==1)return err(candidates.length?'ambiguous':'noVideo');
    const v=candidates[0];
    if(v.closest('.ad-showing,.ad-interrupting,[data-ad=true]'))return err('restricted');
    const clock=s=>[Math.floor(s/3600),Math.floor(s/60)%60,Math.floor(s)%60].map(n=>String(n).padStart(2,'0')).join(':');
    const info=()=>({position:clock(v.currentTime)+' · '+v.playbackRate+'× · '+(v.paused?'пауза':'идёт'),seconds:Math.floor(v.currentTime)});
    if(msg.op==='scan'){
      store.media={element:v,src:v.currentSrc};
      return {ok:true,...stamp(),title:text(document.title,120),...info()};
    }
    if(store.rev!==msg.rev||store.nonce!==msg.nonce||store.media?.element!==v||store.media.src!==v.currentSrc)return err('stale');
    const number=Number(msg.value);
    const cmd=msg.action;
    if(cmd==='pauseVideo')v.pause();
    else if(cmd==='playVideo'){
      try{await Promise.race([v.play(),new Promise((_,no)=>setTimeout(no,1900))]);}catch{return err('play');}
    }else if(cmd==='rate'&&[.5,.75,1,1.25,1.5,1.75,2].includes(number))v.playbackRate=number;
    else if(cmd==='seek'&&Number.isFinite(number)&&Math.abs(number)<=600&&Number.isFinite(v.duration)){
      store.expect=Math.min(Math.max(0,v.duration-.1),Math.max(0,v.currentTime+number));v.currentTime=store.expect;
    }else if(cmd==='resumePoint'&&Number.isFinite(number)&&number>=0&&number<v.duration){
      store.expect=number;v.currentTime=number;
    }else return err('blocked');
    await new Promise(resolve=>setTimeout(resolve,200));
    const gate=walls();if(gate)return err(gate);
    const confirmed=cmd==='pauseVideo'?v.paused:cmd==='playVideo'?!v.paused:cmd==='rate'?v.playbackRate===number:Math.abs(v.currentTime-store.expect)<2;
    return confirmed&&visible(v)&&store.media.src===v.currentSrc?{ok:true,check:cmd,...info()}:err('unknown');
  }
  if(msg.op==='scan'){
    if(msg.selection){
      const s=getSelection(),a=document.activeElement;
      if(!s||s.isCollapsed||!s.rangeCount||a?.matches('input,textarea,[contenteditable=true]'))return err('empty');
      const r=s.getRangeAt(0),ancestor=r.commonAncestorContainer,el=ancestor.nodeType===1?ancestor:ancestor.parentElement;
      if(!el||el.closest('input,textarea,[contenteditable=true],form,[data-private],[data-sensitive]')||
         [...document.querySelectorAll(excluded+',form,[contenteditable=true]')].some(e=>r.intersectsNode(e)))return err('protected');
      if(s.toString().length>3200)return err('long');
      const selection=text(s.toString(),3200);
      if(!selection)return err('protected');
      return {ok:true,...stamp(),selection};
    }
    if(msg.summary)return {ok:true,...stamp(),items:[],title:text(document.title,120),scroll:Math.round(scrollY),height:document.documentElement.scrollHeight};
    const items=[],nodes=document.querySelectorAll('a[href],button,[role=button],summary,select,'+fieldSelector);
    const seen=new Set(), query=plain(msg.hint,110).toLowerCase();
    const candidates=[];
    for(let i=0;i<Math.min(nodes.length,2600);i++){
      const e=nodes[i];
      if(!ok(e))continue;
      const r=role(e);
      let name=label(e);
      const product=(msg.mode==='compare'||msg.mode==='results')&&r==='link';
      const card=product?e.closest('article,li,[data-product-id],[data-sku],[data-item-id],[data-auto="product-snippet"],[data-index][data-widget],[class~="product-card"],[class~="catalog-product"],[class~="product-item"],[class~="productCard"],[data-widget="searchResultsV2"] > div > div'):null;
      if(card&&!name){
        const heading=card.querySelector('h2,h3,[itemprop="name"],[data-auto="snippet-title"],[class*="product-card__name"]');
        if(heading&&visible(heading)&&(!heading.closest('a')||heading.closest('a').href===e.href))name=plain(heading.innerText,136);
      }
      if(!name||name.length<1||sensitive.test(name)||danger.test(name)||e.closest('[data-private],[data-sensitive]'))continue;
      if(r==='field'&&!draftable(e)||r==='filter'&&!filterable(e))continue;
      const url=r==='link'?link(e):'';
      if(r==='link'&&!url)continue;
      const parent=card|| (r==='link'?e.closest('article,li,[data-product-id],[data-sku],[data-item-id],[data-widget="searchResultsV2"] > div > div,[class*=product-card],[class*=productCard],[class*=product-item],[class*=result-item],[class*=search-result],[class*=movie-card]'):null);
      let detail='';
      if(parent&&parent.innerText?.length<1000){
        const walk=document.createTreeWalker(parent,NodeFilter.SHOW_TEXT);
        const pieces=[];let node;
        while((node=walk.nextNode())&&pieces.length<60){
          const el=node.parentElement;
          if(node.nodeValue.trim()&&el&&!el.closest('s,del,strike,script,style,form,[hidden],[aria-hidden=true],[data-private],[data-sensitive],[class*="old-price" i],[class*="price-old" i],[class*="oldPrice" i],[class*="price__old" i],[data-auto="snippet-price-old"]')&&visible(el)&&!getComputedStyle(el).textDecorationLine.includes('line-through'))pieces.push(node.nodeValue.trim());
        }
        const combined=pieces.join(' ');
        detail=combined.length<=280?text(combined,280):'';
        if(product&&combined.length>280&&!/реклама|sponsored|рассрочк|частями|кредит|в месяц|\/мес/iu.test(combined)){
          const amounts=combined.match(/\d[\d\s.,]*\s*(?:₽|руб\.?|RUB)/giu);
          if(amounts?.length===1)detail=text(amounts[0],60);
        }
      }
      const box=e.getBoundingClientRect();
      let weight=(box.top<innerHeight&&box.bottom>0?1:0)+(e.closest('main,[role=main]')?2:0)-(e.closest('header,footer,nav,aside')?3:0);
      if(query&&name.toLowerCase().includes(query))weight+=100;
      if(query)for(const token of query.split(/\s+/).slice(0,8))if(token&&name.toLowerCase().includes(token))weight+=5;
      if(parent||detail)weight+=4;
      if(r==='field'||r==='filter')weight+=3;
      const features=[
        !!e.closest('header,footer,nav,aside,[role=navigation]'), !!e.closest('main,[role=main]'),
        !!parent, !!e.closest('ol,ul,table,section,[role=list]'), !!e.querySelector('img,picture'),
        !!e.closest('h1,h2,h3,h4'), !!e.querySelector('h2,h3,h4'), name.length>14, name.length>35,
        name.split(' ').length>2, /[0-9]/.test(name), !!detail, /[₽€$£]|руб/i.test(detail||name),
        /(?:19|20)[0-9]{2}/.test(detail||name), !!e.title, !!e.getAttribute('aria-label'),
        box.width>100, box.height>36, !!e.closest('[class*="card" i],[class*="item" i],[class*="result" i]'),
        !!e.closest('[class*="menu" i],[class*="pagination" i],[class*="footer" i],[class*="sidebar" i]')
      ].map(Number);
      candidates.push({e,item:{label:name,role:r,detail,url,features},weight});
    }
    const indexed=new Map();
    for(const {e,item} of candidates.sort((a,b)=>b.weight-a.weight)){
      if(item.url&&seen.has(item.url+'\n'+item.label))continue;
      if(item.url)seen.add(item.url+'\n'+item.label);
      const ref=crypto.randomUUID();
      items.push({...item,ref});indexed.set(ref,{e,...item});
      if(items.length>=120)break;
    }
    store.map=indexed;
    return {ok:true,...stamp(),items,title:text(document.title,120),scroll:Math.round(scrollY),height:document.documentElement.scrollHeight};
  }
  const fresh=()=>{store.refresh();return msg.nonce===store.nonce&&msg.rev===store.rev&&store.href===location.href&&globalThis.__sky35===store;};
  if(!fresh())return err('stale');
  if(msg.op==='guard')return {ok:true,...stamp()};
  if(msg.op==='restore'){
    const y=Number(msg.y);
    if(!Number.isFinite(y)||y<0||y>document.documentElement.scrollHeight)return err('stale');
    scrollTo({top:y,behavior:'instant'});
    return Math.abs(scrollY-y)<5?{ok:true,check:'scroll'}:err('unknown');
  }
  const target=store.map.get(msg.ref);
  if(!target)return err('stale');
  const e=target.e;
  const valid=()=>fresh()&&ok(e)&&role(e)===target.role&&label(e)===target.label&&(!target.url||target.url===link(e));
  if(!valid())return err('stale');
  if(msg.op==='link')return target.role==='link'?{ok:true,url:link(e)}:err('blocked');
  if(msg.op==='show') {
    e.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});
    if(!valid()||!visible(e,true))return err('covered');
    e.animate([{outline:'3px solid #61e9ff',outlineOffset:'3px',boxShadow:'0 0 0 7px #236ad744'},
      {outline:'3px solid #5895ff',outlineOffset:'4px',boxShadow:'0 0 0 9px #0e8eed22'}],{duration:900,iterations:4,direction:'alternate'});
    return {ok:true,check:'visible'};
  }
  if(!visible(e,true))return err('covered');
  if(msg.op==='draft'&&draftable(e)){
    if(e.value)return err('occupied');
    if(!msg.value||msg.value.length>500||pii.test(msg.value)||sensitive.test(msg.value)||
       (e.maxLength>0&&msg.value.length>e.maxLength))return err('protected');
    const proto=e instanceof HTMLTextAreaElement?HTMLTextAreaElement.prototype:HTMLInputElement.prototype;
    Object.getOwnPropertyDescriptor(proto,'value').set.call(e,msg.value);
    e.dispatchEvent(new Event('input',{bubbles:true}));
    await new Promise(resolve=>setTimeout(resolve,130));
    const gate=walls();if(gate)return err(gate);
    return ok(e)&&draftable(e)&&e.value===msg.value?{ok:true,check:'draft'}:err('unknown');
  }
  if(msg.op==='filter'&&filterable(e)){
    const list=[...e.options].filter(o=>!o.disabled&&!o.hidden&&plain(o.label).toLowerCase()===msg.value.toLowerCase());
    if(list.length!==1||danger.test(msg.value))return err('ambiguous');
    const index=list[0].index;
    e.selectedIndex=index;e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));
    await new Promise(resolve=>setTimeout(resolve,130));
    const gate=walls();if(gate)return err(gate);
    return ok(e)&&e.selectedIndex===index&&e.options[index]===list[0]?{ok:true,check:'filter'}:err('unknown');
  }
  if(msg.op==='expand'&&target.role==='disclosure'&&e.parentElement?.matches('details')){
    const box=e.parentElement;
    box.open=true;
    return box.open&&ok(e)?{ok:true,check:'details'}:err('unknown');
  }
  return err('blocked');
}
