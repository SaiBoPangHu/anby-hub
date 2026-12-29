// Standard widgets request GPU and media data. Frame batches ride on /state.
// The special view is local to this profile. Other layouts keep the stock renderer.
import { W } from './registry.js';
import { D, cfg, cfgVersion, online, nightOn, dimmed, api, clockNow, pages, curPage, transport, bridge, idle, emit, invalidateMediaFlight, refreshDeskWeather, wallNow, wallTime, gotoPageRef, openOverview, haptic, toast, PREVIEW, setMediaState, setAod, deskTimerSample, deskTimerVersion } from './main.js';
import { deckCommand, deckState } from './widgets/controls.js';
import { mountDesk } from './a35-ui.js';
import { frameMeter } from './a35-frames.js';
import { createDeskUsbExit } from './a35-usb.js';
import { mountDeskBoard, deskAlerts } from './a35-ai.js';
import { undim, applyBrightness, goPage } from './main.js';

import { panelMedia } from './a35-media.js';
import { createWeatherSheet } from './a35-weather.js';
import { mountCompanion, notesCycle } from './companion.js';

let currentCard='focus',previousOnline=null;
const player=panelMedia({
  api:(...args)=>api(...args),clock:()=>clockNow(),read:()=>D.state,
  connected:()=>online===true&&!idle()&&!PREVIEW,
  cancelReads:()=>invalidateMediaFlight(),acceptMedia:x=>setMediaState(x),
  acceptAudio:x=>{if(D.state){D.state.audio=x;emit('state');}}
});
const IDS=['a35-home','a35-game','a35-control'];
const isDesk=ps=>ps?.length===3 && IDS.every(id=>ps.some(p=>p.id===id && p.enabled!==false && !p.subPage));
const desks=new Set();
// This is fed only by an accepted /state frame. Local timer ticks, cached
// views and media replies cannot advance the checklist while disconnected.
let lastCycle=null;
const homeCards=new Set();
export function acceptDeskClock(state){
  if(PREVIEW||!bridge)return;
  const cycle=notesCycle(state);
  if(cycle===null||(lastCycle!==null&&cycle<=lastCycle))return;
  lastCycle=cycle;
  for(const card of homeCards)card.syncNotesDay(cycle);
}
export const deskUsbExit=createDeskUsbExit({
  display:()=>cfg.display||{},
  active:()=>!PREVIEW&&!idle()&&desks.size>0&&document.body.classList.contains('a35-mode'),
  online:()=>online===true,route:()=>transport(),battery,
  canExit:()=>document.getElementById('approval').hidden&&typeof bridge?.minimizePanel==='function'&&bridge.canMinimize?.()===true,
  wake:()=>{undim();try{bridge.setBrightness(-1);}catch(_){}},
  restore:()=>applyBrightness(true),
  exit:()=>{
    if(nightOn)setAod(false);
    undim();
    applyBrightness(true);
    try{bridge.minimizePanel();}catch(_){toast('请使用系统主页键退出');}
  }
});
let panel=null, heartbeat=0, sending=false, lastReport='';
let board=null,lastAi='',lastHost=null;
let lastView='',unsupported=false,homeSheet=null,wire=null;
function jump(page){
  const i=pages.findIndex(p=>p.id===page);
  if(i>=0)goPage(i,true,true);
}
const alerts=deskAlerts(origin=>{
  if(!online||!board||!alerts.capable||alertView()!=='active'||transport()!=='usb')return;
  if(origin!=='a35-control')jump('a35-control');
  board.open(origin==='a35-control'?'':origin);
});
function alertView(){
  if(!alerts.capable)return '';
  if(idle())return 'off';
  if(nightOn||dimmed||document.body.dataset.deskTimer||document.body.classList.contains('card-edit')||
     !document.getElementById('approval')?.hidden||!document.getElementById('overview')?.hidden||
     homeSheet?.hidden===false||wire?.hidden===false||document.getElementById('deskUsbExit'))return 'quiet';
  return 'active';
}
function syncAlerts(page){
  const view=alertView();
  alerts.context(board?.active?'':page,view,D.state?.deskGamePending===true||
    D.state?.rules?.includes('a35-auto-game')===true||!!document.fullscreenElement);
  return view;
}
function resetAi(){
  board?.invalidate();alerts.reset();
  unsupported=false;lastAi=lastReport=lastView='';
}
export function backDeskBoard(){
  return pages[curPage]?.id==='a35-control'&&board?.back();
}
function aiMode(){
  return pages[curPage]?.id==='a35-control'&&!idle()&&!nightOn&&board?.active?board.demand():'';
}
function releaseBoard(){if(lastAi||lastView)reportDesk();}
function panelOptions(){
  const raw=cfg.pages?.find(p=>p.id==='a35-home')?.widgets?.[0]?.options?.anbyPanel;
  try{
    const p=typeof raw==='string'?JSON.parse(raw):raw;
    return p && typeof p==='object' && !Array.isArray(p)?p:null;
  }catch(_){return null;}
}
// Use the same authenticated WebView transport as the stock battery report.
// A stored/offline layout has no confirmed config version. Never acknowledge
// it, a version name from /state, or a browser preview as an applied config.
export async function reportDesk(periodic=false){
  // One final ordinary report may release an AI lease during pause. The
  // existing server timeout still covers a suspended or killed WebView.
  if(PREVIEW||!bridge?.battery||!online||!desks.size||cfgVersion==null)return;
  const page=pages[curPage]?.id;
  if(!IDS.includes(page))return;
  // Leaving by swipe, an automatic game switch or the navigation rail
  // releases the snapshot and decoded portrait, just like explicit Back.
  if(page!=='a35-control'&&board?.active)board.close(true);
  const view=syncAlerts(page);
  if(sending||(idle()&&!lastAi&&(!lastView||lastView==='off')))return;
  const ai=aiMode();
  const version=String(cfgVersion), card=currentCard,clock=nightOn===true,timerRev=deskTimerVersion(),key=page+'|'+version+'|'+card+'|'+clock+'|'+timerRev+'|'+ai+'|'+view;
  if(!periodic&&lastReport===key)return;
  // Route checks cross the Android bridge. Do this on a real report, not
  // every time a tick or unrelated hardware update reaches a widget.
  if((ai||view)&&transport()!=='usb'){alerts.reset();board?.accept(null,false);return reportDesk(true);}
  const reader=board,epoch=reader?.epoch;
  lastReport=key;lastAi=ai;lastView=view;
  sending=true;
  try{
    const q=new URLSearchParams({page,configVersion:version,card,clock:String(clock)});
    if(view)q.set('alertView',view);
    if(ai){
      q.set('ai',ai);
      if(reader.revision)q.set('aiSince',String(reader.revision));
    }
    const sample=clock&&deskTimerSample();
    if(sample)for(const [k,v] of Object.entries(sample))q.set(k,String(v));
    const b=battery();
    if(Number.isInteger(b?.level)&&b.level>=0&&b.level<=100){
      q.set('battery',String(b.level));
      q.set('charging',String(b.plugged===true));
    }
    const confirmUsb=deskUsbExit.onReport(b);
    const reply=await api('/anby/report?'+q,'POST',3000);
    confirmUsb?.();
    if(reader&&board===reader&&reader.epoch===epoch&&online&&!idle()){
      const trusted=reply?.ok===true&&reply.aiCap===true&&transport()==='usb';
      reader.accept(trusted?reply:null,ai);
      syncAlerts(pages[curPage]?.id);
      alerts.accept(trusted&&!unsupported?reply:null,view,pages[curPage]?.id===page);
    }
  }catch(e){
    // An older agent may have taken over between two reports. Never let an
    // unsupported AI query prevent normal reports, clock or USB exit.
    if(view&&board===reader&&reader?.epoch===epoch&&[400,403,404].includes(e.status)){
      unsupported=true;alerts.reset();
    }
    if(ai&&board===reader&&reader.epoch===epoch){
      if([400,403,404].includes(e.status))reader.accept(null,false);
      else reader.failure();
    }
  }
  finally{
    sending=false;
    // A move or a config change while sending needs just the latest snapshot.
    if(pages[curPage]?.id!==page||String(cfgVersion)!==version||currentCard!==card||clock!==(nightOn===true)||timerRev!==deskTimerVersion()||ai!==aiMode()||view!==alertView()||lastReport!==key)reportDesk();
  }
}
export function deskPages(pages) {
  const active=isDesk(pages);
  document.body.classList.toggle('a35-mode',active);
  if(!active||cfg.display?.deskUsbExit===false||cfg.display?.pin===true)deskUsbExit.reset();
  if(!active){
    delete document.body.dataset.deskPalette;
    return pages;
  }
  // buildLayout can reuse the same three mounted widgets when only options
  // changed. Update all of them before acknowledging the new version.
  panel=panelOptions();
  document.body.dataset.deskPalette=['mist','amber'].includes(panel?.theme)?panel.theme:'jade';
  for(const desk of desks)desk.setPanel(panel);
  queueMicrotask(()=>reportDesk());
  return pages.map(p=>({...p,a35Panel:true,widgets:[{
    id:p.id+'-view',type:'a35',x:0,y:0,w:12,h:6,options:{view:p.id.slice(4)}
  }]}));
}
export function deskWeatherEnabled(config) {
  const w=config.weather;
  return !!(w && (String(w.city||'').trim()||Number(w.lat)||Number(w.lon)));
}
const localPackages={music:'in.krosbits.musicolet',camera:'com.e2esoft.ivcam'};
async function localApp(which) {
  if(!bridge?.phoneApps||!bridge.launchApp)throw Error('请在手机端打开此功能');
  let apps;
  for(let i=0;i<6;i++){
    try{apps=JSON.parse(bridge.phoneApps()||'null');}catch(_){apps=null;}
    if(Array.isArray(apps))break;
    await new Promise(done=>setTimeout(done,180));
  }
  if(!Array.isArray(apps))throw Error('手机应用列表还未就绪，请稍后重试');
  const item=apps.find(a=>a?.id===localPackages[which]);
  if(!item)throw Error('请先在手机安装 '+(which==='music'?'Musicolet':'iVCam'));
  if(bridge.launchApp(item.id)!==true)throw Error('手机未能打开此应用，请从桌面启动');
}
function battery(){
  try{return JSON.parse(bridge?.battery?.()||'null');}catch(_){return null;}
}
async function readMic(force=false){
  const d=await deckState(force);
  return (d?.audio?.available && d.audio.devices?.find(v=>v.direction==='input' && v.default && v.canControl!==false && typeof v.muted==='boolean'))||null;
}
const shortcuts=new Set(['snip','desktop','papers','browser','codex']);
async function action(key,value,visible) {
  haptic();
  if(key==='music'||key==='camera')return localApp(key);
  if(PREVIEW)throw Error('布局预览不控制电脑，请在配对手机上操作');
  if(!online)throw Error('电脑已断开');
  if(!visible())throw Error('请先返回对应页面');
  if(key==='volume'||key==='mute')return player.volume(key,value,visible);
  if(['playpause','next','prev'].includes(key))return player.transport(key,value);
  try{
    if(key==='mic'){
      const current=await readMic(true);
      if(!current||current.id!==value?.id||current.muted!==value.muted)throw Error('麦克风状态已变');
      await deckCommand('device',{id:current.id, muted:!current.muted});
    }else if(shortcuts.has(key)){
      await api('/run/a35-'+key,'POST',5000);
    }else if(['measure','pause','new'].includes(key)){
      const result=await api('/games/rtss/'+key,'POST');
      if(result&&D.state)D.state.rtss=result;
    }else throw Error('未知按键');
  }catch(e){
    if(e.status===403)throw Error('当前设备没有控制权限');
    if(key==='mic')throw Error('麦克风状态已变或设备不可用，请重试');
    if(shortcuts.has(key))throw Error('操作未完成，请检查电脑端的快捷键配置');
    throw Error('操作未完成，请检查连接或电脑端设备');
  }
}
W.a35={
  bare:true,needs:['state','tick'],
  create(box,{page,o}){
    const view=o.view;
    if(!IDS.includes('a35-'+view)||page.id!=='a35-'+view)return {};
    let mounted=true,companion=null,lastRoute,lastPaint=0,lastPc=null;
    const frames=view==='game'&&!PREVIEW?frameMeter():null;
    const gameVisible=()=>mounted&&online===true&&!nightOn&&!idle()&&pages[curPage]?.id===page.id&&
      document.getElementById('overview')?.hidden!==false;
    const visible=()=>mounted&&!nightOn&&!dimmed&&!idle()&&pages[curPage]?.id===page.id&&
      document.getElementById('overview')?.hidden!==false&&!box.querySelector('.a-wire:not([hidden])');
    const run=(key,value)=>action(key,value,()=>visible()&&(view!=='home'||currentCard==='player'));
    const leave=()=>{companion?.leave();desk.leaveGame();};
    const desk=mountDesk(box,view,{
      panel,preview:PREVIEW,avoidCutout:true,action:run,readMic,battery,notify:msg=>toast(msg),
      frames,gameVisible,clock:clockNow,haptic,
      weather:()=>{if(visible()){haptic();companion?.showWeather();}},
      connect:()=>{haptic();if(bridge?.connectionSettings)bridge.connectionSettings();else openOverview();},
      go:id=>{
        if(id==='control'&&board?.active){
          if(view==='control'){board.close();return;}
          board.close(true);
        }
        leave();haptic();gotoPageRef('a35-'+id);
      },
      nightClock:()=>{if(PREVIEW)return toast('在手机主页点圆钟图标，打开时钟和计时器');leave();haptic();setAod(true);},
      overview:()=>{leave();haptic();openOverview();}
    });
    const ai=view==='control'&&!PREVIEW&&bridge?.battery?mountDeskBoard(box,{
      visible:()=>visible()&&document.getElementById('approval')?.hidden!==false,
      haptic,clock:clockNow,wall:wallTime,report:()=>reportDesk(),returnTo:jump
    }):null;
    if(ai){
      board=ai;
      document.addEventListener('visibilitychange',releaseBoard);
      document.addEventListener('fullscreenchange',releaseBoard);
      window.addEventListener('anby-pause',releaseBoard);
    }
    companion=view==='home'?mountCompanion(box,{
      preview:PREVIEW||!bridge, notify:msg=>toast(msg),
      createWeather:opts=>createWeatherSheet({...opts,icon:desk.weatherIcon,refresh:bridge&&!PREVIEW?refreshDeskWeather:null}),
      mediaAction:(key,value)=>action(key,value,()=>visible()&&currentCard==='spectrum'),
      canSee:visible,
      send:on=>api('/anby/spectrum?on='+(on?'1':'0'),'POST',3000),
      fetchOrbit:()=>api('/anby/orbit','GET',12500),
      onCard:card=>{currentCard=card;queueMicrotask(()=>reportDesk());},
      office:async code=>{
        if(!visible()||!online||!bridge||PREVIEW)throw Error('请在已连接的手机操作');
        try{await api('/anby/office?action='+encodeURIComponent(code),'POST',4000);}
        catch(e){throw Error(e.status===403?'当前设备没有控制权限':'前台窗口已变化或按键不可用，请重试');}
      }
    }):null;
    const detachBadge=!PREVIEW&&bridge?.battery?alerts.attach(page.id,box.querySelector('.a35-stage')):null;
    const updateCard=(state=player.forView(D.state))=>companion?.update(panel,{online,state,now:new Date(clockNow()),weather:deskWeatherEnabled(cfg)?D.deskWeather:null});
    const onMode=()=>{
      if(!mounted)return;
      if(frames&&!gameVisible())desk.leaveGame();
      if(!visible())companion?.hiding();
      reportDesk();
    };
    const modeWatcher=(view==='home'||frames)&&window.MutationObserver?new MutationObserver(onMode):null;
    modeWatcher?.observe(document.body,{attributes:true,attributeFilter:view==='home'?['class','data-desk-timer']:['class']});
    if(view==='home'){
      homeSheet=box.querySelector('.ab-sheet');wire=box.querySelector('.a-wire');
      for(const modal of [homeSheet,wire,document.getElementById('approval')]){
        if(modal)modeWatcher?.observe(modal,{attributes:true,attributeFilter:['hidden']});
      }
    }
    const pager=document.getElementById('pager'),overview=document.getElementById('overview');
    const checkGame=()=>{if(!gameVisible())desk.leaveGame();};
    if(frames){
      if(overview)modeWatcher?.observe(overview,{attributes:true,attributeFilter:['hidden']});
      pager?.addEventListener('scroll',checkGame,{passive:true});
      document.addEventListener('visibilitychange',checkGame);
      window.addEventListener('anby-pause',desk.leaveGame);
    }
    updateCard();
    if(companion){
      homeCards.add(companion);
      companion.syncNotesDay(lastCycle);
    }
    desks.add(desk);
    if(!heartbeat&&!PREVIEW&&bridge?.battery)heartbeat=setInterval(()=>reportDesk(true),5000);
    return {
      needs:view==='home'?['state','tick','weather','media']:['state','tick'],
      update(kind){
        if(frames)checkGame();
        if(previousOnline!==online){
          if(!online){player.forget();resetAi();}
          previousOnline=online;
        }
        const host=D.state?.pc?.runId;
        if(online&&host!=null&&host!==lastHost){
          if(lastHost!==null)resetAi();
          lastHost=host;
        }
        if(idle() || pages[curPage]?.id!==page.id){companion?.hiding();return;}
        if(nightOn){companion?.hiding();reportDesk();return;}
        if(ai?.active){
          reportDesk();
          ai.tick();
          desk.draw({online,board:true});
          return;
        }
        const actual=player.forView(D.state);
        updateCard(actual);
        reportDesk();
        // Local cards own their own second ticks. Don't repaint the hardware
        // graphs and media between samples. Expiry still clears stale readings.
        const nowMs=clockNow();
        if(kind==='tick' && view==='home' && online && actual?.pc && actual.pc===lastPc &&
           (currentCard==='focus'||currentCard==='notes'||currentCard==='iss') &&
           nowMs>=lastPaint && nowMs-lastPaint<2500 && Math.abs(nowMs-actual.pc.sampledAt)<5800){
          desk.tickClock(wallNow());
          return;
        }
        lastPaint=nowMs;
        lastPc=actual?.pc;
        // The route label only appears on Home. A state message already
        // observes each new connection; timer ticks need no Android roundtrip.
        // USB removal and heartbeat checks still query the live route.
        if(view==='home'&&(kind==='state'||lastRoute===undefined))lastRoute=transport();
        const via=lastRoute;
        desk.draw({
          online,state:actual,now:wallNow(),nowMs,
          transport:via==='usb'?'USB 有线':via==='wifi'?'Wi-Fi 备用':bridge?'确认中':'电脑端',
          weather:deskWeatherEnabled(cfg)?D.deskWeather:null
        });
      },
      destroy(){
        mounted=false;modeWatcher?.disconnect();desks.delete(desk);detachBadge?.();
        if(view==='home')homeSheet=wire=null;
        if(ai){
          if(board===ai)board=null;
          document.removeEventListener('visibilitychange',releaseBoard);
          document.removeEventListener('fullscreenchange',releaseBoard);
          window.removeEventListener('anby-pause',releaseBoard);
          ai.destroy();
        }
        if(frames){
          pager?.removeEventListener('scroll',checkGame);
          document.removeEventListener('visibilitychange',checkGame);
          window.removeEventListener('anby-pause',desk.leaveGame);
        }
        if(!desks.size){player.forget();clearInterval(heartbeat);heartbeat=0;resetAi();lastHost=null;}
        homeCards.delete(companion);companion?.destroy();desk.destroy();
      }
    };
  }
};
