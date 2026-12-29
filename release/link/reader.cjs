'use strict';
const fs=require('node:fs'),path=require('node:path');
const fixture=require('./fixture.cjs');
const tag=process.argv[2]||'reader-'+Date.now();
const article='<meta charset=utf-8><title>Статья</title><article><h1>Наблюдения за водой</h1><p id="a">Water freezes at zero degrees Celsius under normal atmospheric pressure.</p><p id="b">Испарение — это переход жидкости в газ. Оно может происходить ниже температуры кипения. Солнце нагревает воду, а воздух уносит водяной пар.</p><p>На учебной станции за сутки уровень воды упал на 7 миллиметров. Дождя в этот день не было.</p><p>В отчёте сравнивали влажность воздуха, ветер и температуру.</p></article>';
const logs=[];
fixture({tag,origins:['https://read.example'],app:process.argv[3]},async({ctx,sw,link,root,ask,wait,page})=>{
 await page.route('https://read.example/**',r=>r.fulfill({contentType:'text/html; charset=utf-8',body:article}));
 await page.goto('https://read.example/story');await link();
 await sw.evaluate(async()=>persist(await currentTab(),{selection:true,article:true},true));
 await wait(450);
 const select=sel=>page.evaluate(sel=>{const r=document.createRange();r.selectNodeContents(document.querySelector(sel));getSelection().removeAllRanges();getSelection().addRange(r);},sel);
 async function panel(op,selected=false,hint=''){
  return sw.evaluate(async args=>{
    const v=await ui({type:'view'});
    return ui({type:'tool',...args,tab:v.tab,origin:v.origin,language:'русский'});
  },{op,selected,hint});
 }
 function check(name,text,test){
   logs.push({name,ok:test(text),text});console.log(name,test(text),text.slice(0,125));
   fs.writeFileSync(path.join(root,'reader.json'),JSON.stringify(logs,null,2));
 }
 await select('#a');
 const t=await panel('translate',true);
 check('translate',t.text||t.code,v=>/вод/i.test(v)&&/замерз|кристалл|превращ/i.test(v)&&/нул|0/i.test(v));
 await select('#b');
 const explain=await ask('speak',{line:'в браузере объясни выделенный текст простыми словами'});
 check('explain',explain.reply,v=>explain.ok&&/пар|газ/i.test(v)&&/вод|жидк/i.test(v)&&!/миллиметр/i.test(v));
 const s=await panel('summary');
 check('summary',s.text||s.code,v=>/вод|испар/i.test(v)&&/(?:7|семь)\s*(миллиметр|мм)/iu.test(v)&&!v.includes('без модели'));
 const q=await panel('question',false,'На сколько миллиметров упал уровень воды за сутки?');
 check('question',q.text||q.code,v=>v.includes('7')&&/миллиметр|мм/i.test(v));
 const prev=await panel('clip',true);
 check('selected independent',prev.text||prev.code,v=>v.startsWith('Испарение')&&!v.includes('учебной'));
 if(logs.some(m=>!m.ok))process.exitCode=1;
}).catch(e=>{console.error(e.message);process.exitCode=1;});
