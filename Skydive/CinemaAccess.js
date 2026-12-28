(a=>{
"use strict";
if(window!==top||!isSecureContext||location.origin!==a.origin||location.href!==a.url||document.visibilityState!=='visible')return 'stop';
const visible=e=>e&&e.getClientRects().length&&getComputedStyle(e).visibility==='visible'&&!e.closest('[hidden],[inert],[aria-hidden=true]');
const all=(s,r=document)=>Array.from(r.querySelectorAll(s)).filter(visible);
const label=e=>(e.innerText||e.getAttribute("aria-label")||e.title||'').trim().toLowerCase().replace(/\s+/g,' ');
const bill=/подписк|тариф|пробн|покуп|оформ|оплат|плат[её]ж|руб\.|₽|subscribe|checkout|payment|trial|buy|purchase|rent\b|order\b/i;
if(bill.test(location.pathname)||all('[autocomplete^="cc-"],[autocomplete="one-time-code"],[id*="captcha" i],iframe[src*="captcha" i],input[type=tel][name*=otp]').length)return "manual";
const dialog=all('dialog[open],[role=dialog],[aria-modal=true]');
if(dialog.length>1)return 'manual';
const root=dialog[0]||document;
const login=/^(?:войти|войти и смотреть|войти для просмотра|вход|войти или зарегистрироваться|log in|sign in|sign in to watch)$/i;
const signup=/^(?:зарегистрироваться|регистрация|создать аккаунт|sign up|register|create account)$/i;
const forms=all('form',root).filter(f=>all('input[type=email],input[type=tel],input[type=password],input[autocomplete=username]',f).length);
function safe(e){
 const r=e.getBoundingClientRect();
 return !e.disabled&&!e.matches('[aria-disabled=true],[download],[formaction],[formtarget]')&&!bill.test(label(e)+' '+(e.href||''))&&
   (!e.href||new URL(e.href).origin===location.origin)&&e.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2));
}
if(forms.length===1){
 const f=forms[0];
 if(a.sent||f.method!=='post'||new URL(f.action).origin!==location.origin||bill.test(f.action+' '+label(f))||
    f.target&&f.target!=='_self'||f.querySelector('input[type=checkbox]:not(:checked),input[autocomplete="new-password"]'))return 'manual';
 const pw=all('input[type=password]',f);
 if(pw.length&&!pw.every(e=>e.matches(':-webkit-autofill')))return 'manual';
 const ids=all('input[type=email],input[type=tel],input[autocomplete=username]',f).filter(e=>e.type!=='password');
 const buttons=all('button,[role=button]',f).filter(e=>safe(e)&&
   (login.test(label(e))||a.contact&&signup.test(label(e))||/^(?:получить код|отправить код|send code)$/i.test(label(e))));
 if(buttons.length!==1||ids.length>1||(!pw.length&&!ids.length))return 'manual';
 if(ids.length&&!ids[0].matches(':-webkit-autofill')){
    const field=ids[0];
    if(!a.contact||field.value||field.disabled||field.readOnly||field.type==='tel'&&a.contact.includes('@')||
        field.type==='email'&&!a.contact.includes('@'))return 'manual';
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(field,a.contact);
    field.dispatchEvent(new Event('input',{bubbles:true}));field.dispatchEvent(new Event('change',{bubbles:true}));
 }
 if(!f.checkValidity()||!buttons[0].isConnected||!safe(buttons[0])||new URL(f.action).origin!==location.origin||f.method!=='post')return 'manual';
 buttons[0].click();return 'sent';
}
if(forms.length)return 'manual';
if(a.opened||a.sent)return 'wait';
const candidates=all('button,a[href],[role=button]',root).filter(e=>safe(e)&&!e.form&&!e.closest('header,footer,nav,aside')&&
    (login.test(label(e))||a.contact&&signup.test(label(e)))&&
    (dialog.length||/смотреть|просмотр|watch|авториз/i.test(label(e.parentElement)))&&!bill.test(label(e.parentElement).slice(0,400)));
if(candidates.length!==1)return 'stop';
candidates[0].click();return 'opened';
})
