'use strict';
const $=id=>document.getElementById(id);
const send=async message=>{
  try{return await chrome.runtime.sendMessage(message)||{ok:false,code:'offline'};}
  catch{return {ok:false,code:'offline'};}
};
const errors={
  stale:'Вкладка или страница изменилась. Выбери действие заново.',
  offline:'Открой Sky и включи Sky Link на главном экране. Локальные действия доступны и без связи.',
  permission:'Доступ не выдан. Открой сайт и нажми значок Sky Link.',
  loading:'Страница ещё загружается.',login:'Сайт просит войти. Продолжи вход в браузере.',
  consent:'Сайт запрашивает согласие. Выбери вариант на странице.',paused:'Работа приостановлена.',
  protected:'Защищённая страница или данные. Действие остановлено.',captcha:'Сайт просит пройти проверку.',
  restricted:'Страница ограничена или недоступна.',covered:'Элемент перекрыт другим окном на странице.',
  unavailable:'Страница недоступна расширению.',empty:'Сначала выдели обычный текст.',
  noMark:'Сначала запомни место на этой странице.',busy:'Дождись завершения предыдущего шага.',
  profile:'Введи имя без специальных символов.',unknown:'Сайт не подтвердил результат. Проверь страницу.'
};
let state;
$('panel').onclick=()=>chrome.sidePanel.open({windowId:state.window}).then(()=>window.close(),()=>note('Открой боковую панель Sky Link в меню браузера.',true));
function note(message,problem=false){
  $('message').hidden=!message;$('message').dataset.error=problem?'yes':'no';$('message').textContent=message||'';
}
function check(r){
  if(!r?.ok){note(errors[r?.code]||'Действие недоступно для этой страницы.',true);return false;}
  return true;
}
async function render(){
  const v=await send({type:'view'});
  if(!check(v))return;
  state=v;
  const host=v.origin?new URL(v.origin).host:'Открой сайт';
  $('origin').textContent=host;
  $('connection').textContent=v.online?'Sky подключён · '+v.profile:v.paused?'Связь на паузе':'Sky не подключён';
  $('connection').dataset.good=v.online?'yes':'no';
  $('pause').textContent=v.paused?'Продолжить':'Пауза';
  $('connect').disabled=v.paused;
  const available=v.access==='ready';
  $('state').textContent=available?v.permanent?'Доступ к сайту':'До закрытия':v.paused?'Пауза':v.access==='permission'?'Нет доступа':'Ограничено';
  $('state').dataset.good=available?'yes':'no';
  $('desc').textContent=available?'Sky видит названия элементов. Поля заполняются только по команде, без отправки.':
    v.access==='permission'&&v.origin?'Выбери доступ для одной вкладки или запомни его на этом сайте.':' '+(errors[v.access]||'Открой обычную страницу HTTPS.');
  $('grants').hidden=!v.origin||v.paused||!['permission','ready'].includes(v.access);
  $('quick').hidden=!available;
  $('once').textContent=v.allowed?'Сохранить':'Для вкладки';
  $('once').hidden=!!v.permanent;
  $('always').textContent=v.permanent?'Сохранить настройки сайта':'Для сайта';
  $('always').className=v.permanent?'primary grow':'secondary grow';
  $('revoke').hidden=!v.allowed;
  $('restore').disabled=!v.hasMark;
  $('copy').disabled=!v.link;
  for(const key of ['selection','actions','fields','article','video'])$(key).checked=!!v.flags[key];
  $('profile').value=v.profile;
  $('sites').replaceChildren();
  for(const origin of v.sites){
    const row=document.createElement('div'),action=document.createElement('button');
    action.className='link';action.textContent='Отключить';
    action.onclick=()=>revoke(origin);
    row.className='row';row.append(new URL(origin).host,action);$('sites').append(row);
  }
  $('version').textContent='Расширение '+v.version+' · Sky '+(v.online?v.core:'вне сети');
  $('hint').textContent=available?'Скажи «Скай, покажи ссылки в браузере»':'Sky работает только с разрешёнными сайтами.';
}
async function grant(permanent){
  const flags=Object.fromEntries(['selection','actions','fields','article','video'].map(k=>[k,$(k).checked]));
  const {origin,tab}=state;
  if(permanent&&!state.permanent){
    try{
      if(!await chrome.permissions.request({origins:[origin+'/*']})){note(errors.permission,true);return;}
    }catch{note(errors.permission,true);return;}
  }
  if(check(await send({type:'grant',origin,tab,flags,permanent}))){
    note('Настройки сохранены.');setTimeout(render,520);
  }
  await render();
}
async function revoke(origin){
  $('results').replaceChildren();
  if(check(await send({type:'revoke',origin})))note('Доступ отключён.');
  await render();
}
async function quick(op,options={}){
  const reply=await send({type:'quick',op,tab:state.tab,origin:state.origin,...options});
  const list=$('results');list.replaceChildren();
  if(!check(reply))return;
  if(reply.items){
    note(reply.items.length?(op==='compare'?'Цены на разрешённых вкладках, от меньшей к большей.':'Нажми строку, чтобы подсветить элемент на странице.'):
      op==='compare'?'Нет подходящих карточек с однозначной ценой в рублях.':'Подходящих элементов нет.');
    for(const entry of reply.items){
      const row=document.createElement(op==='compare'?'p':'button');
      row.textContent=entry.label+(entry.price?' · '+entry.price.toLocaleString('ru-RU')+' ₽':'');
      if(op!=='compare')row.onclick=()=>quick('show',{token:reply.token,ref:entry.ref});
      list.append(row);
    }
    list.scrollIntoView({block:'nearest'});
  }else if(op==='show')note('Элемент подсвечен.');
  else if(op==='mark'){note('Место сохранено до закрытия вкладки.');$('restore').disabled=false;}
  else if(op==='restore')note('Вернул на сохранённое место.');
}
$('pause').onclick=async()=>{if(check(await send({type:'pause',value:!state.paused}))){$('results').replaceChildren();note('');await render();}};
$('connect').onclick=async()=>{note('Проверяю связь…');if(check(await send({type:'connect'})))note('Связь со Sky установлена.');await render();};
$('once').onclick=()=>grant(false);
$('always').onclick=()=>grant(true);
$('revoke').onclick=()=>revoke(state.origin);
for(const op of ['mark','restore','links','controls'])$(op).onclick=()=>quick(op);
$('copy').onclick=async()=>{
  if(!state.link)return;
  try{await navigator.clipboard.writeText(state.link);note('Ссылка скопирована без рекламных меток.');}
  catch{note('Нет доступа к буферу обмена.',true);}
};

$('profileForm').onsubmit=async e=>{
  e.preventDefault();
  if(check(await send({type:'profile',value:$('profile').value.trim()}))){note('Имя сохранено.');setTimeout(render,600);}
};
render();
(async()=>{
  const v=await send({type:'view'});
  if(!v.online&&!v.paused&&v.allowed){await send({type:'connect'});await render();}
})();
