'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),os=require('node:os');
const {setTimeout:wait}=require('node:timers/promises');
const {open}=require('./browser.cjs');
async function fixture(options,run){
 const root=path.resolve('work',options.tag||'link35-'+Date.now());
 if(!root.startsWith(path.resolve('work')+path.sep))throw Error('Use a new work folder');
 fs.mkdirSync(root);
 const app=path.resolve(options.app||'Skydive/bin/Release/net8.0-windows10.0.19041.0/win-x64');
 const bin=path.join(app,'Skydive.exe'),src=path.join(app,'SkyLink');
 const host=path.join(root,'temporary');
 fs.mkdirSync(host);fs.writeFileSync(path.join(host,'disposable.flag'),'fixture');
 const child=cp.spawn(bin,['--test',path.resolve('Models'),host,'link35-pipe'],{cwd:root,windowsHide:true,stdio:'ignore'});
 try{os.setPriority(child.pid,os.constants.priority.PRIORITY_BELOW_NORMAL);}catch{}
 const ended=new Promise(resolve=>child.once('exit',resolve));
 const waitFile=async(name,ms=18000)=>{
   const file=path.join(host,name),deadline=Date.now()+ms;
   while(!fs.existsSync(file)){
    if(Date.now()>deadline||child.exitCode!==null)throw Error('Missing '+name+' exit='+child.exitCode+' '+fs.readFileSync(path.join(host,'tests.txt'),'utf8').slice(-650));
    await wait(55);
   }return file;
 };
 async function ask(op,extra={}){
    const temp=path.join(host,'temp.json');fs.writeFileSync(temp,JSON.stringify({op,...extra}));
    fs.renameSync(temp,path.join(host,'ask.json'));
    const file=await waitFile('answer.json',67000);
    const v=JSON.parse(fs.readFileSync(file,'utf8'));fs.unlinkSync(file);return v;
 }
 let ctx;
 try{
   await waitFile('ready');
   let extension=src;
   {
     // QA only. The release manifest retains optional permissions, never these fixtures.
     extension=path.join(root,'isolated-extension');
     fs.cpSync(src,extension,{recursive:true});
     const m=JSON.parse(fs.readFileSync(path.join(extension,'manifest.json'),'utf8'));
     const access=path.join(extension,'access.js');
     fs.writeFileSync(access,fs.readFileSync(access,'utf8').replace("HOST='com.skydive.sky_link'","HOST='com.skydive.sky_link_qa'"));
     if(options.origins?.length)m.host_permissions=options.origins.map(x=>new URL(x).origin+'/*');
     fs.writeFileSync(path.join(extension,'manifest.json'),JSON.stringify(m));
   }
   const browser=await open(extension,path.join(root,'browser'));
   ctx=browser.ctx;
   const {sw}=browser;
   const link=async()=>{
      await sw.evaluate(()=>connect());
      for(let i=0;i<30;i++){
        const status=await ask('status');
        if(status.online)return status;
        await wait(120);
      }
      throw Error('Bridge offline '+JSON.stringify(await ask('status')));
   };
   await run({...browser,ask,root,link,page:ctx.pages()[0],wait});
 }finally{
   try{if(ctx)await ctx.close();}
   finally{
     fs.writeFileSync(path.join(host,'stop'),'1');
     const code=await ended;
     if(code)console.error('Host fixture exit',code);
     if(!code)console.log('Clean exit');
   }
 }
}
module.exports=fixture;
