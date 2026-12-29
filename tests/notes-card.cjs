const assert=require('node:assert/strict'),path=require('node:path'),{chromium}=require('playwright');
const root=path.resolve('upstream/android/app/src/main/assets/www');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.A35_CHROME||'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true});
 try {
  const p=await b.newPage({viewport:{width:800,height:360},hasTouch:true,timezoneId:'Asia/Shanghai'});
  const errors=[];p.on('pageerror',e=>errors.push(e.message));
  await p.route('**/*',route=>{
    const u=new URL(route.request().url());
    if(u.host!=='anby.invalid')return route.abort();
    if(u.pathname==='/')return route.fulfill({body:'<meta charset="utf-8"><link rel="stylesheet" href="/a35.css"><main class="w-a35" style="position:fixed;inset:0"></main>',contentType:'text/html'});
    if(!/^\/(?:companion(-art|-live)?\.js|a35-ui\.js|a35\.css|a35\.png)$/.test(u.pathname))return route.abort();
    return route.fulfill({path:path.join(root,u.pathname)});
  });
  await p.goto('http://anby.invalid/');
  await p.evaluate(async()=>{
    const {mountDesk}=await import('./a35-ui.js'),{mountCompanion,notesCycle}=await import('./companion.js');
    const key='anby.phone.v1',box=document.querySelector('main');
    let t=new Date(2026,11,29,16).getTime(),front=true;
    Date.now=()=>t;
    localStorage.setItem(key,JSON.stringify({pref:{card:'notes'},selected:'notes',date:'2026-11-29',
       checks:[false,true],fullAt:t-12000,reminded:false,remain:300,rounds:2}));
    const prefs={card:'notes',issCity:'示例',issLat:39.90,issLon:116.41};
    const desk=mountDesk(box,'home',{avoidCutout:true});
    const q=s=>box.querySelector(s), read=()=>JSON.parse(localStorage.getItem(key));
    const card=k=>{tap('picker');tap('use-'+k);},tap=op=>q('[data-ab="'+op+'"]').click();
    const check=i=>q('[data-ab=check][data-n="'+i+'"]').click();
    const seen=[],mount=()=>mountCompanion(box,{canSee:()=>front,onCard:x=>seen.push(x)});
    let c=mount();
    const tick=()=>c.update(prefs,{online:false,now:new Date(t)});
    const remount=()=>{c.destroy();c=mount();tick();};
    const pc=(iso,utcOffset=480)=>c.syncNotesDay(notesCycle({ts:Date.parse(iso),utcOffset}));
    window.api={q,read,seen,tick,card,tap,check,remount,pc,notesCycle,setFront:v=>front=v,add:n=>t+=n,
      dayEnd:()=>t=new Date(2026,11,29,23,59,59,800).getTime(),leave:()=>c.leave(),prefs,desk};
    tick();pc('2026-12-29T16:00:00+08:00');
  });
  const state=()=>p.evaluate(()=>api.read()),selected=async k=>assert.equal((await state()).selected,k);
  const wait=()=>p.waitForTimeout(1030);
  const shot=async n=>{if(process.env.NOTES_SHOTS)await p.screenshot({path:path.join(process.env.NOTES_SHOTS,n+'.png')});};
  const first=await state();
  assert.equal(first.notesCycle,Date.UTC(2026,11,29)/86400000);
  assert(!('date' in first));
  assert.deepEqual(first.checks,[false,true]);assert.equal(first.remain,300);assert.equal(first.rounds,2);
  assert(!('fullAt' in first||'reminded' in first));
  assert.equal(await p.locator('.ab-quote').isVisible(),false);
  await p.waitForTimeout(100);await shot('notes-one');
  await p.evaluate(()=>api.tap('edit-notes'));
  assert.equal(await p.locator('.ab-sheet input').count(),2);
  assert(!/校时|回满|电量/.test(await p.locator('.ab-sheet').innerText()));
  await shot('notes-edit');
  await p.evaluate(()=>{api.tap('save-notes');api.check(0);api.tick();api.tick();});
  await selected('notes');assert.deepEqual((await state()).checks,[true,true]);await shot('notes-two');
  await wait();await selected('iss');
  assert.deepEqual(await p.evaluate(()=>api.seen),['notes','iss']);
  assert(await p.locator('.ab-orbitcard').isVisible());
  await p.evaluate(()=>{api.remount();api.card('notes');api.remount();api.tick();});
  await wait();await selected('notes');assert.deepEqual((await state()).checks,[true,true]);
  console.log('PASS old data migration, timer, reversed order, delayed ISS, one switch, manual return and offline reload');
  await p.evaluate(()=>{api.check(1);api.check(1);api.check(0);});
  await wait();await selected('notes');assert.deepEqual((await state()).checks,[false,true]);
  await p.evaluate(()=>{api.check(0);api.tap('edit-notes');});
  await wait();await selected('notes');assert(await p.locator('.ab-sheet input').first().isVisible());
  await p.evaluate(()=>{api.tap('close');api.check(1);api.check(1);api.card('player');});
  await wait();await selected('player');
  await p.evaluate(()=>{api.card('notes');api.check(0);api.check(0);api.leave();});
  await wait();await selected('notes');
  await p.evaluate(()=>{api.check(0);api.check(0);api.setFront(false);});
  await wait();await selected('notes');
  console.log('PASS undo, editing, manual override, navigation and background visibility');
  await p.evaluate(()=>{api.setFront(true);api.dayEnd();api.add(400);api.tick();api.pc('2026-12-30T03:59:59.999+08:00');});
  assert.deepEqual((await state()).checks,[true,true]);
  await p.evaluate(()=>{api.check(1);api.check(1);api.pc('2026-12-30T04:00:00.000+08:00');});
  await wait();await selected('notes');assert.deepEqual((await state()).checks,[false,false]);
  await p.evaluate(()=>{api.check(0);api.add(86400000);api.check(1);});
  await wait();await selected('iss');
  await p.evaluate(()=>{api.add(3*86400000);api.tick();api.remount();api.pc('2026-12-30T05:00:00+08:00');api.pc('2026-12-29T06:00:00+08:00');});
  await selected('iss');assert.deepEqual((await state()).checks,[true,true]);
  await p.evaluate(()=>{api.pc('2027-01-02T11:00:00+08:00');});
  await selected('notes');assert.deepEqual((await state()).checks,[false,false]);
  await p.evaluate(()=>{api.check(0);api.remount();api.pc('2027-01-02T15:00:00+08:00');});
  assert.deepEqual((await state()).checks,[true,false]);
  await p.evaluate(()=>{api.check(1);});
  await wait();await selected('iss');
  await p.evaluate(()=>{api.card('notes');api.check(0);api.check(0);api.remount();});
  await wait();await selected('notes');
  assert(await p.evaluate(()=>{
    const t=Date.parse('2027-01-03T09:00:00Z'),cycle=api.notesCycle;
    return cycle({ts:t,utcOffset:-300})===cycle({ts:t-1,utcOffset:-300})+1&&
      cycle({ts:t,utcOffset:null})===null&&cycle({ts:t})===null&&cycle({ts:0,utcOffset:60})===null;
  }));
  console.log('PASS PC 04:00 boundary, time zones, delayed ISS cancellation, offline across multiple days, same-day remount, stale samples');
  await p.evaluate(()=>{api.tap('edit-notes');document.querySelectorAll('.ab-sheet input').forEach(el=>el.value='委托名称六字');api.tap('save-notes');});
  for(const [width,height] of [[800,360],[640,360],[360,800],[2400,1080]]){
    await p.setViewportSize({width,height});await p.waitForTimeout(80);
    const ok=await p.evaluate(()=>[...document.querySelectorAll('[data-ab=check] span,.ab-slot b,.ab-slot small')].every(el=>el.scrollWidth<=el.clientWidth+1&&el.clientWidth>0));
    assert(ok,'clipping at '+width+' x '+height);
  }
  console.log('PASS note layout in four viewport sizes');
  assert.deepEqual(errors,[]);
 }finally{await b.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
