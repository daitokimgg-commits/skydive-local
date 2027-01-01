'use strict';
importScripts('rules.js','ranker.js','page.js','access.js','commands.js','reader.js');
let busyId='',recent=new Set();
const nativeActions=new Set([...mediaOps,'switch','reload','search','open','new','back','draft','filter','expand','show','mark','restore']);
const modes=new Set(['context','article','passages','question','video','links','selection','results','controls','compare','guard','tabs','mark','restore','find']);
async function routeNative(msg,p){
  const id=msg.id;
  if(typeof id!=='string'||!/^[a-f0-9]{32}$/.test(id))return;
  const send=result=>{if(port===p)post({type:'result',id,...result});};
  if(recent.has(id)){send(fail('repeated'));return;}
  recent.add(id);if(recent.size>256)recent.delete(recent.values().next().value);
  if(busyId){send(fail('busy'));return;}
  if(!Number.isSafeInteger(msg.until)||msg.until<Date.now()||msg.until-Date.now()>22000){send(fail('stale'));return;}
  busyId=id;
  try{
    let result=fail('blocked');
    if(msg.op==='ping')result={ok:true,check:'pong'};
    else if(suspended||paused||await getLocal('paused'))result=fail('paused');
    else if(msg.op==='verify'){
      const tab=await currentTab(),permission=await inspect(tab);
      if(!active||active.token!==msg.token||active.epoch!==epoch||active.tab!==tab?.id||active.url!==tab?.url||permission.error||permission.session!==active.session)result=fail('stale');
      else result=await execute(active.tab,active.doc,{op:'guard',origin:active.origin,session:active.session,nonce:active.nonce,rev:active.rev});
    }
    else if(msg.op==='scan'&&modes.has(msg.mode))result=await scan(msg);
    else if(msg.op==='commit'&&nativeActions.has(msg.action)){
      if(active)active.until=Math.min(active.until,msg.until);
      result=await commit(msg);
    }
    send(result);
  }catch{send(fail(msg.op==='commit'?'unknown':'unavailable'));}
  finally{busyId='';}
}
async function ui(msg){
  const tab=await currentTab(), info=await inspect(tab);
  if(msg.type==='view'){
    if(!paused&&!suspended&&!port&&!info.error&&allowReconnect())connect();
    const sites=await getLocal('sites')||{};
    return {ok:true,tab:tab?.id,window:tab?.windowId,origin:info.origin||'',access:info.error||'ready',
      allowed:!!info.flags,permanent:!!info.permanent,flags:info.flags||traits(),online,paused,core,
      version:VERSION,profile:await profile(),sites:Object.keys(sites),count:scans,
      link:tab&&!info.error?cleanLink(tab.url):'',hasMark:!!tab&&!!(await getTemp('mark:'+tab.id))};
  }
  if(msg.type==='connect'){
    if(paused)return fail('paused');
    if(!online)connect();
    for(let i=0;i<74&&port&&!online;i++)await wait(100);
    return online?{ok:true}:fail('offline');
  }
  if(msg.type==='profile'){
    if(!/^[\p{L}0-9 _.-]{1,27}$/u.test(msg.value||''))return fail('profile');
    await chrome.storage.local.set({profile:msg.value});closeBridge();if(!paused)connect();
    return {ok:true};
  }
  if(msg.type==='pause'){
    paused=!!msg.value;
    invalidate();
    await chrome.storage.local.set({paused});
    if(paused){
      signal('paused');closeBridge();
      await Promise.all([...known.values()].map(detach));
    }else connect();
    await refreshState(false);
    return {ok:true};
  }
  if(msg.type==='revoke'&&site(msg.origin)===msg.origin&&msg.origin){
    await purge(msg.origin);await refreshState(false);return {ok:true};
  }
  if(!tab||tab.id!==msg.tab||tab.incognito||!info.origin||info.origin!==msg.origin)return fail('stale');
  if(msg.type==='grant'){
    const result=await persist(tab,msg.flags,!!msg.permanent);
    if(result.ok){connect();await refreshState(false);}
    return result;
  }
  if(msg.type==='read'||msg.type==='tool')return useReader(msg,tab,info);
  if(msg.type!=='quick'||info.error)return fail(info.error||'blocked');
  if(busyId)return fail('busy');
  busyId='popup';
  try{
    if(msg.op==='links'||msg.op==='controls'||msg.op==='selection'||msg.op==='compare'){
      const result=await scan({mode:msg.op,hint:clean(msg.hint,96),limit:Number.isFinite(msg.limit)&&msg.limit>0?Math.min(1e8,msg.limit):0});
      if(!result.ok)return result;
      const {items,selection,token}=result.page;
      if(msg.op==='compare'&&active?.token===token){
        return {ok:true,items:active.items.map(x=>({...describe(x),price:x.price,url:x.url})),token};
      }
      return {ok:true,items,selection,token};
    }
    if(msg.op==='show'&&active&&msg.token===active.token){
      return await commit({...stamp(active),action:'show',ref:msg.ref});
    }
    if(msg.op==='mark'||msg.op==='restore'){
      const result=await scan({mode:msg.op});
      if(!result.ok)return result;
      return await commit({...stamp(active),action:msg.op});
    }
    return fail('blocked');
  }finally{busyId='';}
}
chrome.runtime.onMessage.addListener((msg,sender,respond)=>{
  if(sender.id!==chrome.runtime.id)return;
  if(msg?.type==='dirty'&&sender.tab&&sender.frameId===0){
    const r=known.get(sender.tab.id);
    if(!r||r.nonce!==msg.nonce||r.doc!==sender.documentId)return;
    if(active?.tab===r.tab&&active.nonce===r.nonce){invalidate();signal('changed');}
    respond({ok:true});return;
  }
  if(!['popup.html','panel.html'].some(p=>sender.url===chrome.runtime.getURL(p)))return;
  ui(msg).then(respond,()=>respond(fail('unavailable')));
  return true;
});
