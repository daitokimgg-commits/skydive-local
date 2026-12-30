'use strict';
const fs=require('node:fs'),path=require('node:path');
const {chromium}=require('playwright');
const id='ldbmegahnhfaakmloeonleioelbceeke';
async function open(folder,profile,options={}){
  const extensions=path.resolve(folder);
  if(!fs.existsSync(path.join(extensions,'manifest.json')))throw Error('Missing extension');
  if(!path.resolve(profile).startsWith(path.resolve('work')+path.sep))throw Error('Tests require a temporary profile');
  const ctx=await chromium.launchPersistentContext(path.resolve(profile),{
    headless:true,channel:'chromium',acceptDownloads:false,locale:'ru-RU',viewport:{width:1280,height:840},
    args:['--disable-extensions-except='+extensions,'--load-extension='+extensions,'--disable-gpu','--mute-audio','--no-default-browser-check','--disable-background-networking'],
    ...options
  });
  try {
    let sw=ctx.serviceWorkers()[0]||await ctx.waitForEvent('serviceworker',{timeout:10000});
    if(sw.url()!=='chrome-extension://'+id+'/worker.js')throw Error('Wrong extension '+sw.url());
    const awake=await sw.evaluate(()=>[chrome.runtime.getManifest().version,typeof skyPage,typeof skyScore,typeof routeNative]);
    if(awake.join(' ')!==JSON.parse(fs.readFileSync(path.join(extensions,'manifest.json'),'utf8')).version+' function function function')throw Error(awake.join(' '));
    return {ctx,sw,id};
  }catch(e){await ctx.close();throw e;}
}
module.exports={open,id};
