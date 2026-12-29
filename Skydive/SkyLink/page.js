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
  if(msg.op==='scan'){
    if(msg.selection){
      const s=getSelection(),a=document.activeElement;
      if(!s||s.isCollapsed||!s.rangeCount||a?.matches('input,textarea,[contenteditable=true]'))return err('empty');
      const r=s.getRangeAt(0),ancestor=r.commonAncestorContainer,el=ancestor.nodeType===1?ancestor:ancestor.parentElement;
      if(!el||el.closest('input,textarea,[contenteditable=true],form,[data-private],[data-sensitive]')||
         [...document.querySelectorAll(excluded+',form,[contenteditable=true]')].some(e=>r.intersectsNode(e)))return err('protected');
      const selection=text(s.toString(),1200);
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
      const r=role(e),name=label(e);
      if(!name||name.length<1||sensitive.test(name)||danger.test(name)||e.closest('[data-private],[data-sensitive]'))continue;
      if(r==='field'&&!draftable(e)||r==='filter'&&!filterable(e))continue;
      const url=r==='link'?link(e):'';
      if(r==='link'&&!url)continue;
      const parent=r==='link'?e.closest('article,li,[data-product-id],[data-sku],[data-item-id],[data-widget="searchResultsV2"] > div > div,[class*=product-card],[class*=productCard],[class*=product-item],[class*=result-item],[class*=search-result],[class*=movie-card]'):null;
      const detail=parent&&parent.innerText?.length<600?text(parent.innerText,280):'';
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
