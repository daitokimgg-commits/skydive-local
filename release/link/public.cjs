'use strict';
const fs=require('node:fs'),path=require('node:path');
const fixture=require('./fixture.cjs');
const tag=process.argv[2]||'public-'+Date.now();
const catalog=require('../../training/skylink/pages.json');
const samples=[2,4,6,9,17,31,32].map(i=>catalog[i]);
const sites=[...samples.map(x=>new URL(x[1]).origin)];
const out=[];
fixture({tag,origins:sites,app:process.argv[3]},async({ctx,sw,root,ask,wait,page,link})=>{
  await ctx.route('**/*',r=>['font','image','media'].includes(r.request().resourceType())?r.abort():r.continue());
  await link();
  for(const [kind,url,pattern] of samples){
    const origin=new URL(url).origin;
    const record={origin,kind,result:'unavailable'};
    try{
      const response=await page.goto(url,{waitUntil:'domcontentloaded',timeout:14500});
      record.http=response?.status();
      if(record.http!==200||new URL(page.url()).origin!==origin){record.result='blocked';continue;}
      await page.waitForLoadState('load',{timeout:4500}).catch(()=>{});
      await wait(1200);
      const grant=await sw.evaluate(async()=>persist(await currentTab(),{},true));
      if(!grant.ok){record.result=grant.code;continue;}
      const t=Date.now();
      let scan=await ask('scan');
      for(let n=0;n<4&&['stale','loading'].includes(scan.code);n++){await wait(2100);scan=await ask('scan');}
      record.ms=Date.now()-t;
      if(!scan.ok){record.result=scan.code;continue;}
      const items=scan.page.items;
      const matches=await page.evaluate(({pattern,labels})=>{
        const norm=s=>(s||'').replace(/\s+/g,' ').trim().slice(0,136);
        const good=new Set([...document.links].filter(a=>a.origin===location.origin&&new RegExp(pattern,'i').test(a.pathname))
          .flatMap(a=>[a.innerText,a.getAttribute('aria-label'),a.title,a.querySelector('img')?.alt]).map(norm).filter(Boolean));
        return labels.map(x=>good.has(x));
      },{pattern,labels:items.map(x=>x.label)});
      record.links=items.length;record.cards=matches.filter(Boolean).length;
      record.top3=matches.slice(0,3).filter(Boolean).length;
      record.result=record.cards?'verified':'no-card-match';
    }catch(e){record.result=e.name==='TimeoutError'?'timeout':'unavailable';}
    finally{out.push(record);console.log(JSON.stringify(record));fs.writeFileSync(path.join(root,'public.json'),JSON.stringify(out,null,2));}
  }
  for(const k of ['anime','product','film'])if(!out.some(x=>x.kind===k&&x.result==='verified'))process.exitCode=1;
}).catch(e=>{console.error(e.message);process.exitCode=1;});
