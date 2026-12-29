/* Read-only public catalogues with a disposable headless profile. No interaction with gates.
   Keep numeric features and route labels only. Raw labels, target URLs and HTML are discarded. */
const {chromium}=require('playwright'),fs=require('node:fs'),path=require('node:path');
const feed=require('./pages.json');
const extract=fs.readFileSync(path.resolve(__dirname,'../../Skydive/SkyLink/page.js'),'utf8').replace(/^'use strict';/,'');
const dest=process.argv[2]||'work/sky35-training.json';
const start=Number(process.argv[3]||0);
(async()=>{
 const browser=await chromium.launch({channel:'chromium',headless:true,args:['--disable-gpu','--mute-audio','--no-default-browser-check','--disable-background-networking']});
 const result=start?JSON.parse(fs.readFileSync(dest,'utf8')):[];
 try {
  for(let i=start;i<feed.length;i++){
    const [kind,url,pattern]=feed[i];
    const record={i,kind,host:new URL(url).hostname,status:'error',http:0,rows:[]};
    const context=await browser.newContext({locale:'ru-RU',serviceWorkers:'block',acceptDownloads:false,viewport:{width:1280,height:840}});
    try{
      await context.route('**/*',route=>['media','font','image'].includes(route.request().resourceType())?route.abort():route.continue());
      const page=await context.newPage();
      const response=await page.goto(url,{waitUntil:'domcontentloaded',timeout:14500});
      record.http=response?.status()||0;
      if(new URL(page.url()).origin!==new URL(url).origin){record.status='redirect';continue;}
      await page.waitForTimeout(1400);
      if(record.http<200||record.http>=400){record.status='http';continue;}
      const scan=await page.evaluate('('+extract+')('+JSON.stringify({origin:new URL(url).origin,session:'training',op:'scan'})+')');
      if(!scan.ok){record.status=scan.code;continue;}
      const rule=new RegExp(pattern,'i'),seen=new Set();
      for(const row of scan.items){
        if(row.role!=='link')continue;
        const u=new URL(row.url);
        if(u.origin!==new URL(url).origin||seen.has(u.pathname))continue;
        seen.add(u.pathname);
        record.rows.push([Number(rule.test(u.pathname)),...row.features]);
      }
      record.status=record.rows.some(r=>r[0])?'sample':'no-matches';
    }catch(error){record.status=error.name==='TimeoutError'?'timeout':String(error.message).match(/net::([A-Z_]+)/)?.[1]||'unavailable';}
    finally {
      await context.close();
      console.log(i,record.host,record.status,record.http,record.rows.length,record.rows.filter(r=>r[0]).length);
      result[i]=record;
      fs.writeFileSync(dest,JSON.stringify(result,null,0)+'\n');
    }
  }
 }finally {await browser.close();}
})().catch(err=>{console.error(err.message);process.exitCode=1;});
