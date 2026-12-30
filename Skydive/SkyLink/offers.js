'use strict';
// A user-initiated search opens only the selected store. No requests while typing.
(()=>{
  const form=$('compareForm'),input=$('model'),budget=$('budget'),output=$('offers'),status=$('offerStatus');
  const stores=[['Яндекс Маркет','market.yandex.ru'],['Ozon','www.ozon.ru'],['WB','www.wildberries.ru'],['DNS','www.dns-shop.ru']];
  const prices=new Intl.NumberFormat('ru-RU',{style:'currency',currency:'RUB',minimumFractionDigits:0});
  let ticket=0;
  function reset(){
    ticket++;output.replaceChildren();status.textContent='';$('compare').disabled=false;
  }
  input.addEventListener('input',reset);budget.addEventListener('input',reset);
  for(const [name,host] of stores){
    const button=document.createElement('button');button.textContent=name;button.type='button';
    button.title='Найти в '+name+' в новой вкладке';
    button.onclick=()=>{
      if(!input.reportValidity())return;
      const {hint}=SkyRules.shopping(input.value);
      const url=SkyRules.search('https://'+host,'product',hint);
      if(url)chrome.tabs.create({url});else status.textContent='Уточни название товара.';
    };
    $('shops').append(button);
  }
  form.onsubmit=async ev=>{
    ev.preventDefault();reset();
    const id=ticket,tab=state?.tab;
    const {hint,limit}=SkyRules.shopping(input.value,budget.valueAsNumber||0);
    if(!hint){status.textContent='Введи название или модель.';return;}
    status.textContent='Проверяю открытые магазины…';$('compare').disabled=true;
    const reply=await send({type:'quick',op:'compare',tab,origin:state?.origin,hint,limit});
    if(id!==ticket)return;
    $('compare').disabled=false;
    if(state?.tab!==tab){reset();return;}
    if(!reply.ok){
      status.textContent=({paused:'Сними паузу в меню Sky Link.',login:'Магазин просит войти.',captcha:'Магазин просит пройти проверку.',loading:'Магазин ещё загружается.',stale:'Страница изменилась. Повтори сравнение.',busy:'Дождись завершения текущего действия.'})[reply.code]||'Открой магазин и разреши доступ к странице через значок Sky Link.';
      return;
    }
    const items=reply.items.filter(x=>x.price>0&&SkyRules.safePage(x.url));
    status.textContent=items.length?'По возрастанию цены · '+items.length+(limit?' до '+prices.format(limit):''):
      'Нет однозначной цены'+(limit?' до '+prices.format(limit):'')+'. Открой поиск в магазине ниже и дай Sky доступ к его странице.';
    for(const entry of items){
      const a=document.createElement('a');a.target='_blank';a.rel='noopener noreferrer';a.href=entry.url;
      const title=document.createElement('span'),amount=document.createElement('strong');
      title.textContent=entry.label;amount.textContent=prices.format(entry.price);
      a.append(title,amount);output.append(a);
    }
    status.scrollIntoView({block:'nearest'});
  };
  chrome.tabs.onActivated.addListener(reset);
  chrome.tabs.onUpdated.addListener((tab,change)=>{if(tab===state?.tab&&(change.url||change.status==='loading'))reset();});
})();
