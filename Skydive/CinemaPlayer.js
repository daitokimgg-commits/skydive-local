(function (arg) {
    "use strict";
    const reply = (state, fields={}) => Object.assign({state, x:0, y:0, dpr:window.devicePixelRatio || 1, position:0, sig:"", label:""}, fields);
    if (location.protocol !== "https:") return reply("changed");
    if (location.href !== arg.url || !document.body || document.readyState === "loading") return reply(arg.commit?"changed":"loading");
    const norm = s => (s || "").toLowerCase().replace(/ё/g,"е").replace(/\s+/g," ").trim();
    const key = s => norm(s).replace(/[^\p{L}\d]/gu,"");
    const wanted = key(arg.title);
const titles=new Set([wanted,...(arg.aliases||[]).map(key)].filter(Boolean));
    if (!wanted) return reply("changed");
    const all = (q,root=document) => Array.from(root.querySelectorAll(q));
    const visible = el => {
        const r=el.getBoundingClientRect();
        if (r.width < 5 || r.height < 5 || el.closest('[hidden],[inert],[aria-hidden="true"]')) return false;
        const css = getComputedStyle(el);
        return css.visibility !== "hidden" && css.display !== "none" && Number(css.opacity)>.08;
    };
    const label = el => norm(el.innerText || el.getAttribute("aria-label") || el.title || el.getAttribute("alt"));
    const metadata = el => norm([label(el),el.title,el.getAttribute("aria-label"),el.getAttribute("data-test"),el.getAttribute("data-testid"),el.id,el.className,el.getAttribute("href")].join(" "));
    const dangerous = /(?:покуп|купить|пробный|заплати|бесплатн.{0,12}дн|промокод|купит[ье]|оформить|оформление|выберите тариф|подпис[кать]|оплат|плат[ее]ж|заказ|аренд|(?:^|\s)платно|подключи|войти|регистрац|баланс|(?:\d+[\s,.]*)+(?:₽|руб|€|\$)|trial|subscribe|subscription|purchase|rent\b|buy\b|offer-|order-|checkout|paywall|payment|sign[-_ ]?in|log[-_ ]?in|register|tariff)/i;
    const teaser = /(?:тизер|трейлер|фрагмент|отрывок|интервью|реклам|трейл[еэ]р|коротко о|тизр|клип|превью|трейлеры|анонс|preview|trailer|teaser|extra[-_]|clip\b|ad-player|preroll|promo-video|bonus)/i;
    const page = norm(document.body.innerText.slice(0,8000));
    if (/подтверди.{0,18}не робот|вы не робот|проверка браузера|капча|checking your browser|verify you are human/.test(page) ||
        all('iframe[src*="captcha"],[id*="captcha_frame"]').some(e=>visible(e)&&e.getBoundingClientRect().height>95)) return reply("human");
    if (/(?:checkout|payment|subscribe|purchase|\/buy\b|\/login|\/signin|\/auth\b)/.test(location.pathname)) return reply("gate");
    const visibleForms=all('dialog[open],[role="dialog"],[aria-modal="true"],[class*="paywall"]').filter(visible);
    if (all('input[type="password"],input[autocomplete="cc-number"],input[autocomplete="one-time-code"]').some(visible) ||
        visibleForms.some(d=>dangerous.test(norm(d.innerText).slice(0,900)))) return reply("gate");
    const links=all('button,a[href],[role="button"],[role="tab"],[data-btn-modal]').slice(0,1800).filter(el=>visible(el)&&!el.disabled&&el.getAttribute("aria-disabled")!=="true");
    function sameSite(el) {
        const href=el.closest("a[href]")?.href;
        if(!href)return true;
        try{
            const u=new URL(href);
            return u.protocol==="https:"&&u.hostname.replace(/^www\./,"")===location.hostname.replace(/^www\./,"")&&!u.username&&!u.password&&!u.port;
        }catch{return false;}
    }
    function action(el,kind) {
        if(!el||!sameSite(el)||dangerous.test(metadata(el))||teaser.test(metadata(el))||
           el.closest('form:not([role="search"]),[data-ad],[class*="trailer" i],[class*="purchase" i],[class*="paywall" i],[class*="subscribe" i],[data-testid*="trailer" i]'))return reply("gate");
        const rect=el.getBoundingClientRect();
        if(rect.top<0||rect.bottom>innerHeight||rect.left<0||rect.right>innerWidth){
            if(!arg.commit)el.scrollIntoView({block:"center",inline:"center",behavior:"instant"});
            return reply("moving");
        }
        const x=rect.x+rect.width/2,y=rect.y+rect.height/2;
        const target=document.elementFromPoint(x,y);
        if(!target||!el.contains(target))return reply("covered");
        const sig=[kind,metadata(el).slice(0,310),el.href||"",location.href].join("|");
        if(arg.commit){
            if(sig!==arg.sig||Math.abs(arg.x-x)>4||Math.abs(arg.y-y)>4)return reply("changed");
            if(kind==="type"){
                if(el.type!=="search" && !/поиск|search|найти фильм/i.test(el.placeholder+" "+el.getAttribute("aria-label")))return reply("changed");
                if(el.value&&key(el.value)!==wanted)return reply("changed");
                el.focus();
                Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,"value").set.call(el,arg.title);
                el.dispatchEvent(new Event("input",{bubbles:true}));
                el.dispatchEvent(new Event("change",{bubbles:true}));
            }else if(kind==="resume"){
                if(el.tagName!=="VIDEO"||!arg.launched||!el.paused)return reply("changed");
                el.play().catch(()=>{});
            }else{
                if(el.closest('form')||el.type==="submit"&&el.form||el.hasAttribute("download"))return reply("gate");
                el.click();
            }
        }
        return reply(kind,{sig,x,y,label:label(el).slice(0,80)});
    }
    const names=all('h1,[itemprop="name"],[data-test="media-item-title"],[data-testid="title"]').filter(visible).slice(0,4).map(label)
        .concat([document.querySelector('meta[property="og:title"]')?.content,document.title]).filter(Boolean);
    const matches=s=>{
        const t=norm(s).replace(/\s*[\[(](?:19|20)\d{2}[\])].*$/u,"").split(/\s+(?:смотреть|онлайн|[-–—|]|фильм онлайн|сериал онлайн|аниме онлайн|watch online|сезон \d|серия \d)/u)[0];
        const base=t.replace(/^(?:мультфильм|сериал|аниме|фильм|мультсериал)\s+/,"").replace(/\s*\((?:фильм|сериал|мультфильм|мультсериал|аниме)[^)]*\).*$/u,"");
        return titles.has(key(t))||titles.has(key(base));
    };
    const isSearch=/\/search(?:\/|$)|\/index\.php/i.test(location.pathname)||/поиск|результаты поиска/i.test(document.title);
    if (!arg.launched && (isSearch || arg.search && !names.some(matches))){
        const cards=links.filter(a=>{
            if(a.tagName!=="A"||!sameSite(a)||!/(?:\/watch\/|\/film\/|\/movies\/|\/movie\/|\/series\/|\/serial\/|\/films\/|\/show\/|\/cinema\/films\/)/.test(a.pathname))return false;
            const attrs=[a.title,a.getAttribute("aria-label"),a.querySelector("img[alt]")?.alt,...(a.innerText||"").split("\n")].filter(Boolean);
            if((arg.episode||arg.season)&&/^\/(movies|movie|film)\//i.test(a.pathname))return false;
        if(arg.year&&!new RegExp("(?:^|\\D)"+arg.year+"(?:\\D|$)").test([a.pathname,...attrs].join(" ")))return false;
            return attrs.some(matches)&&!dangerous.test(metadata(a))&&!teaser.test(metadata(a));
        });
        if(new Set(cards.map(v=>v.pathname)).size>1)return reply("ambiguous");
        if(cards.length)return action(cards[0],"card");
        if(!arg.typed){
            const forms=all('input[type="search"],input[placeholder*="оиск"],input[placeholder*="айти фильм"],input[placeholder*="Search" i]').filter(e=>visible(e)&&!e.value);
            if(forms.length===1)return action(forms[0],"type");
        }
        return reply("missing");
    }
    const heading=all("h1").filter(visible).map(label).filter(Boolean);
    if(!arg.launched&&heading.length===1&&!matches(heading[0])&&names.some(matches)&&!heading[0].toLowerCase().startsWith(norm(arg.title)+" ("))return reply("missing");
    if (!arg.launched&&!names.some(matches))return reply("missing");
    if(!arg.launched&&arg.year&&!arg.verifiedYear&&!names.some(s=>s.includes(String(arg.year)))&&!page.slice(0,560).includes(String(arg.year)))return reply("missing");
    if(/(?:просмотр|контент|видео|фильм|сериал) недоступ[еон]+|недоступно в вашем регионе|скоро на (?:иви|wink)|not available in your region/i.test(page))return reply("unavailable");
    const exact = (re,list=links)=>list.filter(e=>re.test(label(e))&&!teaser.test(metadata(e)));
    const videos=all("video").filter(e=>visible(e)&&e.getBoundingClientRect().width>230&&e.getBoundingClientRect().height>120&&!teaser.test(metadata(e))&&
        !e.closest('[class*="trailer" i],[class*="teaser" i],[class*="preview" i],[class*="advert" i],[data-ad],[id*="trailer" i]'));
    if(arg.launched){
        if(teaser.test(norm(location.pathname)))return reply("trailer");
        const usable=videos.filter(v=>!v.error&&(arg.fixture||v.duration>=300)&&v.readyState>=2);
        const running=usable.find(v=>!v.paused&&!v.ended&&v.playbackRate>0);
        if(running)return reply("playing",{position:running.currentTime});
        if(usable.length===1&&usable[0].paused&&!arg.resumed&&usable[0].controls)return action(usable[0],"resume");
        if(visibleForms.some(d=>dangerous.test(label(d)))||/нужна подписка|подключить подписку|доступно по подписке|нужна авторизация/.test(page.slice(0,700)))return reply("gate");
        return reply("waiting");
    }
    if(arg.season){
        const seasonRe=new RegExp("^(?:(?:сезон|season)\\s*"+arg.season+"|"+arg.season+"(?:-й)?\\s*(?:сезон|season))$","i");
        const seasons=exact(seasonRe);
        const selected=seasons.some(el=>el.matches('[aria-selected="true"],[aria-current="true"],[data-active="true"],.active,.selected'))||
            new RegExp("/(?:season|seasons)/?[-_]?"+arg.season+"(?:/|$)","i").test(location.pathname)||
            all("h1,h2,h3").filter(visible).some(n=>seasonRe.test(label(n)));
        if(!selected){
            if(!arg.seasonChosen&&seasons.length===1)return action(seasons[0],"season");
            return reply("seasonMissing");
        }
    }
    if(arg.episode||arg.season){
        const n=arg.episode||1;
        const re=new RegExp("^(?:смотреть\\s+|включить\\s+|play\\s+)?(?:(?:серия|episode)\\s*"+n+"|"+n+"(?:-я)?\\s*(?:серия|серию|episode))(?:$|\\s*[:.\\-–—])","i");
        let choices=exact(re);
        if(choices.length!==1)return reply(choices.length?"ambiguous":"episodeMissing");
        return action(choices[0],"launch");
    }
    const full=exact(/^(?:смотреть(?:\s+(?:сейчас|фильм|мультфильм|аниме|сериал|онлайн|бесплатно|с начала|с 1 серии|первую серию|1 серию|в hd|в хорошем качестве))?|продолжить просмотр|начать просмотр|включить фильм|watch(?: now| movie| s1 e1)?|play (?:movie|film)|start watching|play episode 1)$/i);
    const safe=full.filter(el=>!dangerous.test(metadata(el))&&sameSite(el)&&!el.closest('[class*="trailer" i],[class*="teaser" i],[data-test*="purchase" i],[class*="preview" i]'));
    if(safe.length>1){
        const main=safe.filter(el=>el.closest('main,[role="main"],[class*="lead-movie"]')&&!el.closest('aside,footer,nav,[class*="similar" i]'));
        if(main.length===1)return action(main[0],"launch");
        return reply("ambiguous");
    }
    if(safe.length===1)return action(safe[0],"launch");
    if(full.length||links.some(e=>/купить фильм|подключить подписку|смотреть по подписке|войти и смотреть|purchase-option/.test(metadata(e))))return reply("gate");
    return reply(links.some(e=>teaser.test(label(e)))?"trailer":"missing");
})
