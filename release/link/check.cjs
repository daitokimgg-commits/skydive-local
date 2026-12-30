'use strict';
const fs=require('node:fs'),path=require('node:path');
const fixture=require('./fixture.cjs');
const tag=process.argv[2]||'e2e-'+Date.now();
const origins=['https://catalog.example','https://www.ozon.ru','https://www.youtube.com','https://books.example'];
const article=Array.from({length:160},(_,i)=>'<h2>Раздел '+i+'</h2><p>Описание раздела '+i+'. Здесь самостоятельный текст про календарь, полевые наблюдения, дату и записи для отчёта.</p>').join('');
const base='<!doctype html><meta charset="utf-8"><style>body{font:18px Arial;margin:20px}a,button,input,select{margin:8px;display:inline-block;padding:6px}p{margin:22px}</style>';
const html=base+'<title>Демонстрация</title><main><button>Оглавление</button><button>Далее</button><button>Далее</button><button style="display:none">Оглавление</button><button>Купить</button><a href="/abc">Первая ссылка</a><a href="/xyz">Вторая ссылка</a><a href="/logout">Выйти</a><a href="https://elsewhere.example/">Внешняя</a><input type="text" aria-label="Тема"><select aria-label="Жанр"><option>Все</option><option>Комедия</option></select><details><summary>Описание</summary>Подробнее</details><article>'+article+'<p id="end">Термодинамика изучает теплоту и работу. Тепло от горячего тела переходит к холодному.</p></article></main>';
const offer=(name,price,id)=>'<article><a href="/product/'+id+'">'+name+'</a><b>'+price+' ₽</b></article>';
const records=[];
function ok(pass,name,info=''){
  records.push({name,pass:!!pass,info});
  console.log(pass?'PASS':'FAIL',name,info);
}
const configs={article:true,selection:true,fields:true,actions:true,video:true};
fixture({origins,app:process.argv[3],tag},async({ctx,sw,id,ask,root,page,wait,link})=>{
 const issues=[];
 ctx.on('weberror',e=>issues.push(e.error().message.slice(0,200)));
 ctx.on('page',p=>p.on('pageerror',err=>issues.push(err.message)));
 const seen=[];
 await ctx.route('**/*',route=>{
   const url=new URL(route.request().url());
   if(url.protocol==='chrome-extension:')return route.continue();
   if(!origins.includes(url.origin))return route.abort();
   if(route.request().isNavigationRequest())seen.push(url.href);
   let body=html;
   if(url.hostname==='www.ozon.ru'){
     body=base+'<title>Товары</title>'+offer('Мышь Logitech G1020','100','111')+offer('Мышь Logitech G102',url.pathname==='/second'?'1 250':'1 600','200')+offer('Мышь Logitech G102','2 200','300')+'<article><a href="/product/900">Мышь Logitech G102</a><b>900 ₽ 1 800 ₽</b></article>';
   }else if(url.hostname==='www.youtube.com'){
     body=base+'<title>Синтетическое немое видео</title><video id="v" width="640" height="360" muted></video>';
   }else if(url.pathname!=='/home')body=base+'<title>Открыто</title><p>Переход завершён</p>';
   return route.fulfill({contentType:'text/html; charset=utf-8',body});
 });
 const go=async url=>{await page.goto(url);await wait(320);};
 async function grant(flags=configs){
   return sw.evaluate(async flags=>persist(await currentTab(),flags,true),flags);
 }
 const speak=line=>ask('speak',{line:'в браузере '+line});
 const check=async(line,name,expect=true)=>{
   const reply=await speak(line);
   ok(reply.ok===expect,name,reply.reply.slice(0,85));return reply;
 };
 async function panel(file){
   const ready=ctx.waitForEvent('page');
   await sw.evaluate(file=>chrome.tabs.create({active:false,url:chrome.runtime.getURL(file)}),file);
   const p=await ready;await p.waitForLoadState('domcontentloaded');await wait(320);return p;
 }
 const quick=(op,args={})=>sw.evaluate(async({op,args})=>{
   const v=await ui({type:'view'});
   return ui({type:'tool',tab:v.tab,origin:v.origin,op,...args});
 },{op,args});
 await go(origins[0]+'/home?utm_source=sky&x=3');
 await link();
 ok((await ask('ping')).check==='pong','real native messaging handshake and reply');
 ok((await ask('scan')).code==='permission','no implicit read even with QA origin');
 await grant({});await wait(200);
 await check('прочитай выделение','selection permission denied',false);
 await check('заполни в поле Тема текст тест'.replace('заполни','введи'),'fields permission denied',false);
 await check('найди в статье термодинамика','article permission denied',false);
 await grant();
 const context=await check('что открыто','page context');
 ok(context.reply.includes('Демонстрация')&&!context.reply.includes('utm_source'),'omit URL query');
 const popup=await panel('popup.html');
 await popup.setViewportSize({width:386,height:590});
 await popup.screenshot({path:path.join(root,'popup.png'),fullPage:true});
 ok(await popup.locator('.choices label').evaluateAll(rows=>rows.length===5&&rows.every(e=>parseFloat(getComputedStyle(e).borderRadius)>=e.offsetHeight/2&&e.scrollWidth<=e.clientWidth+1&&parseFloat(getComputedStyle(e.firstElementChild).borderRadius)>=50)),'all permission chips are rounded and fit');
 await popup.locator('#selection').uncheck();
 await popup.screenshot({path:path.join(root,'permissions.png'),fullPage:true});
 await popup.locator('#selection').check();
 ok((await popup.locator('#origin').innerText())==='catalog.example','real popup displays granted site');
 const side=await panel('panel.html');
 await side.setViewportSize({width:386,height:740});
 await side.screenshot({path:path.join(root,'panel.png')});
 await side.locator('[data-section="calc"]').click();
 for(const [key,val] of Object.entries({price:2000,discount:20,delivery:100,units:5}))await side.locator('#'+key).fill(String(val));
 const total=(await side.locator('#total').innerText()).replace(/\s/g,'');
 ok(total.includes('1700,00')&&total.includes('340,00')&&total.includes('400,00'),'purchase calculator incl shipping and unit cost',total);
 await side.locator('[data-section="work"]').click();await side.locator('#task').fill('Отправить макет');await side.locator('#addTask button').click();
 await side.locator('#tasks input').check();await wait(140);
 ok(await side.locator('#tasks input').isChecked(),'task completed in browser sidebar');
 await side.locator('#tasks button').click();
 await side.locator('[data-section="chat"]').click();
 await side.locator('#question').fill('термодинамика');await side.locator('#find').click();
 await wait(420);
 ok((await side.locator('#stream').innerText()).includes('горячего тела'),'sidebar finds passage near end of long page');
 await side.screenshot({path:path.join(root,'search.png')});
 await side.close();await popup.close();
 ok((await sw.evaluate(async()=>ui({type:'view'}))).link==='https://catalog.example/home?x=3','strip tracking only');
 await check('покажи кнопку Оглавление','highlight visible only');
 await check('покажи кнопку Далее','ambiguous button refused',false);
 await check('покажи кнопку Купить','purchase button blocked',false);
 await check('введи в поле Тема текст Привет','fill empty draft without submit');
 ok(await page.locator('input').inputValue()==='Привет'&&seen.length===1,'draft text readback and no navigation');
 await check('введи в поле Тема текст Замена','do not overwrite existing draft',false);
 await check('выбери фильтр Жанр значение Комедия','filter by label');
 ok(await page.locator('select').inputValue()==='Комедия','filter readback');
 await check('раскрой Описание','expand disclosure');
 const links=await check('покажи ссылки','links');
 ok(!/Внешняя|Выйти|Купить/.test(links.reply),'risky and cross-origin links excluded');
 await page.evaluate(()=>document.querySelector('a').href='/changed');
 await check('открой ссылку 1','stale DOM refused',false);
 ok(seen.length===1,'no stale navigation');
 await page.evaluate(()=>document.querySelector('a').href='/abc');
 await wait(270);
 await check('найди в статье термодинамика','article search');
 await check('покажи фрагмент 1','jump to paragraph');
 ok(await page.evaluate(()=>scrollY>7500),'verified scroll displacement');
 await check('запомни место','reading bookmark');
 await page.evaluate(()=>scrollTo(0,0));
 await check('вернись к месту','return to reading position');
 ok(await page.evaluate(()=>scrollY>7500),'scroll readback');
 await page.evaluate(()=>{const range=document.createRange();range.selectNodeContents(document.querySelector('#end'));getSelection().removeAllRanges();getSelection().addRange(range);});
 const sel=await check('прочитай выделение','selected text only');
 ok(sel.reply.startsWith('Термодинамика')&&!sel.reply.includes('календарь'),'no unrelated selection text');
 ok((await quick('clip',{selected:true})).text?.includes('Термодинамика'),'task with selection');
 await page.evaluate(()=>scrollTo(0,0));
 await check('покажи ссылки','prepare numbered link');
 await check('открой ссылку 1','verified same-origin navigation');
 ok(page.url().endsWith('/abc'),'URL independently checked');
 await check('назад','return to prior approved address');
 await check('обнови страницу','reload and new document');
 await check('покажи ссылки','prepare permission revocation');
 await sw.evaluate(()=>purge('https://catalog.example',false));
 await check('открой ссылку 1','revoked grant cannot navigate',false);
 await grant();
 for(const [name,markup] of [['captcha','<h1>Проверка безопасности</h1>'],['login','<dialog open>Войти<input type=password></dialog>'],['protected','<input autocomplete="cc-number">'],['restricted','<h1>Access denied</h1>']]){
   await page.evaluate(s=>document.body.innerHTML=s,markup);
   const r=await ask('scan');ok(r.code===name,'wall '+name,r.code);
 }
 await go(origins[1]+'/home');await grant();
 await check('найди товар G102','site-specific search');
 ok(new URL(page.url()).searchParams.get('text')?.toLowerCase()==='g102','query sent only to authorized provider');
 const results=await check('покажи результаты товар G102 до 2000','model and price boundary');
 ok(!results.reply.includes('G1020')&&!results.reply.includes('2200')&&results.reply.includes('1600')&&!results.reply.includes('900'),'reject variant, over budget and ambiguous prices');
 const second=await ctx.newPage();await second.goto(origins[1]+'/second');await page.bringToFront();await wait(520);
 const offers=await check('сравни цены на G102','compare across permitted tabs');
 ok(offers.reply.includes('1250')&&!offers.reply.includes('G1020'),'lowest valid offer');
 const shop=await panel('panel.html');
 await shop.setViewportSize({width:372,height:790});
 await shop.locator('[data-section=calc]').click();
 await shop.locator('#model').fill('Logitech G-102');
 await shop.locator('#budget').fill('1450');
 await shop.locator('#compare').click();
 await shop.waitForFunction(()=>!document.querySelector('#compare').disabled);
 const cards=shop.locator('#offers a');
 ok(await cards.count()===1&&/1\D?250/.test(await cards.first().innerText())&&/product\/200/.test(await cards.first().getAttribute('href')),'price panel links exact budget match');
 await wait(340);await shop.screenshot({path:path.join(root,'prices.png')});
 await shop.close();
 const sources=await quick('sources');
 ok(sources.text?.includes('second')&&sources.text.includes('search'),'collect permitted sources only');
 await check('покажи ссылки','prepare tab race');
 await second.bringToFront();await wait(200);
 await check('открой ссылку 1','switched tab invalidates target',false);
 await page.bringToFront();await wait(200);
 await check('покажи вкладки','authorized tab list');await check('открой вкладку 1','switch and verify');
 await page.bringToFront();await second.close();await wait(160);
 await go(origins[2]+'/watch?v=abcdefghijkl'.slice(0,-1));await grant();
 await page.evaluate(async()=>{
    const canvas=document.createElement('canvas');canvas.width=640;canvas.height=360;
    const c=canvas.getContext('2d'),stream=canvas.captureStream(12),v=document.querySelector('video');
    const recorder=new MediaRecorder(stream,{mimeType:'video/webm;codecs=vp8'}),chunks=[];
    recorder.ondataavailable=e=>chunks.push(e.data);
    const stop=new Promise(done=>{recorder.onstop=done;});
    recorder.start();
    for(let i=0;i<24;i++){c.fillStyle=i%2?'#253341':'#253342';c.fillRect(0,0,640,360);await new Promise(r=>setTimeout(r,90));}
    recorder.stop();await stop;stream.getTracks().forEach(t=>t.stop());
    v.src=URL.createObjectURL(new Blob(chunks,{type:'video/webm'}));await v.play();v.pause();
    if(!isFinite(v.duration)){v.currentTime=1e5;await new Promise(r=>setTimeout(r,300));v.currentTime=0;}
  });
 await wait(280);
 await check('позиция видео','HTML5 player status');
 await check('скорость видео 1,5','set and verify video speed');
 ok(await page.evaluate(()=>document.querySelector('video').playbackRate===1.5),'video rate observed on element');
 await check('перемотай видео вперед на 1 секунду','seek forward');
 await check('запомни момент','save timestamp');
 const timed=await quick('timeLink');ok(timed.text?.includes('&t=1s'),'YouTube timestamp URL',timed.text||timed.code);
 await check('перемотай видео назад на 1 секунду','seek back');
 await check('вернись к моменту','restore timestamp');
 await check('продолжи видео','play muted fixture');
 await check('поставь видео на паузу','pause muted fixture');
 const before=await sw.evaluate(()=>scans);await wait(1200);ok((await sw.evaluate(()=>scans))===before,'idle does not rescan DOM');
 await ask('suspend');await wait(170);ok(!(await ask('status')).online,'session suspension');
 await ask('resume');await wait(200);ok((await ask('ping')).ok,'resume only on fresh request');
 await sw.evaluate(()=>closeBridge());await wait(360);ok(!(await ask('status')).online,'disconnect reports offline');
 await link();ok((await ask('ping')).ok,'explicit reconnect');
 ok(!issues.length,'no unexpected page errors',issues.join(' ').slice(0,150));
}).catch(e=>{console.error(e.message.slice(0,560));ok(false,'harness',e.message.slice(0,200));})
.finally(()=>{
 const folder=path.resolve('work',tag);
 fs.writeFileSync(path.join(folder,'results.json'),JSON.stringify(records,null,2));
 console.log('checks',records.length,'failed',records.filter(r=>!r.pass).length);
 if(records.some(x=>!x.pass))process.exitCode=1;
});
