'use strict';
const $=id=>document.getElementById(id);
const send=async msg=>{try{return await chrome.runtime.sendMessage(msg)||{code:'offline'};}catch{return {code:'offline'};}};
const error={
  stale:'Страница изменилась. Выбери фрагмент ещё раз.',offline:'Включи Sky Link в настольном Sky. Без подключения доступен поиск и краткая выжимка.',
  login:'Сайт просит войти. Продолжи в браузере.',captcha:'Сайт просит подтвердить, что ты человек.',
  protected:'Это защищённая страница или закрытые данные.',consent:'Выбери вариант согласия на сайте.',
  unavailable:'Страница не отвечает.',covered:'Этот элемент перекрыт на странице.',blocked:'Недоступно для этого элемента.',
  paused:'Sky Link на паузе. Нажми «Продолжить» в меню расширения.',noMark:'Здесь пока нет закладки.',
  noVideo:'Открой страницу с одним загруженным видео.',noYoutube:'Для этой ссылки открой видео на YouTube.',
  ambiguous:'Найдено несколько плееров. Оставь на странице один видимый плеер.',play:'Браузер не разрешил воспроизведение. Нажми на плеер.',
  article:'В меню расширения включи «Статьи».',video:'В меню расширения включи «Видео».',
  selection:'В меню расширения включи «Выделение».',permission:'Нажми значок Sky Link на нужной странице и дай доступ.',
  long:'Выдели фрагмент до 3 200 знаков.',empty:'Выдели обычный текст статьи. Формы и поля не читаются.',
  model:'Локальная модель не ответила. Проверь Ollama в Sky или выбери более короткий текст.',
  busy:'Дождись завершения текущего запроса.',notFound:'Совпадений нет. Попробуй другую формулировку.',
  restricted:'Сайт ограничил доступ.',loading:'Страница загружается.',unknown:'Действие не подтверждено. Проверь страницу.'
};
let state={},section='chat',part=false,generation=0,running=false,revision=0;
function copyButton(value){
  const button=document.createElement('button');button.className='link';button.textContent='Копировать';
  button.onclick=async()=>{try{await navigator.clipboard.writeText(value);button.textContent='Скопировано';}catch{button.textContent='Выдели текст вручную';}};
  return button;
}
function notice(text,copy=false){
  const box=$('notice');
  box.hidden=!text;box.textContent=text;
  if(copy)box.append(copyButton(text));
}
function bubble(text,user=false){
  $('intro')?.remove();const box=document.createElement('div');box.className='bubble'+(user?' user':'');
  box.textContent=text;$('stream').append(box);box.scrollIntoView({block:'end'});
  while($('stream').childElementCount>24)$('stream').firstElementChild.remove();
  return box;
}
function reset(){
  generation++;running=false;$('send').disabled=false;
  $('stream').replaceChildren();$('question').value='';$('clock').textContent='Узнай позицию и скорость';notice('');
  const box=document.createElement('div');box.id='intro';
  const orbit=document.createElement('div');orbit.className='orbit';
  const icon=document.createElement('img');icon.src='icons/sky-128.png';icon.alt='';orbit.append(icon);
  const title=document.createElement('h2');title.textContent='Что разберём вместе?';
  const desc=document.createElement('p');desc.textContent='Спроси про статью или выдели непонятный фрагмент на странице.';
  const starters=document.createElement('div');starters.className='starters';
  for(const [op,label] of [['summary','Суть статьи в трёх пунктах'],['explain','Объяснить выделенное проще'],['translate','Перевести фрагмент на русский']]){
    const b=document.createElement('button');b.textContent=label;
    b.onclick=()=>{selected(op!=='summary');if(op==='translate')$('language').value='русский';run(op);};
    starters.append(b);
  }
  box.append(orbit,title,desc,starters);$('stream').append(box);
}
function selected(on){
  part=on;$('whole').setAttribute('aria-pressed',String(!part));$('part').setAttribute('aria-pressed',String(part));$('languages').hidden=!part;
}
function sectionTo(value){
  section=value;notice('');
  document.querySelectorAll('main').forEach(x=>x.hidden=x.id!==value);
  document.querySelectorAll('nav button').forEach(x=>x.setAttribute('aria-pressed',String(x.dataset.section===value)));
  $('access').hidden=state?.access==='ready'||section==='calc'||section==='work';
  if(value==='work')renderTasks();
}
async function refresh(force=false){
  const ticket=++revision;
  const v=await send({type:'view'});
  if(!v.ok||ticket!==revision)return;
  if(force||state.tab!==v.tab||state.origin!==v.origin||state.access!==v.access||JSON.stringify(state.flags)!==JSON.stringify(v.flags))reset();
  state=v;
  $('host').textContent=(v.origin?new URL(v.origin).host:'Нет доступа')+' · '+(v.online?'Sky на связи':'локальные инструменты');
  $('access').hidden=v.access==='ready'||section==='calc'||section==='work';
  $('grantText').textContent=error[v.access]||'Дай доступ к вкладке';
  $('grant').hidden=!v.origin||v.access!=='permission';
  $('forget').hidden=!v.allowed;
}
async function run(op,args={}){
  if(running){notice(error.busy);return;}
  const chat=section==='chat';
  const hint=args.hint||'';
  const usePart=op==='translate'||op==='clip'||(part&&op!=='passages');
  if(op==='translate')selected(true);
  if(chat){
    const labels={summary:'Короткая сводка',explain:'Объясни простыми словами',translate:'Переведи на '+$('language').value,passages:'Найди в статье'};
    if(labels[op]||op==='question')bubble((labels[op]||'')+(hint?(op==='passages'?' · ':'')+hint:'')+(usePart?' · выделение':''),true);
  }
  const reply=chat?bubble('Читаю…'):null;
  if(!chat)notice('Проверяю…');
  const current=generation;
  running=true;$('send').disabled=true;
  const message={type:'tool',tab:state.tab,origin:state.origin,selected:usePart,language:$('language').value,op,...args};
  const result=await send(message);
  if(current!==generation)return;
  running=false;$('send').disabled=false;
  if(!result.ok){
    const problem=error[result.code]||'Не удалось проверить результат.';
    if(reply)reply.textContent=problem;else notice(problem);
    return;
  }
  if(op==='clip'){if(await addTask(result.text,result.url))notice('Добавлено в дела.');return;}
  if(!chat){
    if(['sources','timeLink'].includes(op))notice(result.text||'Подходящих вкладок нет.',!!result.text);
    else{$('clock').textContent=result.text;notice(op==='videoMark'?'Момент сохранён.':'');}
    return;
  }
  reply.textContent=result.text||(result.items?'Вот подходящие места. Нажми на фрагмент для перехода.':'Подсветил на странице.');
  if(result.text)reply.append(copyButton(result.text));
  for(const item of result.items||[]){
    const jump=document.createElement('button');jump.textContent=item.label;
    jump.onclick=()=>run('show',{token:result.token,ref:item.ref});reply.append(jump);
  }
  reply.scrollIntoView({block:'start'});
}
async function tasks(){return (await chrome.storage.local.get('tasks')).tasks||[];}
async function writeTasks(rows){await chrome.storage.local.set({tasks:rows});await renderTasks();}
async function addTask(text,url=''){
  const rows=await tasks();
  if(rows.length>=100){notice('Список заполнен. Удали выполненные задачи.');return false;}
  await writeTasks([{id:crypto.randomUUID(),text:text.slice(0,360),url,done:false},...rows]);return true;
}
async function renderTasks(){
  const rows=await tasks();$('tasks').replaceChildren();
  for(const row of rows){
    const line=document.createElement('div'),label=document.createElement('label'),input=document.createElement('input'),span=document.createElement('span');
    line.className='row';input.type='checkbox';input.checked=row.done;span.textContent=row.text;
    input.onchange=async()=>writeTasks((await tasks()).map(t=>t.id===row.id?{...t,done:input.checked}:t));
    label.append(input,span);line.append(label);
    if(row.url&&row.url.startsWith('https://')){
      const a=document.createElement('a');a.textContent='Источник';a.href=row.url;a.target='_blank';a.rel='noopener noreferrer';line.append(a);
    }
    const del=document.createElement('button');del.className='link';del.textContent='×';del.setAttribute('aria-label','Удалить дело');
    del.onclick=async()=>writeTasks((await tasks()).filter(t=>t.id!==row.id));line.append(del);$('tasks').append(line);
  }
}
function calculate(){
  if(!$('purchase').checkValidity()){$('total').textContent='Проверь цену, скидку и количество';return;}
  const [price,discount,delivery,count]=['price','discount','delivery','units'].map(k=>$(k).valueAsNumber);
  const full=Math.round(price*100),saving=Math.round(full*Math.round(discount*100)/10000);
  const total=full-saving+Math.round(delivery*100);
  const rub=cents=>(Math.round(cents)/100).toLocaleString('ru-RU',{style:'currency',currency:'RUB'});
  $('total').textContent='Итого '+rub(total)+'\nЗа штуку '+rub(total/count)+'\nСкидка '+rub(saving);
}
$('purchase').oninput=calculate;$('purchase').onsubmit=e=>{e.preventDefault();calculate();};
$('addTask').onsubmit=async e=>{e.preventDefault();const text=$('task').value.trim();if(text&&await addTask(text))$('task').value='';};
$('speed').onchange=()=>run('rate',{value:$('speed').value});
document.querySelectorAll('[data-section]').forEach(x=>x.onclick=()=>sectionTo(x.dataset.section));
document.querySelectorAll('[data-op]').forEach(x=>x.onclick=()=>run(x.dataset.op,{value:x.dataset.value}));
$('whole').onclick=()=>selected(false);$('part').onclick=()=>selected(true);
$('clear').onclick=reset;
$('forget').onclick=async()=>{await send({type:'revoke',origin:state.origin});await refresh(true);};
$('grant').onclick=async()=>{
  await send({type:'grant',origin:state.origin,tab:state.tab,flags:{selection:true,article:true,video:true},permanent:false});
  await refresh(true);
};
$('find').onclick=()=>{const hint=$('question').value.trim();if(hint)run('passages',{hint});else $('question').focus();};
$('ask').onsubmit=e=>{e.preventDefault();const hint=$('question').value.trim();if(hint&&!running){$('question').value='';run('question',{hint});}};
$('question').onkeydown=e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();$('ask').requestSubmit();}};
chrome.tabs.onActivated.addListener(()=>refresh(true));
chrome.tabs.onUpdated.addListener((id,changes)=>{if(id===state.tab&&(changes.status||changes.url))refresh(true);});
chrome.storage.onChanged.addListener(changes=>{
  if(changes.menuIntent?.newValue)intent();
  if(changes.sites||changes.paused)refresh(true);
});
let getting=false;
async function intent(){
  if(getting)return;getting=true;
  try{
    await refresh();
    const m=(await chrome.storage.session.get('menuIntent')).menuIntent;
    if(!m||Date.now()-m.at>12000||m.tab!==state.tab||m.origin!==state.origin)return;
    await chrome.storage.session.remove('menuIntent');
    sectionTo(m.op==='clip'?'work':'chat');selected(true);
    if(m.op==='translate')$('language').value='русский';
    await run(m.op);
  }finally{getting=false;}
}
reset();intent();
let checking=false;
async function ensureSky(){
  if(checking||document.hidden||running||!state?.allowed||state.paused||state.online)return;
  checking=true;
  try{await send({type:'connect'});await refresh();}finally{checking=false;}
}
window.addEventListener('focus',()=>refresh().then(ensureSky));
setTimeout(ensureSky,650);
