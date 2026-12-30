'use strict';
// A public, read-only smoke test. No accounts, no purchases and no local browser profile.
const fixture=require('./fixture.cjs');
const url='https://www.chitai-gorod.ru/catalog/books';
fixture({tag:process.argv[2]||'qa-public-offers-'+Date.now(),origins:[new URL(url).origin],app:process.argv[3]},async({ctx,sw,link,page,wait})=>{
 await ctx.route('**/*',r=>['font','image','media'].includes(r.request().resourceType())?r.abort():r.continue());
 await link();
 const res=await page.goto(url,{waitUntil:'domcontentloaded',timeout:17000});
 if(res?.status()!==200||new URL(page.url()).origin!==new URL(url).origin)throw Error('catalog unavailable');
 await page.waitForLoadState('load',{timeout:14000}).catch(()=>{});
 await wait(1900);
 const grant=await sw.evaluate(async()=>persist(await currentTab(),{},true));
 if(!grant.ok)throw Error(grant.code);
 const rows=await page.evaluate(()=>{
   const seen=new Set(),rows=[];
   for(const a of document.querySelectorAll('a[href*="/product/"]')){
     const label=(a.innerText||a.getAttribute('aria-label')||a.title||a.querySelector('img')?.alt||'').trim();
     if(!label||label.length>100||seen.has(a.pathname))continue;
     let parent=a;
     for(let i=0;i<6&&parent;i++,parent=parent.parentElement){
       const visible=(parent.innerText||'').trim();
       if(!visible.includes('₽')||visible.length>620)continue;
       if(new Set([...parent.querySelectorAll('a[href*="/product/"]')].map(e=>e.pathname)).size>1)break;
       const prices=[...visible.matchAll(/(?:^|\n)([0-9][0-9 \u00a0\u202f]*)\s*₽/g)].map(m=>Number(m[1].replace(/\s/g,'')));
       if(prices.length&&label.match(/\p{L}{4}/u)){
         rows.push({path:a.pathname,query:label.split(/\s+/).slice(0,4).join(' '),prices,
           card:parent.tagName+'.'+[...parent.classList].slice(0,2).join('.')});seen.add(a.pathname);
       }
       break;
     }
     if(rows.length===5)break;
   }
   return rows;
 });
 let matched=0;
 for(const row of rows){
   const answer=await sw.evaluate(async hint=>{
     const v=await ui({type:'view'});
     return ui({type:'quick',op:'compare',tab:v.tab,origin:v.origin,hint});
   },row.query);
   const item=answer.items?.find(i=>new URL(i.url).pathname===row.path&&row.prices.includes(i.price));
   if(item)matched++;
   console.log(row.card,answer.code||'ok',Boolean(item));
 }
 console.log('live prices checked',rows.length,'exact matches',matched);
 if(!matched)process.exitCode=1;
}).catch(e=>{console.error(e.message);process.exitCode=1;});
