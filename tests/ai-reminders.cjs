// HTTP and Android are both simulated. No USB connection or real accounts.
const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const {chromium}=require('playwright');
const origin='http://127.0.0.1:18765';
const web=path.resolve('upstream/android/app/src/main/assets/www');
const config=JSON.parse(fs.readFileSync('windows/profile.template.json','utf8').replace(/^\uFEFF/,''));
// The OLED burn-in shift animates the whole grid for several seconds
// depending on the wall clock. Keep test targets still for locator.tap().
config.display.pixelShift=false;
const home='a35-home',game='a35-game',control='a35-control';
const snapshot={revision:1,checkedAt:Date.now(),services:[
  {id:'codex',state:'waiting',waiting:2,quotaState:'ok',limits:[{group:'codex',period:'week',percent:32}]},
  {id:'antigravity',state:'idle',limits:[]}]};
async function test(){
  const browser=await chromium.launch({headless:true,executablePath:process.env.A35_CHROME||
    'C:/Program Files/Google/Chrome/Application/chrome.exe',args:['--disable-background-networking']});
  try{
    const p=await browser.newPage({isMobile:true,hasTouch:true,viewport:{width:800,height:360},deviceScaleFactor:3,locale:'zh-CN'});
    p.setDefaultTimeout(3600);
    const reports=[],errors=[],resources=[];
    let offline=false,waiting=2,seq=Date.now(),notice=null,enable=true,fail=false,deny=false,hold=null;
    p.on('pageerror',e=>errors.push(e.message));
    await p.route('**/*',async r=>{
      const url=new URL(r.request().url()),u=url.pathname;
      if(url.origin!==origin)return r.abort();
      if(u.startsWith('/panel/')){
        const f=path.resolve(web,u.slice(7)||'index.html');resources.push(u);
        if(f.startsWith(web+path.sep)&&fs.existsSync(f))return r.fulfill({path:f});
        return r.fulfill({status:404,body:''});
      }
      if(u.endsWith('/config'))return r.fulfill({json:{config,version:1}});
      // A real state heartbeat is authoritative and reconnects the app.
      // During the delayed-response check the fake host must stay offline.
      if(offline&&u.endsWith('/state'))return r.abort('internetdisconnected');
      if(u.endsWith('/state'))return r.fulfill({json:{ts:Date.now(),pc:{runId:'sim'},rules:[],cfgVersion:1,events:[]}});
      if(u.endsWith('/anby/report')){
        const q=Object.fromEntries(url.searchParams);
        reports.push(q);
        if(deny&&q.alertView)return r.fulfill({status:400,body:''});
        if(fail)return r.fulfill({status:503,body:''});
        const json={ok:true,aiCap:true};
        if(enable){
          json.aiAlerts=true;
          if(q.alertView)Object.assign(json,{aiWaiting:waiting,aiNotice:notice});
        }
        if(q.ai)Object.assign(json,{aiCheckedAt:Date.now(),ai:q.aiSince?null:snapshot});
        if(hold)await hold;
        return r.fulfill({json});
      }
      return r.fulfill({json:{}});
    });
    await p.addInitScript(()=>{
      window.route='usb';window.__phoneboxStamp='sample';
      window.Android={battery:()=>JSON.stringify({level:85,plugged:true}),transport:()=>route,haptic(){}};
    });
    await p.goto(origin+'/panel/',{waitUntil:'domcontentloaded'});
    await p.evaluate(async()=>{window.api=await import('./main.js');window.desk=await import('./a35.js');});
    const badge=p.locator('.ai-badge:visible'),tip=p.locator('.ai-tip'),live=p.locator('.ai-board[data-mode=live]');
    const present=()=>badge.waitFor();
    const silent=async()=>assert.equal(await tip.count(),0);
    const none=async()=>{await badge.waitFor({state:'hidden'});await silent();};
    const back=()=>p.evaluate(()=>window.onAndroidBack());
    const page=()=>p.evaluate(()=>api.pages[api.curPage].id);
    const jump=async id=>{
      await p.evaluate(id=>api.goPage(api.pages.findIndex(p=>p.id===id),true,true),id);
      await p.waitForFunction(id=>{
        if(api.pages[api.curPage].id!==id)return false;
        const b=document.querySelector('.'+id+' .ai-badge');
        if(!b||b.hidden)return false;
        const r=b.getBoundingClientRect();
        return document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)===b;
      },id);
    };
    const wait=async pred=>{
      for(let k=0;k<120;k++){if(pred())return;await p.waitForTimeout(25);}
      throw Error(JSON.stringify(reports.slice(-3)));
    };
    const sent=mode=>wait(()=>reports.at(-1)?.alertView===mode);
    const force=async()=>{
      const n=reports.length;
      for(let k=0;k<10&&n===reports.length;k++){
        await p.evaluate(()=>desk.reportDesk(true));await p.waitForTimeout(35);
      }
      assert(reports.length>n);
    };
    await present();await p.waitForTimeout(440);
    assert.equal(await page(),home);assert.equal(await badge.innerText(),'2');
    assert(!reports[0].alertView&&reports.some(q=>q.alertView==='active'));
    assert(!resources.some(u=>/a35-ai\.png|locale-(ja|tr|ko|ar)\.js/.test(u)),'cold boot loads only needed assets');
    const card=reports.at(-1).card;
    notice={seq:++seq,id:'codex',kind:'completed',title:'sensitive'};
    await force();await tip.waitFor();assert.equal(await tip.innerText(),'Codex · 已完成');
    assert.equal(reports.at(-1).card,card);
    await badge.tap();await live.waitFor();await silent();
    assert.equal(await page(),control);
    await p.locator('[data-ai-tab=quota]').tap();await back();
    assert.equal(await live.getAttribute('data-tab'),'tasks');
    await back();assert.equal(await page(),home);await present();await force();await silent();
    assert.equal(await p.locator('.ai-board').count(),0);
    notice={seq:++seq,id:'antigravity',kind:'low',group:'claude',period:'week',threshold:5};
    await force();await tip.waitFor();assert.match(await tip.innerText(),/Claude & GPT.*5%/);
    await jump(game);await present();await silent();
    notice={seq:++seq,id:'codex',kind:'failed'};await force();await silent();
    assert(await badge.evaluate(b=>b.getBoundingClientRect().left>document.querySelector('.a-stats').getBoundingClientRect().right));
    await badge.tap();await live.waitFor();await p.locator('.ai-back').tap();
    assert.equal(await page(),game);
    await jump(home);await force();await silent();
    await p.evaluate(()=>api.D.state.rules=['a35-auto-game']);
    notice={seq:++seq,id:'codex',kind:'interrupted'};await force();await silent();
    await p.evaluate(()=>{api.D.state.rules=[];api.setAod(true);});
    await sent('quiet');await none();
    notice={seq:++seq,id:'codex',kind:'ended'};await force();await none();
    await p.evaluate(()=>api.setAod(false));await present();await silent();
    await p.locator('[data-ab=edit-focus]').first().tap();await sent('quiet');await none();
    await p.locator('.ab-sheet [data-ab=close]').tap();await present();
    await p.evaluate(()=>document.body.dataset.deskTimer='running');await sent('quiet');await none();
    await p.evaluate(()=>delete document.body.dataset.deskTimer);await present();
    await p.evaluate(()=>window.onAppPause(true));await sent('off');await none();
    await p.evaluate(()=>window.onAppPause(false));await present();await silent();
    notice={seq:++seq,id:'<script>',kind:'failed',title:'sensitive'};await force();await silent();
    waiting=0;await force();await none();
    waiting=12;await force();await present();
    assert.equal(await badge.innerText(),'12');
    for(let k=0;k<6;k++){
      await badge.tap();await live.waitFor();await p.locator('[data-ai-tab=quota]').tap();
      assert.equal(await p.locator('.ai-meter').count(),4);
      await jump(home);await present();
      assert.equal(await p.locator('.ai-board,.ai-art img').count(),0);
    }
    fail=true;
    await p.evaluate(()=>{const time=performance.now.bind(performance);performance.now=()=>time()+13000;});
    await force();await none();fail=false;await force();await present();
    offline=true;let release;hold=new Promise(resolve=>release=resolve);
    const n=reports.length;
    await p.evaluate(()=>{void desk.reportDesk(true);});await wait(()=>reports.length>n);
    await p.evaluate(()=>api.setOnline(false));await none();
    release();hold=null;await p.waitForTimeout(90);await none();
    offline=false;await p.evaluate(()=>api.setOnline(true));await present();
    await p.evaluate(()=>window.route='wifi');await force();await none();
    assert(!reports.at(-1).alertView&&!reports.at(-1).ai);
    enable=false;await p.evaluate(()=>window.route='usb');await force();await none();
    assert(await p.locator('.ai-tile').isVisible(),'previous workbench version keeps the tile');
    enable=true;await force();await present();
    deny=true;await force();await none();await wait(()=>!reports.at(-1).alertView);
    assert.deepEqual(errors,[]);
    console.log('PASS A96 USB capability, waiting count, origin back, muted modes, safe notices, six board releases, expiry, reconnect and fallback.');
  }finally{await browser.close();}
}
test().catch(e=>{console.error(e);process.exitCode=1;});
