// Actual A96 layout and timer, simulated Android broadcasts. No phone or agent required.
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const {chromium} = require('playwright');
const root = path.resolve(__dirname, '..');
const web = path.join(root, 'upstream/android/app/src/main/assets/www');
const config = JSON.parse(fs.readFileSync(path.join(root, 'windows/profile.template.json'), 'utf8').replace(/^\uFEFF/, ''));
delete config.display.deskUsbExit;
delete config.display.deskUsbExitSec;
const origin = 'http://127.0.0.1:18765';
const cable = {level:100,plugged:true,source:'usb',usb:{connected:true,configured:true,adb:true}};
const unplug = {level:100,plugged:false,source:'',usb:{connected:false,configured:false,adb:true}};
const prompt = '#deskUsbExit';

async function run() {
  const browser = await chromium.launch({headless:true, executablePath:process.env.A35_CHROME ||
    'C:/Program Files/Google/Chrome/Application/chrome.exe',args:['--disable-background-networking','--no-first-run']});
  try {
    const p = await browser.newPage({isMobile:true,hasTouch:true,viewport:{width:800,height:360}});
    const errors = [];
    let allow = false, offline = false, posts = 0;
    p.setDefaultTimeout(5000);
    p.on('pageerror',e => errors.push(e.message));
    await p.route('**/*',r => {
      const url = new URL(r.request().url());
      if (url.origin !== origin) return r.abort();
      if (url.pathname.startsWith('/panel/')) {
        const file = path.resolve(web,url.pathname.slice(7)||'index.html');
        if (file.startsWith(web+path.sep) && fs.existsSync(file)) return r.fulfill({path:file});
        return r.fulfill({status:404,body:''});
      }
      if (offline) return r.fulfill({status:503,json:{}});
      if (url.pathname.endsWith('/config')) return r.fulfill({json:{config,version:1}});
      if (url.pathname.endsWith('/state')) return r.fulfill({json:{ts:Date.now(),pc:{runId:'agent'},rules:[],cfgVersion:1,events:[]}});
      if (url.pathname.endsWith('/anby/report')) {
        posts++;
        return r.fulfill({status:allow?200:403,json:{}});
      }
      return r.fulfill({json:{}});
    });
    await p.addInitScript(() => {
      window.phone = {b:null,route:'usb',allowed:true,brightness:null,exits:[]};
      window.Android = {
        battery:()=>phone.b==='bad'?'malformed':JSON.stringify(phone.b),
        transport:()=>phone.route, canMinimize:()=>phone.allowed, haptic(){},
        setBrightness:(_key,v)=>{phone.brightness=v;},
        minimizePanel:()=>{phone.exits.push(phone.brightness);window.onAppPause(true);}
      };
    });
    await p.goto(origin+'/panel/',{waitUntil:'domcontentloaded'});
    await p.evaluate(async()=>{window.app=await import('./main.js');window.desk=await import('./a35.js');});
    await p.waitForFunction(()=>app.online && document.body.classList.contains('a35-mode'));
    const sample = (b,route='usb',extra={})=>p.evaluate(({b,route,extra})=>{
      Object.assign(phone,{b,route},extra);
      desk.deskUsbExit.tick();
    },{b,route,extra});
    const confirm = async (b=cable,route='usb')=>{
      await sample(b,route);
      const before=posts;
      for (let i=0;i<5 && posts===before;i++) {
        await p.evaluate(()=>desk.reportDesk(true));
        if (posts===before) await p.waitForTimeout(60);
      }
      assert.ok(posts>before,'report did not reach mock agent');
    };
    const quiet = async () => {
      assert.equal(await p.locator(prompt).count(),0);
      assert.deepEqual(await p.evaluate(()=>phone.exits),[]);
    };
    const shown = async () => {
      await p.locator(prompt).waitFor({state:'visible'});
      assert.equal(await p.locator(prompt+' strong').textContent(),'3');
      const bounds=await p.locator(prompt+' section').boundingBox(),view=p.viewportSize();
      assert.ok(bounds.x>=0 && bounds.y>=0 && bounds.x+bounds.width<=view.width && bounds.y+bounds.height<=view.height);
    };
    const gone = ()=>p.locator(prompt).waitFor({state:'detached',timeout:1100});
    // An offline/manual launch, failed authentication or a Wi-Fi session must stay open.
    await sample(unplug); await quiet();
    await confirm(); await sample(unplug); await quiet();
    allow = true;
    await confirm(cable,'wifi'); await sample(unplug); await quiet();
    // ADB loss and host reboot leave power present. Neither is an unplug.
    await confirm();
    for (const b of [null,'bad',{}, {...unplug,level:-1}, {...unplug,usb:null},
       {...cable,usb:unplug.usb}, {...unplug,usb:cable.usb}, {...unplug,usb:{connected:false,configured:true}}]) {
      await sample(b,'none'); await quiet();
    }
    await sample(unplug,'none'); await shown();
    await sample(cable); await gone(); await quiet();
    // A real Wi-Fi fallback while counting down cancels the pending exit.
    await sample(unplug); await shown(); await sample(unplug,'wifi'); await gone();
    await sample(unplug); await quiet();
    await p.setViewportSize({width:360,height:800});
    await confirm(); await sample(unplug); await shown();
    await p.locator(prompt+' button').first().tap(); await sample(unplug); await quiet();
    await p.setViewportSize({width:800,height:360});
    await confirm(); await sample(unplug); await shown();
    await p.evaluate(()=>window.onAndroidBack()); await sample(unplug); await quiet();
    await confirm(); await sample(unplug); await shown();
    await p.evaluate(()=>window.onAppPause(true)); await quiet();
    await p.evaluate(()=>window.onAppPause(false)); await sample(unplug); await quiet();
    // A report that was in flight before a pause cannot arm a new foreground session.
    await p.evaluate(b=>{
      const stale=desk.deskUsbExit.onReport(b);
      window.onAppPause(true);
      window.onAppPause(false);
      stale();
    },cable);
    await sample(unplug); await quiet();
    // When Android never exposes USB_STATE, require a prior USB power source
    // and the loss of both power and the authenticated agent.
    await confirm({...cable,usb:null});
    await sample({...unplug,usb:null}); await quiet();
    offline = true;
    await p.evaluate(()=>app.setOnline(false));
    await sample({...unplug,usb:null},'none'); await shown();
    offline = false;
    await p.evaluate(()=>{window.onAndroidBack();app.setOnline(true);});
    await quiet();
    for (const setting of [{deskUsbExit:false},{deskUsbExit:true,pin:true}]) {
      await p.evaluate(s=>Object.assign(app.cfg.display,s),setting);
      await confirm(); await sample(unplug); await quiet();
    }
    await p.evaluate(()=>{app.cfg.display.pin=false;});
    await confirm(); await sample(unplug,'usb',{allowed:false}); await quiet();
    await sample(cable,'usb',{allowed:true});
    await p.evaluate(()=>{app.cfg.display.deskUsbExitSec=1;});
    await confirm(); await sample(unplug);
    assert.equal(await p.locator(prompt+' strong').textContent(),'1');
    // Replugged between the last local reading and a tap on Exit.
    await p.evaluate(b=>{phone.b=b;document.querySelector('#deskUsbExit button:last-child').click();},cable);
    await quiet();
    await p.evaluate(()=>{delete app.cfg.display.deskUsbExitSec;});
    await confirm();
    await p.evaluate(()=>app.setAod(true));
    await sample(unplug); await shown();
    await p.locator(prompt+' button').last().tap();
    assert.deepEqual(await p.evaluate(()=>[phone.exits,app.nightOn,app.idle()]),[[-1],false,true]);
    // Wake manually without a cable. The old session must not immediately send us back.
    await p.evaluate(()=>window.onAppPause(false)); await sample(unplug);
    assert.equal(await p.locator(prompt).count(),0);
    await confirm();
    offline = true;
    await p.evaluate(b=>{app.setOnline(false);phone.b=b;},unplug);
    // No manual tick: the actual phone clock must keep checking with no PC connection.
    await p.locator(prompt).waitFor({state:'visible',timeout:2000});
    const start=Date.now();
    await p.waitForFunction(()=>document.querySelector('#deskUsbExit strong')?.textContent==='2');
    await p.waitForFunction(()=>document.querySelector('#deskUsbExit strong')?.textContent==='1');
    await p.waitForFunction(()=>phone.exits.length===2);
    assert.ok(Date.now()-start>=2700,'premature auto-exit');
    assert.deepEqual(await p.evaluate(()=>[phone.exits,app.idle()]),[[-1,-1],true]);
    assert.deepEqual(errors,[]);
    console.log('PASS A96 authenticated USB unplug, Wi-Fi, ADB loss, malformed readings, cancel/replug, pause, pin, clock, system brightness, offline timed exit');
  } finally { await browser.close(); }
}
run().catch(e=>{console.error(e);process.exitCode=1;});
