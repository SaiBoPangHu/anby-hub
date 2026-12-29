// Browser simulation only. All app and API routes go to local fixtures.
const assert=require('node:assert/strict'),path=require('node:path'),fs=require('node:fs');
const {chromium}=require('playwright');
const web=path.resolve('upstream/android/app/src/main/assets/www');
const profile=JSON.parse(fs.readFileSync('windows/profile.template.json','utf8').replace(/^\uFEFF/,''));
const origin='http://127.0.0.1:18765';
const now=Date.now(),limit=(group,period,percent,reset=now+7200000)=>({group,period,percent,reset});
const mock={revision:1,checkedAt:now-4000,services:[
  {id:'codex',state:'running',active:1,since:now-840000,quotaState:'ok',captured:now-58000,
   limits:[limit('codex','5h',68),limit('codex','week',41,now+259200000)]},
  {id:'antigravity',state:'waiting',waiting:1,since:now-185000,quotaState:'ok',captured:now-88000,
   limits:[limit('gemini','week',56,now+345600000),limit('gemini','5h',82),
     limit('claude','week',17,now+432000000),limit('claude','5h',36)],title:'Do not display this title'}
]};
async function test(){
 const browser=await chromium.launch({headless:true,executablePath:process.env.A35_CHROME||
   'C:/Program Files/Google/Chrome/Application/chrome.exe',args:['--disable-background-networking']});
 const errors=[],reports=[];
 try{
  const p=await browser.newPage({isMobile:true,hasTouch:true,viewport:{width:800,height:360},deviceScaleFactor:3});
  p.setDefaultTimeout(4200);p.on('pageerror',e=>errors.push(e.message));
  let cap=false,denied=false,hold=null,deck=0;
  await p.route('**/*',async r=>{
   const url=new URL(r.request().url()),u=url.pathname;
   if(url.origin!==origin)return r.abort();
   if(u.startsWith('/panel/')){
    const f=path.resolve(web,u.slice(7)||'index.html');
    if(f.startsWith(web+path.sep)&&fs.existsSync(f))return r.fulfill({path:f});
    return r.fulfill({status:404,body:''});
   }
   if(u.endsWith('/config'))return r.fulfill({json:{config:profile,version:1}});
   if(u.endsWith('/controls/state')){deck++;return r.fulfill({json:{}});}
   if(u.endsWith('/state'))return r.fulfill({json:{ts:now,pc:{runId:'sim'},rules:[],cfgVersion:1,events:[]}});
   if(u.endsWith('/anby/report')){
    const q=Object.fromEntries(url.searchParams);reports.push(q);
    if(denied&&q.ai)return r.fulfill({status:400,body:''});
    const response={ok:true};
    if(cap){
      response.aiCap=true;
      if(q.ai){
        response.aiCheckedAt=Date.now();
        response.ai=Number(q.aiSince)===mock.revision?null:mock;
        if(hold)await hold;
      }
    }
    return r.fulfill({json:response});
   }
   return r.fulfill({json:{}});
  });
  await p.addInitScript(()=>{window.route='usb';window.Android={battery:()=>JSON.stringify({level:85,plugged:true}),
     transport:()=>route,haptic(){}};});
  await p.goto(origin+'/panel/',{waitUntil:'domcontentloaded'});
  await p.evaluate(async()=>{window.api=await import('./main.js');window.desk=await import('./a35.js');});
  await p.waitForFunction(()=>api.online&&api.cfgVersion!=null&&document.body.classList.contains('a35-mode'));
  const shot=async tag=>{
    if(process.env.ANBY_LIVE_SHOTS)await p.screenshot({path:path.join(process.env.ANBY_LIVE_SHOTS,'ai-'+tag+'.png')});
  };
  const wait=async pred=>{
    for(let i=0;i<120;i++){if(pred())return;await p.waitForTimeout(25);}
    throw Error('reports '+JSON.stringify(reports.slice(-4)));
  };
  const force=()=>p.evaluate(()=>desk.reportDesk(true));
  const tap=s=>p.locator('.a35-control '+s).tap();
  const text=s=>p.locator('.ai-board '+s).innerText();
  const back=()=>p.evaluate(()=>window.onAndroidBack());
  const control=()=>p.evaluate(()=>api.goPage(2,true));
  const check=async label=>{
   const issues=await p.evaluate(()=>{
     const stage=document.querySelector('.a35-control'),fail=[];
     const box=stage.getBoundingClientRect();
     const fits=(a,b)=>b.left>=a.left-1&&b.top>=a.top-1&&b.bottom<=a.bottom+1&&b.right<=a.right+1;
     const list=[...stage.querySelectorAll('button,.ai-service,.ai-bubble,.ai-sync,.ai-hint,.ai-note,.ai-meter,.ai-at,.ai-short')];
     for(const el of list){
      const rect=el.getBoundingClientRect();
      if(!rect.width||!rect.height)continue;
      // The bubble's CSS triangle intentionally projects below its box.
      if(!fits(box,rect)||(!el.matches('.ai-bubble')&&el.scrollHeight>el.clientHeight+2)||el.scrollWidth>el.clientWidth+2)
        fail.push([el.className,el.textContent.trim().slice(0,34),'overflow',el.scrollHeight,el.clientHeight,el.scrollWidth,el.clientWidth]);
      if(el.tagName==='BUTTON'&&!el.contains(document.elementFromPoint(rect.left+rect.width/2,rect.top+rect.height/2)))
        fail.push([el.className,el.textContent,'not clickable']);
     }
     return fail;
   });
   assert.deepEqual(issues,[],label+' '+JSON.stringify(issues));
  };
  await control();await wait(()=>reports.some(q=>q.page==='a35-control'));
  await p.waitForTimeout(440);
  assert.equal(await p.locator('.ai-tile').isVisible(),false,'old host hides tile');
  cap=true;await force();await p.locator('.ai-tile').waitFor();
  await check('entry');await shot('entry');assert(!reports.some(q=>q.ai));
  await tap('.ai-tile');await p.locator('.ai-board[data-mode=live]').waitFor();
  await p.waitForFunction(()=>document.querySelector('.ai-art img')?.naturalWidth>0);
  assert.match(await text('.ai-bubble'),/1 项待确认/);
  assert.match(await text('[data-ai-id=antigravity]'),/82%/);
  assert(!/Do not display/.test(await p.locator('.ai-board').innerText()));
  assert.equal(reports.find(q=>q.ai).aiSince,undefined);
  await shot('tasks');await check('tasks');
  const initialDeck=deck;
  await p.evaluate(()=>{const time=Date.now;Date.now=()=>time()+4000;api.emit('state');Date.now=time;});
  await p.waitForTimeout(60);
  assert.equal(deck,initialDeck,'no background microphone polling on AI');
  await tap('[data-ai-tab=quota]');
  await wait(()=>reports.some(q=>q.ai==='quota'&&q.aiSince==='1'));
  await tap('[data-ai-group=claude]');await check('quota');await shot('quota');
  assert.match(await text('[data-ai-id=antigravity]'),/17%/);
  assert.equal(await p.locator('[data-ai-id=antigravity] .ai-low .ai-track i').evaluate(el=>el.style.width),'17%');
  mock.revision++;mock.services[1].quotaState='timeout';
  await force();await p.waitForFunction(()=>document.querySelector('.ai-limits .ai-warn'));
  await check('timeout');assert.match(await text('[data-ai-id=antigravity]'),/查询超时.*缓存/);
  for(const [width,height] of [[660,360],[360,800],[800,360]]){
   await p.setViewportSize({width,height});await p.waitForTimeout(340);
   if(!await p.locator('.ai-board').isVisible()){
    await control();await force();await tap('.ai-tile');await tap('[data-ai-tab=quota]');await tap('[data-ai-group=claude]');
   }
   await check('quota '+width);await back();await check('tasks '+width);
   if(width!==800)await tap('[data-ai-tab=quota]');
  }
  assert.equal(await p.locator('.ai-board').getAttribute('data-tab'),'tasks');
  mock.revision++;
  mock.services[0].limits=[{group:'codex',period:'5h',amount:123},limit('codex','week',93,now-1)];
  mock.services[0].state='failed';mock.services[0].active=0;
  await force();await tap('[data-ai-tab=quota]');
  assert.match(await text('[data-ai-id=codex]'),/123/);
  assert.match(await text('[data-ai-id=codex]'),/等待刷新/);
  assert.equal(await p.locator('[data-ai-id=codex] .ai-track:visible').count(),0);
  mock.revision++;mock.services[0].limits.push(limit('codex','other',50));
  mock.services[1].limits.push(limit('other','other',26));
  await force();await check('extra windows');
  await tap('[data-ai-more="0"]');assert.match(await text('[data-ai-id=codex]'),/50%/);
  await tap('[data-ai-more="1"]');await tap('[data-ai-more="1"]');
  assert.match(await text('[data-ai-id=antigravity]'),/26%/);
  await p.evaluate(()=>api.setOnline(false));
  await p.locator('.ai-board[data-mode=offline]').waitFor();
  assert.match(await text('.ai-sync'),/离线缓存/);
  const before=reports.length;
  await p.evaluate(()=>api.setOnline(true));
  await p.locator('.ai-board[data-mode=live]').waitFor();
  assert.equal(reports.slice(before).find(q=>q.ai).aiSince,undefined,'full resync');
  await p.evaluate(()=>window.onAppPause(true));
  await wait(()=>!reports.at(-1).ai);await force();assert(!reports.at(-1).ai);
  await p.evaluate(()=>window.onAppPause(false));
  await wait(()=>reports.at(-1).ai==='quota');
  await back();await back();await wait(()=>!reports.at(-1).ai);
  assert(!await p.locator('.ai-board').count());assert(await p.locator('.ai-tile').isVisible());
  let release;hold=new Promise(resolve=>{release=resolve;});
  await tap('.ai-tile');await wait(()=>reports.at(-1).ai==='tasks');
  await tap('[data-op=go-control]');release();hold=null;await wait(()=>!reports.at(-1).ai);
  assert(!await p.locator('.ai-board').count(),'late reply cannot reopen');
  denied=true;await tap('.ai-tile');await wait(()=>!reports.at(-1).ai);
  await p.locator('.ai-board').waitFor({state:'detached'});
  denied=false;await p.evaluate(()=>window.route='wifi');await force();
  assert(!await p.locator('.ai-tile').isVisible(),'Wi-Fi hides tile even if fixture reports capability');
  assert(reports.every(q=>!q.ai||(q.clock==='false'&&q.page==='a35-control')));
  assert.deepEqual(errors,[]);
  console.log('PASS A96 AI entry, layout, separate quotas, expiry, stale, USB resync, Android back, release, legacy & Wi-Fi. Control reads',initialDeck,deck);
 }finally{await browser.close();}
}
test().catch(e=>{console.error(e);process.exitCode=1;});
