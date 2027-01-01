'use strict';
let scans=0;
const describe=item=>({ref:item.ref,role:item.role,label:item.label,price:Math.ceil(item.price||0)});
const stamp=a=>({token:a.token,tab:a.tab,win:a.win,doc:a.doc,rev:a.rev,origin:a.origin});
const dirtyMatch=(m,a)=>a&&['token','tab','win','doc','rev','origin'].every(k=>m[k]===a[k]);
async function unchanged(tab,grant,epochAtStart){
  const now=await currentTab();
  if(!now||now.id!==tab.id||now.windowId!==tab.windowId||now.url!==tab.url||epoch!==epochAtStart)return false;
  const g=await inspect(now);
  return !g.error&&epoch===epochAtStart&&g.session===grant.session&&!suspended;
}
function choices(items,request){
  const kind=request.kind||'site';
  const pool=items.filter(x=>x.role!=='link'||safePage(x.url));
  for(const item of pool)item.confidence=skyScore(item.features);
  if(request.mode==='results'){
    const rows=SkyRules.rank(pool,kind,request.hint,request.limit);
    if(kind!=='product')rows.sort((a,b)=>a.score-b.score||b.confidence-a.confidence);
    return rows.slice(0,12);
  }
  if(request.mode==='links')return pool.filter(x=>x.role==='link').sort((a,b)=>b.confidence-a.confidence).slice(0,12);
  if(request.mode==='controls')return pool.filter(x=>x.role!=='link').slice(0,20);
  return pool;
}
async function inspectPage(tab,g,request,summary=false){
  if(g.error)return fail(g.error);
  if(request.mode==='selection'&&!g.flags.selection)return fail('selection');
  if(['passages','article','question'].includes(request.mode)&&!g.flags.article)return fail('article');
  if(request.mode==='video'&&!g.flags.video)return fail('video');
  const result=await execute(tab.id,null,{op:'scan',origin:g.origin,session:g.session,selection:request.mode==='selection',hint:clean(request.hint,220),mode:request.mode||'context',summary});
  scans++;
  if(!result.ok)return result;
  const record={tab:tab.id,win:tab.windowId,origin:g.origin,doc:result.doc,nonce:result.nonce,rev:result.rev,session:g.session};
  known.set(tab.id,record);
  return {...record,ok:true,scroll:result.scroll,items:choices(result.items||[],request),title:result.title,selection:result.selection,text:result.text,position:result.position,seconds:result.seconds};
}
async function tabsInScope(tab,g){
  const result=[];
  for(const t of await chrome.tabs.query({windowId:tab.windowId})){
    if(t.incognito||!t.url||t.discarded||t.id===tab.id||t.status!=='complete')continue;
    const grant=await inspect(t);
    if(grant.error)continue;
    result.push({tab:t,grant});
    if(result.length>=12)break;
  }
  return result;
}
async function scan(req){
  const started=epoch;
  if(suspended)return fail('paused');
  const t=await currentTab(),g=await inspect(t);
  if(g.error)return fail(g.error);
  const a=await inspectPage(t,g,req,['context','mark','restore','tabs','guard','clean'].includes(req.mode));
  if(!a.ok)return a;
  if(!await unchanged(t,g,started))return fail('stale');
  a.epoch=started;a.token=crypto.randomUUID();a.until=Date.now()+45000;a.url=t.url;a.flags=g.flags;
  if(req.mode==='tabs'){
    a.items=[];
    for(const {tab,grant} of await tabsInScope(t,g)){
      if(!grant.flags.actions)continue;
      const label=clean(tab.title||grant.origin,98);
      if(!label||/(?:\d[ -]?){12}|@|token|password|пароль/i.test(label))continue;
      a.items.push({ref:crypto.randomUUID(),role:'tab',label,tabId:tab.id,url:tab.url,session:grant.session});
    }
  }
  if(req.mode==='compare'){
    const pages=[a];
    const stores=(await tabsInScope(t,g)).filter(({grant})=>grant.permanent&&SkyRules.profile(grant.origin)?.[0]==='product');
    for(const {tab,grant} of stores.slice(0,10)){
      const data=await inspectPage(tab,grant,req).catch(()=>fail('unavailable'));
      const now=await chrome.tabs.get(tab.id).catch(()=>null);
      if(data.ok&&now?.url===tab.url&&(await inspect(now)).session===grant.session)pages.push(data);
    }
    const best=new Map();
    for(const page of pages){
      for(const row of SkyRules.rank(page.items,'product',req.hint,req.limit)){
        const u=new URL(row.url);
        if(u.origin!==page.origin||!safePage(u.href))continue;
        u.hash='';
        for(const k of [...u.searchParams.keys()])if(/^(?:utm_|yclid|gclid|ref$|source$)/i.test(k))u.searchParams.delete(k);
        const key=u.href;
        if(!row.price||best.has(key)&&best.get(key).price<=row.price)continue;
        best.set(key,{url:key,label:clean(row.label,88)+' · '+new URL(page.origin).hostname,price:row.price,role:'offer',ref:crypto.randomUUID()});
      }
    }
    a.items=[...best.values()].sort((x,y)=>x.price-y.price).slice(0,8);
  }
  if(!await unchanged(t,g,started))return fail('stale');
  active=a;
  return {ok:true,page:{...stamp(a),title:a.title||'',items:a.items.map(describe),selection:a.selection||'',flags:a.flags,text:a.text||'',position:a.position||''}};
}
async function validate(a,op,extra={}){
  if(!a||suspended||Date.now()>a.until||epoch!==a.epoch||active!==a)return fail('stale');
  const t=await currentTab(),g=await inspect(t);
  if(g.error)return fail(g.error);
  if(a.tab!==t.id||a.win!==t.windowId||a.origin!==g.origin||a.session!==g.session||a.url!==t.url||
    a!==active||a.epoch!==epoch||suspended)return fail('stale');
  if(mediaOps.has(op)&&!g.flags.video)return fail('video');
  if(['draft','filter'].includes(op)&&!g.flags.fields)return fail('fields');
  if(!mediaOps.has(op)&&!['show','mark','restore','draft','filter','clean'].includes(op)&&!g.flags.actions)return fail('actions');
  return execute(a.tab,a.doc,{origin:a.origin,op:mediaOps.has(op)&&op!=='videoMark'?'video':op==='open'||op==='new'?'link':
    ['show','draft','filter','expand'].includes(op)||op==='restore'&&extra.y!==undefined?op:'guard',
    session:a.session,nonce:a.nonce,rev:a.rev,...extra});
}
async function navResult(tabId,origin,before,expect,request){
  const until=Date.now()+9000;
  let changed=false;
  while(Date.now()<until){
    await wait(140);
    if(suspended||paused)return fail('paused');
    const t=await currentTab();
    if(!t||t.id!==tabId)return fail('window');
    if(t.status==='loading'||t.pendingUrl)continue;
    if(site(t.url)!==origin)return fail('redirect');
    const grant=await inspect(t);
    if(grant.error)return fail(grant.error);
    const page=await inspectPage(t,grant,{mode:'context'},true).catch(()=>fail('loading'));
    if(!page.ok){
      if(page.code==='loading')continue;
      return page;
    }
    if(before&&before===page.doc)continue;
    if(expect&&cleanLink(expect)!==cleanLink(t.url)&&new URL(t.url).href!==new URL(expect).href)return fail('redirect');
    if(!changed){changed=true;continue;}
    return {ok:true,check:request};
  }
  return fail('unknown');
}
async function commit(req){
  const a=active,op=req.action;
  if(!dirtyMatch(req,a))return fail('stale');
  const item=a.items.find(x=>x.ref===req.ref);
  if(['open','new','show','draft','filter','switch','expand'].includes(op)&&!item)return fail('stale');
  if(mediaOps.has(op)){
    if(!a.position||!a.flags.video)return fail('video');
    if(op==='videoMark'){
      const checked=await validate(a,op);
      if(!checked.ok)return checked;
      const url=cleanLink(a.url);
      if(!url)return fail('protected');
      await chrome.storage.session.set({['video:'+a.tab]:{origin:a.origin,url,seconds:a.seconds}});
      invalidate();return {ok:true,check:op,text:a.position};
    }
    let value=req.value;
    if(op==='resumePoint'){
      const mark=await getTemp('video:'+a.tab);
      if(!mark||mark.origin!==a.origin||mark.url!==cleanLink(a.url))return fail('noMark');
      value=mark.seconds;
    }
    const result=await validate(a,op,{value,action:op});
    invalidate();return result.ok?{ok:true,check:op,text:result.position}:result;
  }
  const checked=await validate(a,op,{value:clean(req.value,501),ref:req.ref||''});
  if(!checked.ok)return checked;
  if(['show','draft','filter','expand'].includes(op)){
    invalidate();
    return {ok:true,check:checked.check};
  }
  if(active!==a||epoch!==a.epoch||a.until<Date.now()||suspended)return fail('stale');
  if(op==='mark'){
    const url=cleanLink(a.url);
    if(!url)return fail('protected');
    await chrome.storage.session.set({['mark:'+a.tab]:{origin:a.origin,url,y:a.scroll}});
    invalidate();return {ok:true,check:'mark'};
  }
  if(op==='restore'){
    const mark=await getTemp('mark:'+a.tab);
    if(!mark||mark.origin!==a.origin||mark.url!==cleanLink(a.url))return fail('noMark');
    const restored=await validate(a,'restore',{y:mark.y});
    invalidate();return restored.ok?{ok:true,check:'restore'}:restored;
  }
  if(op==='switch'){
    const tab=await chrome.tabs.get(item.tabId).catch(()=>null),g=await inspect(tab);
    if(g.error||!g.flags.actions||tab.url!==item.url||tab.windowId!==a.win||g.session!==item.session)return fail('stale');
    const before=await inspectPage(tab,g,{mode:'context'},true);
    if(!before.ok)return before;
    const same=await validate(a,'switch');
    if(!same.ok||a!==active||epoch!==a.epoch)return fail('stale');
    invalidate();
    await chrome.tabs.update(item.tabId,{active:true});
    return navResult(item.tabId,g.origin,null,item.url,'switch');
  }
  let url;
  if(op==='open'||op==='new'){
    if(checked.url!==item.url||item.role!=='link')return fail('stale');
    url=checked.url;
  }
  else if(op==='search')url=SkyRules.search(a.origin,req.kind,req.value);
  else if(op==='back'){
    const prior=await getTemp('prior:'+a.tab);
    if(!prior||prior.origin!==a.origin||prior.current!==a.url)return fail('noBack');
    url=prior.url;
  }
  else if(op==='reload')url=a.url;
  else return fail('blocked');
  if(!url||site(url)!==a.origin||!safePage(url))return fail(op==='search'?'unsupported':'protected');
  const g=await inspect(await currentTab());
  if(g.error||g.session!==a.session||!g.flags.actions)return fail('permission');
  if(op==='new'&&!g.permanent)return fail('permanent');
  if(op==='new'||op==='open'){
    const latest=await validate(a,op,{ref:req.ref});
    if(!latest.ok||latest.url!==url)return fail('stale');
  }else if(!(await validate(a,op)).ok)return fail('stale');
  if(a!==active||a.epoch!==epoch||suspended)return fail('stale');
  invalidate();
  let tabId=a.tab;
  if(op==='new'){
    const tab=await chrome.tabs.create({windowId:a.win,active:true,url});
    tabId=tab.id;
  }else if(op==='reload')await chrome.tabs.reload(tabId);
  else await chrome.tabs.update(tabId,{url});
  const result=await navResult(tabId,a.origin,a.doc,url,op);
  if(result.ok&&['search','open'].includes(op)&&cleanLink(a.url)&&cleanLink(url)){
    await chrome.storage.session.set({['prior:'+a.tab]:{origin:a.origin,url:cleanLink(a.url),current:(await currentTab())?.url}});
  }
  if(op==='back')await chrome.storage.session.remove('prior:'+a.tab);
  return result;
}
