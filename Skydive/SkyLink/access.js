'use strict';
const HOST='com.skydive.sky_link', VERSION=chrome.runtime.getManifest().version;
const {site,safePage,clean,cleanLink}=SkyRules;
const fail=code=>({ok:false,code});
const wait=ms=>new Promise(r=>setTimeout(r,ms));
let port,online=false,core='',connecting=false,heartbeat,epoch=0,active,known=new Map(),paused=false;
let lastChange=0,focusTimer;
const onceKey=id=>'once:'+id;
function traits(flags) {
  return {selection:flags?.selection===true,actions:flags?.actions===true,fields:flags?.fields===true,article:flags?.article===true,video:flags?.video===true};
}
const getLocal=async k=>(await chrome.storage.local.get(k))[k];
const getTemp=async k=>(await chrome.storage.session.get(k))[k];
const profile=async()=>clean(await getLocal('profile')||'Основной',27);
async function currentTab(){
  const [tab]=await chrome.tabs.query({lastFocusedWindow:true,active:true});
  if(!tab||tab.incognito||tab.discarded||tab.id<0)return null;
  return tab;
}
async function inspect(tab){
  if(!tab||tab.incognito||tab.discarded)return {error:'unavailable'};
  const origin=site(tab.url);
  if(!origin)return {error:tab.url?'restricted':'permission'};
  const key=onceKey(tab.id);
  const once=await getTemp(key);
  if(once&&once.origin!==origin)await chrome.storage.session.remove(key);
  const sites=await getLocal('sites')||{};
  const permanent=!!sites[origin]&&await chrome.permissions.contains({origins:[origin+'/*']});
  const flags=permanent?sites[origin]:once?.origin===origin?once:null;
  if(!flags)return {origin,error:'permission'};
  const result={origin,flags:traits(flags),permanent,session:flags.session};
  if(paused||await getLocal('paused'))return {...result,error:'paused'};
  if(!safePage(tab.url))return {...result,error:'protected'};
  if(tab.status!=='complete'||tab.pendingUrl)return {...result,error:'loading'};
  return result;
}
async function persist(tab,options,permanent){
  const origin=site(tab?.url);
  if(!origin||tab.incognito||!safePage(tab.url))return fail('protected');
  if(permanent&&!await chrome.permissions.contains({origins:[origin+'/*']}))return fail('permission');
  invalidate();
  const entry={...traits(options),origin,session:crypto.randomUUID()};
  if(permanent){
    const sites=await getLocal('sites')||{};
    sites[origin]=entry;
    await chrome.storage.local.set({sites});
    await chrome.storage.session.remove(onceKey(tab.id));
  } else {
    await chrome.storage.session.set({[onceKey(tab.id)]:entry});
  }
  paused=false;
  await chrome.storage.local.set({paused:false});
  return {ok:true};
}
async function purge(origin,removeGrant=true){
  invalidate();
  const sites=await getLocal('sites')||{};
  delete sites[origin];
  await chrome.storage.local.set({sites});
  const keys=Object.entries(await chrome.storage.session.get(null)).filter(([,v])=>v?.origin===origin).map(([k])=>k);
  if(keys.length)await chrome.storage.session.remove(keys);
  const tabs=[...known.values()].filter(r=>r.origin===origin);
  await Promise.all(tabs.map(r=>detach(r)));
  if(removeGrant&&site(origin)===origin)await chrome.permissions.remove({origins:[origin+'/*']}).catch(()=>{});
}
function invalidate(){
  epoch++;active=undefined;
  if(typeof readerJob!=='undefined'&&readerJob){post({type:'cancelRead',id:readerJob.id});finishReader({id:readerJob.id,ok:false,code:'stale'});}
}
async function detach(r){
  known.delete(r.tab);
  await execute(r.tab,r.doc,{op:'detach',origin:r.origin}).catch(()=>{});
}
async function execute(tabId,documentId,args){
  const result=await chrome.scripting.executeScript({target:documentId?{tabId,documentIds:[documentId]}:{tabId,frameIds:[0]},world:'ISOLATED',func:skyPage,args:[args]});
  const frame=result[0];
  if(result.length!==1||!frame?.documentId||frame.frameId!==0||documentId&&documentId!==frame.documentId||!frame.result)return fail('stale');
  return {...frame.result,doc:frame.documentId};
}
function post(obj){
  try{port?.postMessage({v:1,...obj});}catch{}
}
function signal(code){
  if(online)post({type:'state',code,origin:code==='ready'?lastOrigin:''});
}
let lastOrigin='';
function closeBridge(){
  online=false;
  if(typeof readerJob!=='undefined'&&readerJob)finishReader({id:readerJob.id,ok:false,code:'offline'});
  const old=port;
  port=undefined;
  if(old)try{old.disconnect();}catch{}
  clearTimeout(heartbeat);invalidate();
}
let backoff=0, retryBridge;
function reconnectAfterDrop(){
  clearTimeout(retryBridge);
  if(paused||backoff>=5)return;
  retryBridge=setTimeout(()=>refreshState(true),[1200,2400,5000,8500,14000][backoff++]);
}
function connect(){
  if(port||connecting||paused)return;
  connecting=true;lastAttempt=Date.now();
  try{
    const p=chrome.runtime.connectNative(HOST);
    port=p;
    p.onDisconnect.addListener(()=>{
      void chrome.runtime.lastError;
      if(p!==port)return;
      closeBridge();updateBadge('offline');reconnectAfterDrop();
    });
    p.onMessage.addListener(msg=>{
      if(port!==p||msg?.v!==1)return;
      if(msg.type==='answer'){finishReader(msg);return;}
      if(msg.type==='welcome'){
        clearTimeout(retryBridge);backoff=0;suspended=false;online=true;core=clean(msg.version,18);clearTimeout(heartbeat);
        refreshState(false);
      }else if(msg.type==='request'&&online)routeNative(msg,p);
      else if(msg.type==='cancel'&&busyId===msg.id)invalidate();
      else if(msg.type==='suspend'){invalidate();suspended=true;updateBadge('paused');}
      else if(msg.type==='resume'){suspended=false;refreshState(false);}
    });
    heartbeat=setTimeout(()=>{if(port===p&&!online){closeBridge();updateBadge('offline');reconnectAfterDrop();}},8000);
    profile().then(name=>{if(port===p)post({type:'hello',version:VERSION,profile:name,client:/Edg\//.test(navigator.userAgent)?'Edge':'Chrome'});});
  }catch{closeBridge();}finally{connecting=false;}
}
let suspended=false,lastAttempt=0;
function allowReconnect(){return Date.now()-lastAttempt>15000;}
function updateBadge(code){
  const good=code==='ready',stop=code==='paused';
  chrome.action.setBadgeBackgroundColor({color:good?'#00786D':stop?'#9A681D':'#464F65'}).catch(()=>{});
  chrome.action.setBadgeText({text:good?'ON':stop?'Ⅱ':code==='offline'?'·':''}).catch(()=>{});
}
async function refreshState(reconnect){
  const token=++lastChange;
  try{
    paused=!!await getLocal('paused');
    const info=await inspect(await currentTab());
    if(token!==lastChange)return;
    const code=paused||suspended?'paused':info.error||'ready';
    lastOrigin=info.flags?info.origin:'';
    if((reconnect||info.flags&&allowReconnect())&&code==='ready'&&!port)connect();
    signal(code);updateBadge(online||code!=='ready'?code:'offline');
  }catch{updateBadge('offline');}
}
function schedule(){
  clearTimeout(focusTimer);
  focusTimer=setTimeout(()=>refreshState(false),220);
}
chrome.tabs.onActivated.addListener(()=>{invalidate();schedule();});
chrome.windows.onFocusChanged.addListener(id=>{if(id!==chrome.windows.WINDOW_ID_NONE){invalidate();schedule();}});
chrome.tabs.onUpdated.addListener((tabId,change,tab)=>{
  if(tab.incognito)return;
  if(change.status==='loading'||change.url){
    if(active?.tab===tabId||tab.active)invalidate();
    known.delete(tabId);
    if(change.url)getTemp(onceKey(tabId)).then(x=>{
      if(x&&x.origin!==site(change.url))chrome.storage.session.remove(onceKey(tabId));
    });
  }
  if(tab.active&&(change.status||change.url))schedule();
});
chrome.tabs.onRemoved.addListener(id=>{
  if(active?.tab===id)invalidate();
  known.delete(id);
  chrome.storage.session.remove([onceKey(id),'mark:'+id,'prior:'+id,'video:'+id]);
});
chrome.tabs.onReplaced.addListener((added,removed)=>{
  invalidate();known.delete(removed);
  chrome.storage.session.remove([onceKey(removed),'mark:'+removed,'prior:'+removed,'video:'+removed]);
});
chrome.permissions.onRemoved.addListener(async change=>{
  if(!change.origins?.length)return;
  invalidate();
  for(const origin of Object.keys(await getLocal('sites')||{})){
    if(!await chrome.permissions.contains({origins:[origin+'/*']}))await purge(origin,false);
  }
  schedule();
});
chrome.runtime.onStartup.addListener(()=>refreshState(true));
chrome.runtime.onInstalled.addListener(()=>refreshState(false));
chrome.storage.local.setAccessLevel({accessLevel:'TRUSTED_CONTEXTS'}).catch(()=>{});
