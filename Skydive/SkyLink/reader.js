'use strict';
const mediaOps=new Set(['pauseVideo','playVideo','seek','rate','videoMark','resumePoint']);
let readerJob;
function finishReader(msg){
  if(!readerJob||msg.id!==readerJob.id)return;
  const job=readerJob;readerJob=undefined;clearTimeout(job.timer);
  job.resolve(msg.ok&&typeof msg.text==='string'?{ok:true,text:msg.text.slice(0,4800)}:fail(msg.code||'model'));
}
async function modelAnswer(task,source,language,question,origin){
  if(readerJob)return fail('busy');
  if(!online){
    connect();
    for(let i=0;i<32&&port&&!online;i++)await wait(100);
  }
  if(!online||suspended)return fail('offline');
  return new Promise(resolve=>{
    const id=crypto.randomUUID().replaceAll('-','');
    readerJob={id,resolve,timer:setTimeout(()=>{post({type:'cancelRead',id});finishReader({id,ok:false,code:'model'});},58000)};
    post({type:'read',id,task,source,language,question,origin});
  });
}
function extractive(source,question=''){
  const parts=source.split(/(?<=[.!?])\s+|\n+/u).map(s=>s.trim()).filter(s=>s.length>16);
  const freq=new Map(),query=SkyRules.tokens(question);
  for(const s of parts)for(const w of new Set(SkyRules.tokens(s)))if(w.length>4)freq.set(w,(freq.get(w)||0)+1);
  const rated=parts.map((s,i)=>{
    const words=[...new Set(SkyRules.tokens(s))];
    const total=words.reduce((n,w)=>n+Math.log(1+(freq.get(w)||0))+(query.includes(w)?8:0),0);
    return {i,s,score:total/Math.max(3,Math.sqrt(words.length))+(i===0?2:0)};
  });
  return rated.sort((a,b)=>b.score-a.score).slice(0,3).sort((a,b)=>a.i-b.i).map(r=>'• '+r.s.slice(0,280)).join('\n')||source.slice(0,500);
}
async function useReader(msg,tab,g){
  if(g.error||suspended)return fail(g.error||'paused');
  if(busyId||readerJob)return fail('busy');
  const op=msg.op;
  const hint=clean(msg.hint,320);
  busyId='reader';
  try{
    if(op==='sources'){
      const rows=[];
      for(const t of [tab,...(await tabsInScope(tab,g)).map(x=>x.tab)]){
        const url=cleanLink(t.url),title=clean(t.title,112);
        if(!url||!title||/(?:\d[ -]?){12}|@|token|password|пароль/i.test(title))continue;
        if(!rows.some(x=>x.url===url))rows.push({title,url});
      }
      return {ok:true,text:rows.map((r,i)=>(i+1)+'. '+r.title+'\n'+r.url).join('\n\n')};
    }
    if(op==='show'&&active&&msg.token===active.token)return commit({...stamp(active),action:'show',ref:msg.ref});
    if(op==='show')return fail('stale');
    if(mediaOps.has(op)||op==='timeLink'||op==='video'){
      const result=await scan({mode:'video'});
      if(!result.ok)return result;
      if(op==='video')return {ok:true,text:active.position};
      if(op==='timeLink'){
        const url=new URL(tab.url);
        if(!/^(www\.|m\.)?youtube\.com$/.test(url.hostname))return fail('noYoutube');
        const id=url.searchParams.get('v')||url.pathname.match(/^\/shorts\/([\w-]+)/)?.[1];
        if(!id||!/^[\w-]{11}$/.test(id))return fail('noYoutube');
        return {ok:true,text:'https://www.youtube.com/watch?v='+id+'&t='+active.seconds+'s'};
      }
      return await commit({...stamp(active),action:op,value:msg.value});
    }
    if(op==='passages'){
      if(!hint)return fail('empty');
      const result=await scan({mode:'passages',hint});
      if(!result.ok)return result;
      return {ok:true,items:result.page.items,token:result.page.token};
    }
    if(!['summary','explain','translate','question','clip'].includes(op))return fail('blocked');
    if(msg.selected!==true&&['translate','clip'].includes(op))return fail('selection');
    if(op==='question'&&!hint)return fail('empty');
    const mode=msg.selected?'selection':op==='question'?'question':'article';
    const result=await scan({mode,hint});
    if(!result.ok)return result;
    const source=msg.selected?result.page.selection:result.page.text;
    if(!source)return fail('empty');
    if(op==='clip')return {ok:true,text:source.slice(0,360),url:cleanLink(tab.url)};
    const ticket=epoch;
    const answer=await modelAnswer(op,source,clean(msg.language,24),hint,g.origin);
    if(!await unchanged(tab,g,ticket))return fail('stale');
    if(!answer.ok&&op==='summary'&&!['stale','paused'].includes(answer.code))return {ok:true,text:'Главные фразы из текста · без модели\n'+extractive(source)};
    return answer;
  }finally{busyId='';}
}
chrome.runtime.onInstalled.addListener(()=>{
  chrome.contextMenus.removeAll(()=>{
    for(const [id,title] of [['explain','Объяснить простыми словами'],['translate','Перевести на русский'],['clip','Добавить в дела']]){
      chrome.contextMenus.create({id:'sky-'+id,title,contexts:['selection'],documentUrlPatterns:['https://*/*']});
    }
  });
});
chrome.contextMenus.onClicked.addListener((info,tab)=>{
  if(tab?.incognito||info.frameId>0||!site(tab?.url)||!String(info.menuItemId).startsWith('sky-'))return;
  const opening=chrome.sidePanel.open({windowId:tab.windowId});
  const intent={tab:tab.id,origin:site(tab.url),op:String(info.menuItemId).slice(4),at:Date.now()};
  chrome.storage.session.set({menuIntent:intent});
  opening.catch(()=>{});
});
