// Fully local phone simulation. No installed service, paired phone or game needed.
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const {chromium} = require('playwright');

const web = path.resolve('upstream/android/app/src/main/assets/www');
const profile = JSON.parse(fs.readFileSync('windows/profile.template.json', 'utf8').replace(/^\uFEFF/, ''));
const rule = 'a35-auto-game', game = 'a35-game', home = 'a35-home', control = 'a35-control';
const config = {...profile, deskGame: {name:'game',priority:5,countdown:0},
  display:{...profile.display,minDwellSec:0,touchGraceSec:0,switchCountdownSec:0,idleReturnSec:0}};
const origin = 'http://127.0.0.1:18765';
const errors = [];
async function run() {
  const browser = await chromium.launch({headless:true, executablePath:process.env.A35_CHROME ||
    'C:/Program Files/Google/Chrome/Application/chrome.exe',args:['--disable-background-networking','--no-first-run']});
  try {
    const p=await browser.newPage({isMobile:true,hasTouch:true,viewport:{width:800,height:360}});
    const joined=Date.now();
    p.setDefaultTimeout(5000);
    p.on('pageerror',e=>errors.push(e.message));
    await p.route('**/*', r=>{
      const url=new URL(r.request().url());
      if(url.origin!==origin) return r.abort();
      if(url.pathname.startsWith('/panel/')) {
        const file=path.resolve(web,url.pathname.slice(7)||'index.html');
        if(file.startsWith(web+path.sep) && fs.existsSync(file)) return r.fulfill({path:file});
        return r.fulfill({status:404,body:''});
      }
      if(url.pathname.endsWith('/config')) return r.fulfill({json:{config,version:1}});
      // Every later test state has a newer stamp; automatic polls cannot race it.
      if(url.pathname.endsWith('/state')) return r.fulfill({json:{ts:joined,pc:{runId:'before'},rules:[],cfgVersion:1,events:[]}});
      return r.fulfill({json:{}});
    });
    await p.addInitScript(()=>{window.Android={battery:()=>JSON.stringify({level:78,plugged:true}),transport:()=>'usb',haptic(){}};});
    await p.goto(origin+'/panel/',{waitUntil:'domcontentloaded'});
    await p.evaluate(async()=>{window.api=await import('./main.js');window.frame=1;});
    await p.waitForFunction(()=>window.api.cfg.deskGame && document.body.classList.contains('a35-mode'));
    await p.evaluate(()=>window.onAgentStream('open',''));
    const state=(runId,active,pending=false,paused=false)=>p.evaluate(({runId,active,pending,paused,rule})=>{
      const seq=++window.frame;
      window.api.applyState({ts:Date.now()+seq,pc:{runId,seq},cfgVersion:1,events:[],rules:active?[rule]:[],
        rulesPaused:paused?Date.now()+100000:null,deskGamePending:pending});
    },{runId,active,pending,paused,rule});
    const current=async id=>p.waitForFunction(id=>window.api.pages[window.api.curPage]?.id===id,id);
    const snapshot=()=>p.evaluate(()=>({page:api.pages[api.curPage].id,hold:api.ruleHold?.rule||null,pending:api.navQueue.map(r=>r.kind)}));
    const down=()=>p.evaluate(()=>api.setOnline(false));
    const replay=()=>p.evaluate(({rule,game})=>{
      api.handleEvent({kind:'back',data:{rule}});
      api.handleEvent({kind:'goto',data:{rule,hold:true,page:game}});
      api.handleEvent({kind:'back',data:{rule}});
    },{rule,game});
    const held={page:game,hold:rule,pending:[]};
    await state('A',false,true);
    assert.deepEqual(await snapshot(),{page:home,hold:null,pending:[]});
    await state('A',true);await current(game);
    // Two successive joins. Even an old hold must not return on the first
    // unqualified frame, and an out-of-order event must not change the result.
    for(const host of ['B','C']){
      await p.evaluate(()=>{api.ruleHold.at-=60000;});
      await down();await state(host,false,true);
      await replay();await state(host,false,true);await p.waitForTimeout(420);
      assert.deepEqual(await snapshot(),held);
      await state(host,true);await replay();await p.waitForTimeout(350);
      assert.deepEqual(await snapshot(),held);
    }
    // A genuine back countdown is cancelled by a renewed active state.
    await p.evaluate(()=>{api.cfg.display.switchCountdownSec=2;});
    await state('C',false);await p.waitForTimeout(320);
    assert.deepEqual((await snapshot()).pending,['back']);
    await state('C',true);await p.waitForTimeout(320);
    assert.deepEqual(await snapshot(),held);
    await p.evaluate(()=>{api.cfg.display.switchCountdownSec=0;});
    // A deliberate move during the game survives warmup, replay and heartbeats.
    await p.evaluate(()=>api.goPage(2,true));await current(control);
    await down();await state('D',false,true);await state('D',true);await replay();
    for(let i=0;i<4;i++) await state('D',true);
    await p.waitForTimeout(420);
    assert.equal((await snapshot()).page,control);
    await state('D',false);await p.waitForTimeout(350);
    assert.deepEqual(await snapshot(),{page:control,hold:null,pending:[]});
    // An already-running game, but no original goto was delivered.
    await down();await state('E',false,true);await state('E',true);await current(game);
    await down();await state('F',false,true);await state('F',false);await current(control);
    // With the clock up switching waits. Pause immediately invalidates pending.
    await p.evaluate(()=>api.setAod(true));
    await state('F',true);await p.waitForTimeout(400);
    assert.equal((await snapshot()).page,control);
    await p.evaluate(()=>api.setAod(false));await current(game);
    await state('F',false,true,true);await current(control);
    assert.deepEqual(errors,[]);
    console.log('PASS A96 game restart, stale replay, return cancellation, manual choice, missed goto, clock and pause');
  } finally { await browser.close(); }
}
run().catch(e=>{console.error(e);process.exitCode=1;});
