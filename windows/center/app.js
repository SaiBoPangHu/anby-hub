import {mountDesk,deskWeather} from '/panel/a35-ui.js';
import {mountCompanion} from '/panel/companion.js';
import {smallArt} from '/panel/companion-art.js';

const $=s=>document.querySelector(s),$$=s=>[...document.querySelectorAll(s)];
const extension={card:'focus',focusMin:25,focusTask:'专注时光',tone:'daily',nick:'',phrase:'',tapReply:true,autoReply:true,pcIdleMin:15,clockBright:55,spectrumEnabled:false,issCity:'',issLat:0,issLon:0,weatherCity:'',weatherLat:0,weatherLon:0,
 deskUsbOpen:true,deskUsbWake:true,deskUsbExit:true,deskUsbExitSec:3,deskAutoSleep:true,deskSleepSec:15};
const sampleCity={issCity:'北京',issLat:39.90,issLon:116.41};
const cards={
 focus:['汉堡专注钟','专注计时与轮次',0],notes:['六分街便签','每日两项委托',1],
 player:['音乐中心','播放控制与频谱',2],iss:['空间站过境','本地预测过境',5]
};
const initial={link:'off',wifi:false,theme:'jade',art:100,portrait:true,volume:0,mute:false,night:false,auto:true,dim:0,shift:4,wait:5,count:3,delay:20,tab:'home',shade:pref('shade'),enabled:true,app:'',bright:2,notify:pref('notify'),startup:null,nightTime:'00:30',dayTime:'07:30',shortcuts:[],bindings:[],chart:'cpu',config:'home',clock:false,...extension};
const pageList={main:['设备总览','LayoutDashboard'],connect:['设备连接','Cable'],layout:['副屏布局','PanelsTopLeft'],companion:['陪伴与互动','Sparkles'],weather:['主页天气','CloudSun'],theme:['角色与主题','Palette'],keys:['快捷操作','Command'],rules:['场景联动','Workflow'],monitor:['性能监控','Activity'],screen:['时钟与亮度','Clock3'],storage:['存储管理','HardDrive'],settings:['系统设置','Settings']};
const pages={home:['主页','House'],game:['游戏','Gamepad2'],control:['控制','LayoutGrid']};
const palettes={jade:['明亮深绿','#24493a','#d5f88c','#87edda'],mist:['雾蓝薄荷','#243c4b','#a9e7ef','#b3c7ff'],amber:['焦糖暖棕','#4f3830','#ffd294','#ffaf86']};
const metrics=[['cpu','CPU 占用','Cpu','%'],['gpu','GPU 温度','Thermometer','°C'],['ram','内存占用','MemoryStick','%']];
const commands={'a35-snip':['截取屏幕','Scissors'],'a35-desktop':['显示桌面','Monitor'],'a35-files':['文件管理器','Folder'],'a35-browser':['浏览器','Globe'],'a35-codex':['Codex','Terminal']};
let state=JSON.parse(JSON.stringify(initial)),route='main',desk,toastTimer,editKey=0,modalId=null,savedFocus;
let companion=null,pane='cards',panelKey='',phoneKey='',pollTimer,focusFrame=0;
let previewCard=null,previewTick,manualCard=null,requestedPage=null;
let secondTimer,previousDay='',lastSample=null,chartNow=0;
let forecast=null,forecastKey='',weatherNext=0,manualAfter=0,weatherRequest=null;
const I=(name,size='')=>`<svg class="ic" aria-hidden="true"${size?` style="--icon:${size}px"`:''}><use href="#i${name}"/></svg>`;
const escapeHtml=t=>String(t).replace(/[<>&"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const btn=(id,label,icon='',type='btn')=>`<button type="button" class="${type}" data-do="${id}">${icon?I(icon):''}${label}</button>`;
const glyph=(id,title,icon,cls='')=>`<button class="glyph ${cls}" type="button" title="${title}" aria-label="${title}" data-do="${id}">${I(icon)}</button>`;
const arrow=(id,text)=>`<button class="text" data-do="${id}">${text}${I('ChevronRight')}</button>`;
function toggle(k,label){
 return `<button role="switch" aria-checked="${!!state[k]}" class="toggle" data-do="toggle:${k}" aria-label="${label}"></button>`;
}
const seg=(field,items)=>`<div class="seg">${Object.entries(items).map(([v,t])=>`<button class="${String(state[field])===v?'on':''}" data-do="opt:${field}:${v}" aria-pressed="${String(state[field])===v}">${t[1]?I(t[1]):''}${t[0]}</button>`).join('')}</div>`;
const slider=(k,label,min,max,unit='%',step=1)=>`<div class="rangebox"><input type="range" min="${min}" max="${max}" step="${step}" data-key="${k}" aria-label="${label}" value="${state[k]}" style="--p:${(state[k]-min)/(max-min)*100}%"><output>${state[k]}${unit}</output></div>`;
const mark=`<img class="brandmark" width="44" height="44" src="/center/anby-panel.png?v=2.1.1" alt="" draggable="false">`;
const phoneBack=`<svg viewBox="0 0 155 224" fill="none" aria-hidden="true">
<defs><linearGradient id="m1" x1="0" y1="0" x2=".9" y2=".65"><stop stop-color="#9daea9"/><stop offset=".09" stop-color="#e9f2eb"/><stop offset=".25" stop-color="#8babad"/><stop offset=".29" stop-color="#fff"/><stop offset=".56" stop-color="#a9c3b8"/><stop offset="1" stop-color="#6b8581"/></linearGradient>
<linearGradient id="m2" x1="0" y1=".1" x2=".8" y2="1"><stop stop-color="#f1faf1"/><stop offset=".28" stop-color="#d4ebdf"/><stop offset=".52" stop-color="#bee2d3"/><stop offset=".77" stop-color="#a3cabf"/><stop offset="1" stop-color="#8eb2ab"/></linearGradient>
<linearGradient id="m3" x1="0" y1="0" x2="1" y2=".75"><stop stop-color="#546d6a"/><stop offset=".15" stop-color="#c6dbd3"/><stop offset=".25" stop-color="#fff"/><stop offset=".52" stop-color="#a6c8bc"/><stop offset=".85" stop-color="#c1ded1"/><stop offset="1" stop-color="#8caaa0"/></linearGradient>
<radialGradient id="cam"><stop stop-color="#3c6373"/><stop offset=".2" stop-color="#101818"/><stop offset=".48" stop-color="#000911"/><stop offset=".59" stop-color="#202b38"/><stop offset=".78" stop-color="#15181b"/><stop offset="1" stop-color="#080d12"/></radialGradient>
<linearGradient id="glo"><stop stop-color="white" stop-opacity=".22"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
<g id="lens"><circle r="12.8" fill="#7b9691"/><circle r="12" fill="url(#m1)"/><circle r="10.8" fill="url(#cam)"/><circle r="5" fill="none" stroke="#637e89" stroke-opacity=".35"/><circle cx="-1.8" cy="-1.6" r="1.1" fill="#bcdeff" opacity=".7"/><path d="M-8.2 2A8.5 8.5 0 0 1 1.2-8.4" stroke="#889bb0" stroke-width=".7" opacity=".45"/></g>
</defs><g transform="translate(59 8) rotate(18)">
<rect width="100" height="210" rx="16" fill="url(#m1)" stroke="#7d9991" stroke-width="1.3"/>
<rect x="3" y=".8" width="96" height="207" rx="14.5" fill="url(#m2)" stroke="#f4faf6" stroke-width="1.3"/>
<path d="M4 83 98 22V74L4 167Z" fill="url(#glo)"/><path d="M4 166 98 75V92L4 188Z" fill="white" opacity=".07"/>
<rect x="8" y="7" width="44" height="63" rx="11" fill="#7ca599" opacity=".47"/><rect x="9.5" y="5.5" width="43.5" height="62.5" rx="10" fill="url(#m3)" stroke="#d9ede2"/><rect x="11" y="6" width="40" height="60" rx="9" fill="#bcd6cc" opacity=".88"/>
<use href="#lens" x="26" y="22"/><use href="#lens" x="26" y="51"/><circle cx="45" cy="23" r="3.7" stroke="#a0b8af" fill="#fffcef"/><circle cx="45" cy="35" r="1" fill="#6d837b"/>
<path stroke="#63837c" stroke-linecap="round" stroke-width="1.7" d="M0 63v25M100 60v14M100 79v14"/>
<text x="83" y="150" transform="rotate(-90 83 150)" fill="#5e8376" font-family="Segoe UI" font-size="13" letter-spacing="1">oppo</text>
</g></svg>`;
function navItem(k){
 const [name,ic]=pageList[k];
 return `<button class="navlink ${route===k?'active':''}" data-do="go:${k}" ${route===k?'aria-current="page"':''} title="${name}">${I(ic)}<span>${name}</span></button>`;
}
function navigation(){
 return `<aside class="sidebar"><div class="brand">${mark}<div><strong>安比助手 · 副屏</strong><small>ANBY PHONE PANEL</small></div></div>
 <nav aria-label="主导航">${['main','connect'].map(navItem).join('')}<div class="navcap">副屏定制</div>${['layout','companion','weather','theme','keys','rules'].map(navItem).join('')}<div class="navcap">设备管理</div>${['monitor','screen','storage'].map(navItem).join('')}</nav>
 <div style="margin-top:auto;padding-bottom:6px">${navItem('settings')}</div>
 <div class="version" style="margin-top:0"><span>v2.1.1</span><span class="grow"></span>${glyph('help','操作说明','CircleHelp','ghost')}</div></aside><button class="veil" data-do="nav" aria-label="收起导航"></button>`;
}


const fields='revision theme art portrait enabled shortcuts bindings config wifi night nightTime dayTime bright dim shift auto wait count delay app'.split(' ').concat(Object.keys(extension));
const clone=v=>JSON.parse(JSON.stringify(v));
let configEpoch=0,saved=null,live={},disk=null,saving=false,phoneStyle='',latest=0,polling=false,failures=0,conflict=false;
let samples=[],audioAt=0,changing=false,volFlight=false,volNext=null,follow=true,requestAt=0;
const fmt=v=>Number.isFinite(v)?Math.round(v):'—';
const fresh=()=>latest>0&&Date.now()-latest<6200;
const isOff=()=>state.link==='off'||!fresh();
function reported(){
  const f=live.phone;
 if(isOff()||!f||f.online===false)return null;
 const age=Number.isFinite(f.lastSeen)?live.ts-f.lastSeen:0;
 return age<0||age>=15000?null:f;
}
const activePage=()=>{const key=reported()?.page?.replace(/^a35-/,'');return Object.hasOwn(pages,key)?key:null};
// The phone reports its live mode, while the saved default names one music card.
const visibleCard=k=>k==='lab'||k==='office'?'focus':k;
const cardKey=k=>k==='spectrum'?'player':visibleCard(k);
const cardTitle=k=>cards[cardKey(k)][0]+(k==='spectrum'?' · 频谱':k==='player'?' · 简洁':'');
function activeCard(){
 const key=visibleCard(reported()?.card);
 return activePage()==='home'&&Object.hasOwn(cards,cardKey(key))?key:null;
}
const tracking=()=>route==='main'&&follow;
const previewTarget=()=>route==='main'?((follow?activeCard():manualCard)||state.card):state.card;
function previewPrefs(){
 const key=previewTarget();
 if(key==='spectrum')return {...state,card:'player',musicMode:'spectrum'};
 return key===state.card?state:{...state,card:key};
}
function followView(){
 if(route==='main'&&requestedPage){
  if(activePage()===requestedPage.tab){follow=true;manualCard=null;requestedPage=null}
  else if(isOff()||Date.now()>requestedPage.by){requestedPage=null;flash('未收到手机切页确认，可重新跟随手机')}
 }
 if(!tracking())return false;
 const previous=state.tab,clock=state.clock;
 state.tab=activePage()||state.config;
 state.clock=reported()?.clock===true;
 return previous!==state.tab||clock!==state.clock;
}
function leaveClock(){follow=false;state.clock=false;requestedPage=null;render()}
const status=()=>!fresh()?'助手离线':isOff()?'等待手机':state.link==='usb'?'USB 已连接':'Wi-Fi 已连接';
function pref(k,val){
 try{if(val===undefined)return localStorage.getItem('anby.'+k)==='1';localStorage.setItem('anby.'+k,val?'1':'0')}catch{}
}
function config(src=state){return Object.fromEntries(fields.map(k=>[k,src[k]]))}
const dirty=()=>!!saved&&JSON.stringify(config())!==JSON.stringify(saved);
function accept(c){
 if(!c||!c.revision||!Object.hasOwn(palettes,c.theme)||!Object.hasOwn(pages,c.config)||!Array.isArray(c.shortcuts)||c.shortcuts.length!==6||!Array.isArray(c.bindings)||c.bindings.length!==5||!c.bindings.every(k=>Object.hasOwn(commands,k)))throw Error('副屏配置不完整，请检查高级设置');
 const loaded={...extension,...c,night:false,dim:0};
 loaded.card=cardKey(loaded.card);
 if(!Object.hasOwn(cards,loaded.card)||!['daily','brief','silent'].includes(loaded.tone))throw Error('请更新控制中心后再编辑卡片');
 configEpoch++;saved=clone(config(loaded));Object.assign(state,clone(saved));conflict=false;
 if(!saved.weatherCity.trim()){forecast=null;forecastKey='';weatherRequest=null;weatherNext=manualAfter=0}
}
async function api(path,data,action){
 const r=await fetch('/api/'+path,{cache:'no-store',method:data===undefined?'GET':'POST',signal:AbortSignal.timeout(path.startsWith('anby/weather')?16000:6500),
 headers:{...(path==='anby/summary'&&!document.hidden&&['main','monitor','companion','theme','layout','screen','keys'].includes(route)?{'X-Anby-Preview':'1'}:{}),...(action?{'X-Anby-Action':action}:{}),...(data?{'Content-Type':'application/json'}:{})},body:data?JSON.stringify(data):undefined});
 if(!r.ok){
  const detail=await r.json().catch(()=>({}));
  if(r.status===409&&path==='anby/config')conflict=true;
  throw Object.assign(Error(typeof detail.error==='string'?detail.error.slice(0,110):'请求失败 ('+r.status+')，请检查本机助手'),{status:r.status,refreshAfter:detail?.refreshAfter,manualAfter:detail?.manualAfter,throttled:detail?.throttled});
 }
 return r.json().catch(()=>null);
}
function timeStr(ts){return ts?new Date(ts).toLocaleTimeString('zh-CN',{hour12:false}):'—'}
function syncState(){
 if(!fresh())return '助手未连接';
 if(conflict)return '配置已更新';
 if(saving)return '正在保存';
 if(dirty())return '有未应用的更改';
 if(isOff())return '等待手机上线';
 if(reported()?.synced&&saved?.revision===live.revision)return '手机已同步';
 return '等待手机确认';
}
function toolbar(){
 const right=dirty()?glyph('undo','放弃草稿','RotateCcw')+btn('save',saving?'保存中…':isOff()?'保存设置':'应用到手机','Check','btn primary'):
 conflict?btn('reload','重新载入','RefreshCw','btn primary'):
 route==='main'?btn('go:layout','编辑布局','SlidersHorizontal','btn primary'):btn('go:main','返回总览','ArrowLeft','btn primary');
 return `<header class="bar"><div class="left">${glyph('nav','展开导航','PanelLeft','menu')}<h1>${pageList[route][0]}</h1></div><div class="actions">${btn('sync',syncState(),dirty()?'PenLine':live.phone?.synced&&!isOff()?'CircleCheck':'Info','sample')}<i class="separator"></i>${glyph('mode',state.shade?'浅色界面':'深色界面',state.shade?'Sun':'Moon')}${right}</div></header>`;
}
function updateBar(){
 const old=$('.bar');if(!old)return;
 const html=toolbar();
 if(html!==old.dataset.last){old.outerHTML=html;$('.bar').dataset.last=html}
}
async function save(){
 if(saving||!dirty())return;
 if(conflict)return askReload();
 const payload=config();
 for(const key of ['weather','iss']){
  if(!['City','Lat','Lon'].some(suffix=>state[key+suffix]!==saved[key+suffix]))continue;
  const problem=placeProblem(key);
  if(problem)return flash((key==='weather'?'主页天气 · ':'空间站过境 · ')+problem);
  payload[key+'City']=state[key+'City'].trim();
 }
 if(![15,25,45].includes(state.focusMin))return flash('请选择单轮专注时长');
 for(const [key,limit] of Object.entries(textLimits)){
  if(Array.from(state[key]).length>limit||/[<>\x00-\x1f\x7f-\x9f]/u.test(state[key]))return flash('任务、称呼和短句不能包含尖括号或控制字符');
 }
 if(!state.app.trim())return flash('请至少保留一个自定义进程名，可在场景联动里恢复默认值');
 saving=true;updateBar();$('#shell').inert=true;
 try{
  const old=saved.wifi;
  const c=await api('anby/config',payload,'config');
  accept(c);requestAt=Date.now();
  flash(old!==c.wifi?'已保存，请在设备连接中重启助手使网络设置生效':isOff()?'已保存，手机重连后同步':'已保存，等待手机确认');
  if(old!==c.wifi)route='connect';
 }catch(e){flash(e.message)}
 finally{saving=false;$('#shell').inert=false;render();await refresh()}
}
function askReload(){modal('reload','重新载入设置','<p>丢弃本页的草稿，重新读取助手已保存的配置。</p>','reload','重新载入')}
function deviceLabel(){return live.phone?.model&&!/PHA120|A96/i.test(live.phone.model)?escapeHtml(live.phone.model):'OPPO A96 5G'}
function batteryText(){
 const f=reported();
 if(isOff()||!Number.isFinite(f?.battery))return '电量未同步';
 return f.battery+'%　'+(f.charging===true?'已接电源':f.charging===false?'电池供电':'');
}

function heroFoot(){
 const key=previewCard||previewTarget();
 const title=state.clock?clockModes[previewMode()]:state.tab==='game'?'游戏监控':state.tab==='control'?'快捷操作':(cardKey(key)!==state.card?(tracking()?'手机 · ':'预览 · '):'')+cardTitle(key);
 const tools=route==='screen'?'<span class="small">仅预览，手机画面不变</span>':route==='main'&&!follow&&reported()?manualActions():state.clock&&tracking()?btn('clockDemo','本地演示','Clock3','text'):state.clock?btn('leaveClock','退出时钟预览','DoorOpen','text'):
  route==='companion'&&state.tab==='home'?btn('tryReply','试一句回应','Sparkles','text'):
  heroActions();
 return `<div class="left">${I('Palette')}<span>${palettes[state.theme][0]}</span><span class="dot"></span><span>${title}</span></div>${tools}`;
}
function hero(){
 return `<section class="panel hero"><div class="stackhead"><h2>副屏预览</h2><div class="left">${seg('tab',pages)}${glyph('big','放大预览','Maximize2','ghost')}</div></div>
 <div class="matt"><div class="hardware"><div class="glass"><div id="panel"></div></div></div></div>
 <div class="heroFoot">${heroFoot()}</div></section>`;
}
function device(){
 return `<section class="panel device"><div class="phoneClip"><div class="orn">${phoneBack}</div></div><div class="signal ${isOff()?'off':''}">${status()}</div>
 <h2>${deviceLabel()}</h2><div class="spec">2400 × 1080　·　60 Hz</div><div class="battery">${I(state.link==='usb'?'BatteryCharging':'BatteryMedium')} ${batteryText()}</div>
 ${arrow(route==='connect'?'connection':'go:connect',route==='connect'?'连接详情':'连接管理')}</section>`;
}
function quick(){
 return `<section class="panel quick"><h2>快捷控制</h2>
 <div class="row"><div class="left">${I('Gamepad2')}游戏自动切页</div>${toggle('auto','游戏自动切页')}</div>
 <div class="row"><div class="left">${I('Clock3')}时钟与亮度</div>${arrow('go:screen','设置')}</div>
 <div class="row"><div class="left">${I('Wifi')}Wi-Fi 备用</div>${toggle('wifi','Wi-Fi 备用')}</div>
 <div class="line"></div><div class="row" style="min-height:20px"><button class="left" data-do="toggle:mute" aria-label="切换电脑静音">${I(state.mute?'VolumeX':'Volume2')}电脑主音量</button><span class="sm bold accent" id="amp">${state.mute?'已静音':state.volume+'%'}</span></div>${slider('volume','电脑主音量',0,100)}
 </section>`;
}


function manualActions(){
 const send=requestedPage?'<span class="small">等待切页确认</span>':
  !state.clock&&!reported()?.clock&&activePage()!==state.tab?btn('goto','切到手机','Smartphone','text'):'';
 return `<div class="left">${send}${btn('resumeFollow','跟随手机','RefreshCw','text')}</div>`;
}
function heroActions(){
 const id=activePage();
 const tool=route==='theme'?arrow('go:layout','编辑布局'):state.tab==='home'?arrow('go:companion','选择卡片'):state.tab==='game'?arrow('go:monitor','查看性能'):route!=='keys'?arrow('go:keys','编辑按键'):'';
 const action=isOff()||reported()?.clock?'':id===state.tab?`<span class="small muted">${state.tab==='home'&&activeCard()&&activeCard()!==(previewCard||state.card)?'手机卡片不同':'手机当前页'}</span>`:btn('goto','切到手机','Smartphone','text');
 return `<div class="left">${action}${tool}</div>`;
}
const windowMs=60000;
const validMetric=(v,max=Infinity)=>Number.isFinite(v)&&v>=0&&v<=max?v:null;
function gpuOf(pc){
 const candidates=[pc?.gpu,...(Array.isArray(pc?.gpus)?pc.gpus:[])];
 return candidates.find(g=>g&&[g.temp,g.util,g.power].some(v=>validMetric(v)!=null))||candidates.find(Boolean)||null;
}
function resetSamples(){samples=[];lastSample=null;chartNow=0}
function record(data){
 const p=data.pc,ts=Number.isFinite(data.ts)?data.ts:Date.now();
 if(lastSample&&p&&lastSample.run!==p.runId)resetSamples();
 // The server timestamps the actual sample. New HTTP responses are not extra samples.
 chartNow=Math.max(chartNow,ts);
 samples=samples.filter(s=>chartNow-s.ts<windowMs);
 if(!p||p.seq===0){data.pc=null;return}
 const t=Number.isFinite(p.sampledAt)?p.sampledAt:ts;
 const advanced=!lastSample||!Number.isFinite(p.seq)||!Number.isFinite(lastSample.seq)||p.seq>lastSample.seq;
 if(advanced&&t<=chartNow+6000&&t>chartNow-windowMs&&(!lastSample||t>lastSample.ts)){
  const gpu=gpuOf(p);
  const ram=Number.isFinite(p.ramTotalGb)&&p.ramTotalGb>0&&Number.isFinite(p.ramUsedGb)?validMetric(p.ramUsedGb/p.ramTotalGb*100,100):null;
  lastSample={ts:t,seq:p.seq,run:p.runId,pc:p,cpu:validMetric(p.cpu,100),gpu:validMetric(gpu?.temp,200),ram};
  samples.push(lastSample);
 }
 data.pc=lastSample&&chartNow-lastSample.ts<=6000?lastSample.pc:null;
}
const currentSample=()=>fresh()&&live.pc?lastSample:null;
function trace(k,wide=false){
 if(!fresh())return '';
 const w=wide?730:180,h=wide?188:74;
 const points=samples.filter(s=>Number.isFinite(s[k]));
 if(!points.length)return '';
 const top=k==='gpu'?Math.max(100,Math.ceil(Math.max(...points.map(s=>s[k]))/10)*10):100;
 const left=wide?38:4,right=w-6,base=h-6,high=8;
 const X=t=>left+(right-left)*Math.min(1,Math.max(0,1-(chartNow-t)/windowMs));
 const Y=v=>base-(base-high)*Math.max(0,Math.min(top,v))/top;
 const groups=[];let line=null,lastTime=null;
 for(const sample of samples){
  const value=sample[k];
  if(!Number.isFinite(value)){line=null;continue}
  if(!line||sample.ts-lastTime>2500){line=[];groups.push(line)}
  line.push([X(sample.ts).toFixed(1),Y(value).toFixed(1)]);lastTime=sample.ts;
 }
 const hash='c'+k+(wide?'Detail':'');
 const marks=wide?[0,top/2,top].map(v=>`<path d="M${left} ${Y(v)}H${right}" stroke="currentColor" opacity=".2" stroke-dasharray="4 5"/><text x="${left-8}" y="${Y(v)+4}" font-size="12" fill="var(--mild)" text-anchor="end">${v}</text>`).join(''):'';
 const series=groups.map((group,i)=>{
  const d='M'+group.map(pair=>pair.join(' ')).join(' L'),[x,y]=group.at(-1);
  const dot=group.length===1||i===groups.length-1?`<circle cx="${x}" cy="${y}" r="${wide?4:3}" fill="currentColor" stroke="var(--paper)" stroke-width="1.5"/>`:'';
  return `<g class="sampleSegment"><path d="${d}V${base}H${group[0][0]}Z" fill="url(#${hash})"/><path d="${d}" stroke="currentColor" stroke-width="${wide?2.6:2.2}" fill="none" stroke-linejoin="round" stroke-linecap="round"/>${dot}</g>`;
 }).join('');
 return `<svg class="chart" viewBox="0 0 ${w} ${h}" preserveAspectRatio="none" aria-hidden="true"><defs><linearGradient id="${hash}" x1="0" y1="0" x2="0" y2="1"><stop stop-color="currentColor" stop-opacity=".24"/><stop offset="1" stop-color="currentColor" stop-opacity=".01"/></linearGradient></defs>${marks}${series}</svg>`;
}
function hardware(k){
 const p=currentSample()?.pc||{};
 return escapeHtml(k==='cpu'?p.cpuName||'处理器':k==='gpu'?gpuOf(p)?.name||'未读取显卡':p.ramTotalGb>0&&Number.isFinite(p.ramUsedGb)?`${p.ramUsedGb.toFixed(1)} / ${p.ramTotalGb.toFixed(1)} GB`:'系统内存');
}
function metricBody([k,label,ic,u]){
 const val=fmt(currentSample()?.[k]);
 return `<div class="left">${I(ic)}${label}</div><strong>${val}<span>${val==='—'?'':u}</span></strong><p title="${hardware(k)}">${hardware(k)}</p>${trace(k)}`;
}
function performanceBlock(){
 return `<section class="panel perf ${route==='monitor'?'inPage':''}"><div class="stackhead"><div class="left"><h2>电脑性能</h2><span class="muted small">近 60 秒</span></div>${route==='monitor'?'<span class="muted sm">点击指标查看走势</span>':arrow('go:monitor','查看详情')}</div>
 <div class="metricGroup">${metrics.map(m=>`<button class="metric ${m[0]} ${route==='monitor'&&state.chart===m[0]?'picked':''}" data-do="metric:${m[0]}">${metricBody(m)}</button>`).join('')}</div></section>`;
}
function overview(){
 return `<div class="grid">${hero()}<div class="column">${device()}${quick()}</div></div>${performanceBlock()}`;
}
function tickPreview(){
 clearTimeout(previewTick);
 if(!companion||document.hidden||previewCard!=='focus')return;
 const playing=$('#panel')?.shadowRoot?.querySelector('[data-ab="toggle"][aria-label="暂停专注"]');
 if(!playing)return;
 previewTick=setTimeout(()=>{
  if(document.hidden||!companion)return;
  companion.update(previewPrefs(),{online:!isOff(),state:isOff()?{}:live,now:new Date()});tickPreview();
 },1000);
}
const clockModes={clock:'时钟',stopwatch:'秒表',countdown:'倒计时'};
const clockActions={idle:'开始',running:'暂停',paused:'继续',done:'再来一次'};
function timerLabel(state,down){
 return ({idle:'准备计时',running:down?'倒计时中':'正在计时',paused:'已暂停',done:down?'倒计时结束':'已到上限'})[state]||'等待手机同步';
}
const timerIcon=name=>{
 const paths={
  clock:'<circle cx="12" cy="12" r="9.5"/><path d="M12 7v5l4 2"/>',
  stopwatch:'<circle cx="12" cy="14" r="8"/><path d="M9 2h6m-3 0v4m5 2 2.5-2.5M12 14l3-4"/>',
  countdown:'<path d="M5 3h14M5 21h14M7 3v3q0 3 5 6q5-3 5-6V3M7 21v-3q0-3 5-6q5 3 5 6v3M10 18h4"/>',
  start:'<path d="m7 4 12 8-12 8Z" fill="currentColor"/>',pause:'<path stroke-width="4" d="M8 5v14M16 5v14"/>',
  reset:'<path d="M4 10a8.4 8.4 0 1 1 1 7M4 4v6h6"/>',edit:'<path d="m4 16 12-12a2.83 2.83 0 0 1 4 4L8 20l-5 1zM14 6l4 4"/>'
 };
 return `<svg aria-hidden="true" viewBox="0 0 24 24" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" fill="none">${paths[name]}</svg>`;
};
const clockPresets=[1,5,10,25];
const clockModeOf=p=>Object.hasOwn(clockModes,p?.clockMode)?p.clockMode:'clock';
const nextTimer=(total=0)=>({timerTotal:total,timerMs:total,timerState:'idle',timerAt:0});
const newClock=()=>({mode:'clock',stopwatch:nextTimer(),countdown:nextTimer(300000),edit:null});
let demo=newClock();
const previewMode=()=>tracking()?clockModeOf(reported()):demo.mode;
function timerView(mode){
 const remote=tracking(),src=remote?reported():demo[mode],countdown=mode==='countdown';
 let {timerState:status,timerMs:ms,timerAt:at,timerTotal:total}=src||{};
 const valid=v=>Number.isFinite(v)&&v>=0&&v<=359999999;
 if(!Object.hasOwn(clockActions,status)||!valid(ms)||countdown&&!valid(total))return null;
 if(status==='running'&&Number.isFinite(at)&&(!remote||at>0)){
  const elapsed=Math.max(0,(remote?serverTime():performance.now())-at);
  ms=countdown?Math.max(0,ms-elapsed):Math.min(359999000,ms+elapsed);
 }
 if(countdown&&status==='done')ms=0;
 if(status==='running'&&(countdown?ms===0:ms>=359999000))status='done';
 return {status,ms,total:countdown?total:0};
}
const clockDigits=n=>String(n).padStart(2,'0');
const clockParts=s=>[Math.floor(s/3600),Math.floor(s/60)%60,s%60];
function clockText(ms,countdown){
 const seconds=countdown?Math.ceil(ms/1000):Math.floor(ms/1000);
 return clockParts(seconds).map(clockDigits).join(':');
}
function clockDemo(){
 const mode=previewMode(),view=mode==='clock'?null:timerView(mode);
 demo=newClock();demo.mode=mode;
 if(view)demo[mode]={timerState:view.status,timerTotal:view.total,timerMs:view.ms,timerAt:performance.now()};
 follow=false;requestedPage=null;
 drawPhone();patch('.heroFoot',heroFoot());flash('仅在电脑演示，手机计时不变');
}
function clockAction(b){
 if(tracking())return flash('正在跟随手机，可点「本地演示」试用计时');
 const {mode,minutes,action,step}=b.dataset;
 if(mode){demo.mode=mode;demo.edit=null}
 else if(demo.mode!=='clock'){
  const id=demo.mode,view=timerView(id);
  if(step&&demo.edit){
   const [i,delta]=step.split(',').map(Number),max=i?60:100;
   demo.edit[i]=(demo.edit[i]+max+delta)%max;
  }else if(action==='custom')demo.edit=clockParts(Math.floor(view.total/1000));
  else if(action==='cancel')demo.edit=null;
  else if(action==='clear')demo.edit=[0,0,0];
  else if(action==='apply'&&demo.edit){
   const [h,m,s]=demo.edit,seconds=h*3600+m*60+s;
   if(!seconds)return flash('请设置至少 1 秒');
   demo.countdown=nextTimer(seconds*1000);demo.edit=null;
  }else if(minutes&&id==='countdown'&&view.status==='idle')demo.countdown=nextTimer(Number(minutes)*60000);
  else if(action==='reset'&&view.status!=='running')demo[id]=nextTimer(view.total);
  else if(action==='toggle'){
   demo[id]={timerState:view.status==='running'?'paused':'running',timerAt:performance.now(),
    timerTotal:view.total,timerMs:view.status==='done'?view.total:view.ms};
  }
 }
 drawPhone();patch('.heroFoot',heroFoot());void requestWeather();
}
function mountClock(box){
 const editor=['时','分','秒'].map((label,i)=>`<div>
   <button data-step="${i},1" aria-label="增加${label}">+</button>
   <b>00</b><span>${label}</span>
   <button data-step="${i},-1" aria-label="减少${label}">−</button></div>`).join('');
 box.innerHTML=`<section class="clockFrame" data-palette="${state.theme}">
 <div class="clockTabs" role="group" aria-label="时钟功能">${Object.entries(clockModes).map(([k,v])=>`<button data-mode="${k}">${timerIcon(k)}${v}</button>`).join('')}</div>
 <div class="clockContent">
  <span class="clockBody clockFace"></span>
  <div class="clockCalendar"><span class="clockDate"></span><span class="clockWeather"></span></div>
  <div class="clockEdit" hidden>${editor}</div>
  <div class="clockPresets" hidden>${clockPresets.map(m=>`<button data-minutes="${m}">${m} 分钟</button>`).join('')}<button data-action="custom">${timerIcon('edit')}自定义</button></div>
  <div class="clockStatus" hidden><b></b><span></span><i hidden></i></div>
  <div class="clockActions" hidden><button data-action="reset">${timerIcon('reset')}复位</button><button data-action="toggle" class="accent">开始</button></div>
  <div class="clockConfirm" hidden><button data-action="cancel">取消</button><button data-action="clear">清零</button><button data-action="apply" class="accent">确定</button></div>
 </div>
 <div class="clockControls"><div class="clockBar">☼<input type="range" min="20" max="100" aria-label="预览时钟亮度"><b></b></div><button type="button" class="exitClock accent">退出时钟</button></div>
 </section>`;
 box.querySelector('.clockBar input').oninput=e=>{
  const field=route==='screen'&&$('[data-key=clockBright]');
  if(field){field.value=e.target.value;field.dispatchEvent(new Event('input',{bubbles:true}))}
  else{demo.bright=e.target.valueAsNumber;drawPhone()}
 };
 box.addEventListener('click',e=>{
  const b=e.target.closest('button');if(!b)return;
  if(b.classList.contains('exitClock'))return leaveClock();
  clockAction(b);
 });
}
function tickClock(){
 const now=new Date();
 if(!state.clock){if(state.tab==='home')desk?.tickClock?.(now);return}
 const root=$('#panel')?.shadowRoot;if(!root)return;
 const el=s=>root.querySelector(s);
 const put=(node,text)=>{if(node.textContent!==text)node.textContent=text};
 const mode=previewMode(),clock=mode==='clock',down=mode==='countdown';
 const edit=!tracking()&&down&&demo.edit;
 const view=clock?null:timerView(mode);
 const frame=el('.clockFrame');if(!frame)return;
 const presets=down&&view?.status==='idle'&&!edit;
 const key=[mode,view?.status,view?.total,tracking(),!!edit].join('|');
 if(frame.dataset.view!==key){
  frame.dataset.view=key;frame.dataset.mode=mode;
  frame.classList.toggle('done',view?.status==='done');
  el('.clockBar input').disabled=tracking();
  for(const b of root.querySelectorAll('.clockTabs button'))b.setAttribute('aria-pressed',String(b.dataset.mode===mode));
  el('.clockCalendar').hidden=!clock;el('.clockFace').hidden=!!edit;
  el('.clockEdit').hidden=el('.clockConfirm').hidden=!edit;
  el('.clockPresets').hidden=!presets;el('.clockActions').hidden=clock||!!edit;
  el('.clockStatus').hidden=clock||presets||!!edit;
  for(const b of root.querySelectorAll('[data-minutes]'))b.setAttribute('aria-pressed',String(Number(b.dataset.minutes)*60000===view?.total));
  el('[data-action=custom]').setAttribute('aria-pressed',String(presets&&!clockPresets.includes(view.total/60000)));
  el('[data-action=toggle]').disabled=!view;
  el('[data-action=reset]').disabled=!view||view.status==='running'||view.status==='idle';
  el('[data-action=toggle]').innerHTML=timerIcon(view?.status==='running'?'pause':'start')+(clockActions[view?.status]||'开始');
  put(el('.clockStatus b'),timerLabel(view?.status,down));
  el('.clockStatus i').hidden=!down||!view?.total;
 }
 const face=el('.clockFace');
 if(clock){
  put(face,timeStr(now));
  const day=now.toDateString();
  if(day!==previousDay){previousDay=day;put(el('.clockDate'),now.toLocaleDateString('zh-CN',{month:'long',day:'numeric',weekday:'long'}))}
  const raw=visibleWeather(),wx=deskWeather(raw,serverTime());
  put(el('.clockWeather'),raw?raw.city+' · '+wx.label:'');
 }else if(edit){
  root.querySelectorAll('.clockEdit b').forEach((n,i)=>put(n,clockDigits(edit[i])));
  el('[data-action=apply]').disabled=!edit.some(Boolean);
 }else{
  put(face,view?clockText(view.ms,down):'--:--:--');
  if(!presets){
   put(el('.clockStatus span'),'现在 '+timeStr(now));
   if(down&&view?.total)el('.clockStatus i').style.setProperty('--left',Math.min(100,100*view.ms/view.total)+'%');
  }
  if(view?.status==='running'){
   const phase=view.ms%1000;
   return down?phase||1000:1000-phase;
  }
 }
}
function runClock(){
 clearTimeout(secondTimer);
 if(document.hidden||!$('#panel')||(!state.clock&&state.tab!=='home'))return;
 const timerDelay=tickClock();
 secondTimer=setTimeout(runClock,5+Math.min(timerDelay??1000,1000-Date.now()%1000));
}
function drawPhone(force=false){
 if(state.clock){
  const root=$('#panel')?.shadowRoot;if(!root)return;
  runClock();
  const bright=tracking()||route==='screen'?state.clockBright:demo.bright??state.clockBright;
  root.querySelector('.clockBody').style.opacity=bright/100;
  root.querySelector('.clockBar b').textContent=bright+'%';
  root.querySelector('.clockBar input').value=bright;
  return;
 }
 if(!desk)return;
 const online=!isOff(),current=online?live:{},now=new Date();
 const prefs=previewPrefs(),weather=visibleWeather();
 const panel=JSON.stringify([prefs.theme,prefs.art,prefs.portrait,prefs.enabled,prefs.shortcuts,prefs.bindings,prefs.musicMode,...Object.keys(extension).map(k=>prefs[k])]);
 if(panel!==panelKey||force){desk.setPanel(prefs);panelKey=panel;force=true}
 const {pc,media,audio,anby,rtss,gameFrames}=current;
 const stamp=JSON.stringify([online,state.link,reported()?.battery,reported()?.charging,weather,Math.trunc(now/60000),
  state.tab==='control'?[audio?.volume,audio?.muted,audio?.canControl,Math.trunc(now/3000)]:[pc?.runId,pc?.seq,pc?.sampledAt,pc?.cpu,gpuOf(pc)?.temp,pc?.ramUsedGb],
  state.tab==='game'?(gameFrames?[gameFrames.session,gameFrames.pid,gameFrames.updatedAt,gameFrames.status,gameFrames.app,gameFrames.fps,gameFrames.owner]:rtss):['player','spectrum'].includes(previewCard||prefs.card)?[media?.title,media?.artist,media?.playing,media?.readOnly,media?.canPrev,media?.canNext,media?.canPlayPause,media?.controlId,audio?.volume,audio?.muted,anby?.spectrumActive]:null]);
 if(!force&&phoneKey===stamp)return;
 phoneKey=stamp;
 const view={online,transport:state.link==='usb'?'USB 有线':state.link==='wifi'?'Wi-Fi 备用':'等待连接',now,nowMs:serverTime(),state:current,weather};
 desk.draw(view);companion?.update(prefs,view);
}
function mount(){
 companion?.destroy();companion=null;desk?.destroy();desk=null;
 phoneKey=panelKey=previousDay='';previewCard=null;clearTimeout(previewTick);clearTimeout(secondTimer);
 const root=$('#panel');if(!root)return;
 const shadow=root.shadowRoot||root.attachShadow({mode:'open'});
 shadow.innerHTML=`<style>*{box-sizing:border-box}${phoneStyle}
 .clockFrame{--accent:#d5f88c;--muted:#c2dcd1;position:absolute;inset:0;background:#0d1a17;color:#f7fbf9;display:grid;grid-template-rows:5.6cqw minmax(0,1fr) 6.15cqw;justify-items:center;padding:1.7cqw 4cqw;gap:.72cqw;line-height:1.15;font-variant-numeric:tabular-nums}
 .clockFrame[data-palette=mist]{--accent:#a9e7ef;--muted:#c8dcf3;background:#0e1a24}
 .clockFrame[data-palette=amber]{--accent:#ffd294;--muted:#ecd9c6;background:#211612}
 .clockFrame [hidden]{display:none!important}
 .clockFrame button{height:5.4cqw;border:0;padding:0 2cqw;border-radius:1.5cqw;background:#ffffff12;color:inherit;cursor:pointer;line-height:1.1;font-family:inherit;font-size:2cqw;font-weight:600;white-space:nowrap}
 .clockFrame button:disabled{opacity:.48;cursor:default}
 .clockFrame button:focus-visible{outline:.28cqw solid var(--accent);outline-offset:.16cqw}
 .clockFrame button:enabled:hover{box-shadow:inset 0 0 0 .17cqw var(--muted)}
 .clockFrame button.accent,.clockFrame button[aria-pressed=true]{background:var(--accent);color:#17241f}
 .clockTabs,.clockControls,.clockBar,.clockActions,.clockConfirm,.clockPresets,.clockCalendar,.clockEdit,.clockEdit>div{display:flex;justify-content:center;align-items:center;gap:1.25cqw}
 .clockTabs{border-radius:1.6cqw;padding:.4cqw;gap:.25cqw;background:#ffffff12}
 .clockFrame button{display:flex;align-items:center;justify-content:center;gap:.8cqw}
 .clockFrame svg{width:2.35cqw;height:2.35cqw;flex:none}
 .clockTabs button{width:14.6cqw;height:4.8cqw;border-radius:1.22cqw;background:transparent}
 .clockContent{display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;gap:.95cqw;min-width:0;width:100%}
 .clockFace{font:600 13.5cqw/1.05 system-ui,sans-serif;letter-spacing:-.04em;font-variant-numeric:tabular-nums}
 .clockFrame:not([data-mode=clock]) .clockFace{font-size:11.7cqw}
 .clockCalendar,.clockStatus{font-size:2.2cqw;color:var(--muted);max-width:96%;gap:2.2cqw;white-space:nowrap}
 .clockCalendar{flex-direction:column;gap:.75cqw}.clockWeather{max-width:100%;overflow:hidden;text-overflow:ellipsis;color:var(--accent)}
 .clockWeather:empty{display:none}
 .clockStatus,.clockPresets,.clockActions,.clockConfirm,.clockEdit{width:57cqw}
 .clockStatus{display:flex;align-items:center;justify-content:center;position:relative;height:4.85cqw;font-size:2cqw}
 .clockStatus b,.clockFrame.done .clockFace{color:var(--accent)}
 .clockStatus span{border-left:1px solid #ffffff33;padding-left:2.2cqw}
 .clockStatus i{position:absolute;inset:auto 0 -.1cqw;height:.5cqw;border-radius:1cqw;background:linear-gradient(to right,var(--accent) var(--left),#ffffff1c var(--left))}
 .clockPresets,.clockActions,.clockConfirm{gap:1cqw}
 .clockPresets button{height:4.85cqw;flex:1;padding:0;font-size:1.8cqw;gap:.45cqw}
 .clockPresets button[data-action]{flex:1.3}
 .clockPresets button[aria-pressed=true]{color:var(--accent);background:#ffffff0a;box-shadow:inset 0 0 0 .18cqw var(--accent)}
 .clockActions button,.clockConfirm button{flex:1}
 .clockEdit{gap:1.25cqw}
 .clockEdit>div{display:grid;flex:1;grid-template-columns:auto auto;gap:.55cqw;font-size:2.2cqw;color:var(--muted);background:#ffffff09;border-radius:1.5cqw}
 .clockEdit>div span{align-self:center;justify-self:start}
 .clockEdit>div b{justify-self:end}
 .clockEdit b{font-size:5.5cqw;line-height:1.1;color:#f7fbf9}
 .clockEdit button{grid-column:1/-1;height:4.6cqw;font-size:2.8cqw;line-height:1;background:none;color:var(--accent)}
 .clockBar,.clockFrame .exitClock{height:6.15cqw;border-radius:1.8cqw;padding:0 1.7cqw;font-size:2.1cqw}
 .clockBar{color:var(--accent);font-size:2.8cqw;background:#ffffff12}
 .clockBar b{width:5.5cqw;color:#f7fbf9;font-size:1.9cqw;text-align:right}
 .clockBar input{margin:0;width:22cqw;height:4.2cqw;accent-color:var(--accent);cursor:pointer}
 .clockBar input:disabled{cursor:default}
 .clockFrame .exitClock{min-width:17cqw;font-weight:700}
 .clockFrame:not([data-mode=clock]) .exitClock{background:#ffffff13;color:var(--accent);box-shadow:inset 0 0 0 1px #ffffff14}
 .a-song b{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.a-sky .a-icon{height:23px;width:23px}
 </style><main class="w-a35"></main>`;
 const box=shadow.querySelector('main');
 if(state.clock){
  mountClock(box);drawPhone();return;
 }
 demo=newClock();
 const preview=()=>flash('副屏内的按键仅用于预览，不会执行电脑或手机操作');
 desk=mountDesk(box,state.tab,{
  avoidCutout:true,preview:true,panel:previewPrefs(),weather:()=>to('weather'),
  go:id=>selectTab(id),connect:()=>to('connect'),notify:flash,overview:()=>to('settings'),
  nightClock:()=>{follow=false;state.clock=true;render()},
  battery:()=>Number.isFinite(reported()?.battery)?{level:live.phone.battery,plugged:!!live.phone.charging}:null,
  readMic:async()=>{
   if(isOff())return null;
   const d=await api('controls/state');
   return d?.audio?.devices?.find(item=>item.direction==='input'&&item.default&&item.canControl!==false&&typeof item.muted==='boolean')||null;
  },action:async()=>{preview()}
 });
 if(state.tab==='home'){
  companion=mountCompanion(box,{preview:true,notify:flash,onCard:key=>{
   key=visibleCard(key);
   if(route==='main'&&previewCard&&key!==previewTarget()){follow=false;manualCard=key;requestedPage=null}
   previewCard=key;
   queueMicrotask(()=>{patch('.heroFoot',heroFoot());tickPreview()});
  }});
  box.addEventListener('click',e=>{if(e.target.closest('[data-ab]'))queueMicrotask(tickPreview)});
 }
 drawPhone(true);
}
function audioReady(){return fresh()&&Number.isFinite(live.audio?.volume)&&live.audio?.canControl!==false}
function syncVol(){
 const slider=$('.quick [data-key=volume]'),amp=$('#amp'),mute=$('.quick [data-do="toggle:mute"]');
 if(!slider)return;
 slider.disabled=mute.disabled=!audioReady();
 if(!changing&&slider.value!==String(state.volume)){slider.value=state.volume;slider.style.setProperty('--p',state.volume+'%')}
 const display=!audioReady()?'不可用':state.mute?'已静音':state.volume+'%';if(amp.textContent!==display)amp.textContent=display;
 const symbol=state.mute?'#iVolumeX':'#iVolume2',use=mute.querySelector('use');if(use.getAttribute('href')!==symbol)use.setAttribute('href',symbol);
}
async function changeVolume(number){
 if(!audioReady())return;
 volNext=number;
 if(volFlight)return;
 volFlight=true;
 try{
  while(volNext!==null){
   const v=volNext;volNext=null;
   const data=await api('volume?'+(v==='mute'?'op=mute':'level='+v),null);
   if(data&&Number.isFinite(data.volume)){live.audio=data;audioAt=Date.now();if(!changing&&volNext===null){state.volume=data.volume;state.mute=data.muted;syncVol();drawPhone()}}
  }
 }catch(e){
  state.volume=audioReady()?Math.round(live.audio.volume):0;state.mute=!!live.audio?.muted;
  syncVol();flash(e.message);
 }
 finally{volFlight=false}
}
function foot(){
 const id=activePage();
 const current=activeCard(),activity=current?' · '+cardTitle(current)+(cardKey(current)!==saved.card?'（电脑默认 '+cards[saved.card][0]+'）':''):''; 
 const board=reported()?.clock?clockModes[clockModeOf(reported())]:pages[id]?.[0]?pages[id][0]+activity:null;
 return `${I('MonitorSmartphone')}<span>${fresh()?isOff()?'手机离线 · 可编辑并保存设置':board?'手机正在显示'+board:'等待手机回报当前页面':'无法连接本机助手，正在重试'}　·　${latest?'更新于 '+timeStr(latest):'等待数据'}　·　预览内的按键不执行真实操作</span>`;
}
const patchHistory=new WeakMap();
function patch(selector,html){
 const el=$(selector);if(!el||patchHistory.get(el)===html)return;
 patchHistory.set(el,html);el.innerHTML=html;
}
function render(){
 document.documentElement.classList.toggle('night',state.shade);
 $('#shell').innerHTML=navigation()+`<main class="workspace"><div class="inner">${toolbar()}<div class="body">${route==='main'?overview():pageContents()}</div><div class="bottomline">${foot()}</div></div></main>`;
 $('.bar').dataset.last=toolbar();mount();syncBig();syncVol();runClock();updateWeatherText();void requestWeather();
}
function refreshView(){
 if(!saved)return;
 updateBar();syncVol();drawPhone();
 patch('.bottomline',foot());
 if($('.device')){
  for(const [selector,value] of [['.signal',status()],['h2',live.phone?.model&&!/PHA120|A96/i.test(live.phone.model)?live.phone.model:'OPPO A96 5G']]){
   const node=$('.device '+selector);if(node.textContent!==value)node.textContent=value;
  }
  $('.device .signal').classList.toggle('off',isOff());
  patch('.device .battery',I(state.link==='usb'?'BatteryCharging':'BatteryMedium')+' '+batteryText());
 }
 if($('.heroFoot'))patch('.heroFoot',heroFoot());
 if($('.metricGroup'))metrics.forEach(m=>patch('.metric.'+m[0],metricBody(m)));
 if(route==='monitor'){patch('#graph',detailGraph());patch('#liveFrames',gameStats());patch('.parts',parts())}
 if(route==='connect')patch('#liveSteps',liveSteps());
 if(route==='screen')patch('#idleState',idleState());
 if(route==='weather')updateWeatherText();
 void requestWeather();
 if(route==='companion'&&$('#cardLive'))patch('#cardLive',spectrumStatus());
}
function flash(text){
 const m=$('#message');clearTimeout(toastTimer);m.textContent=text;m.classList.add('open');toastTimer=setTimeout(()=>m.classList.remove('open'),2300);
}


function section(title,body,extra='',style=''){return `<section class="panel section ${style}"><div class="between"><h2>${title}</h2>${extra}</div>${body}</section>`}
function setting(icon,label,note,end='',simple=''){
 return `<div class="setting ${simple}"><div class="left">${icon?`<span class="square">${I(icon)}</span>`:''}<div><strong>${label}</strong>${note?`<p>${note}</p>`:''}</div></div>${end}</div>`;
}
function choice(k,items,label){
 return `<select data-key="${k}" aria-label="${label}">${items.map(([v,tag])=>`<option value="${v}" ${String(v)===String(state[k])?'selected':''}>${tag}</option>`).join('')}</select>`;
}
function field(label,body){return `<div class="fieldrow"><label>${label}</label>${body}</div>`}
function hint(text,icon='Info'){
 return `<div class="note">${I(icon,17)}<span>${text}</span></div>`;
}

function detailGraph(){
 const [k,, ,u]=metrics.find(m=>m[0]===state.chart);
 const nums=fresh()?samples.map(s=>s[k]).filter(Number.isFinite):[];
 const caption=nums.length?('近 60 秒 · '+nums.length+' 个有效采样'+(Number.isFinite(currentSample()?.[k])?'':' · 当前暂无新值')):'等待有效采样';
 return `<div class="chartLarge ${k}">${nums.length?trace(k,true):'<div class="empty">正在等待有效采样</div>'}</div><div class="between muted small graphTime"><span>60 秒前</span><span>30 秒前</span><span>现在</span></div>
 <p class="samplesCaption">${caption}</p><div class="averages">${[['最低',Math.min(...nums)],['采样均值',nums.reduce((a,b)=>a+b,0)/nums.length],['最高',Math.max(...nums)]].map(([title,v])=>`<div>${title}<strong>${nums.length?fmt(v)+' '+u:'—'}</strong></div>`).join('')}</div>`;
}
// The desktop gets the live rate only. Keep the same source and freshness
// decision for both the monitor card and the shared phone preview.
function normalizeFrames(data){
 const r=data.gameFrames;
 if(r){
  const age=data.ts-r.updatedAt;
  const stale=!Number.isFinite(r.updatedAt)||!Number.isFinite(age)||age>6000||age< -1000;
  let status=r.status;
  if(status==='ok'&&stale)status='stale';
  if(status==='ok'&&!(Number.isFinite(r.fps)&&r.fps>0))status='no_frames';
  if(status!=='ok')data.gameFrames={...r,status,fps:null,batches:[]};
 }else if(data.rtss?.status==='ok'&&Number.isFinite(data.rtss.updatedAt)&&Math.abs(data.ts-data.rtss.updatedAt)>6000){
  data.rtss={...data.rtss,status:'stale',fps:null,low1:null,frameTimeMs:null};
 }
}
function frameInfo(){
 return `<details class="issDetails frameInfo"><summary>采集条件与手机统计</summary>
 <p>手机保持连接并打开游戏页，游戏在电脑前台运行时，副屏才请求帧数据。电脑预览不会启动采集。</p>
 <p>副屏可独立使用随附的 PresentMon。若安比桌宠已在采集同一游戏，副屏可共享它的帧数据。</p>
 <p>在手机游戏页点「开始统计」，由手机计算平均 FPS、1% Low 和 0.1% Low。</p></details>`;
}
function gameStats(){
 const service=fresh(),legacy=service&&!live.gameFrames&&!!live.rtss;
 const r=service?(live.gameFrames||live.rtss):null;
 const ok=r?.status==='ok'&&Number.isFinite(r.fps)&&r.fps>0;
 const source=legacy?'旧版 RTSS':'PresentMon';
 const provider=ok&&!legacy?(r.owner===true?'副屏采集':r.owner===false?'桌宠共享':''):'';
 const waiting=!reported()?'等待手机连接':activePage()!=='game'||reported().clock?'请在手机上打开游戏页':'等待游戏进入前台';
 const reasons={waiting,starting:'正在启动采集',no_frames:'等待游戏画面',permission:'采集权限不足',unavailable:'采集暂不可用',
  stale:'帧率采样已过期',not_installed:'旧版采集未安装',not_running:'旧版采集未运行',no_game:'等待游戏启动',game_not_detected:'未检测到游戏'};
 const name=ok?(typeof r.app==='string'&&r.app.trim()?r.app:'游戏运行中'):!service?'等待连接电脑助手':
  Object.hasOwn(reasons,r?.status)?reasons[r.status]:'等待帧率数据';
 const fps=ok?(r.fps<1?'&lt;1':fmt(r.fps)):'—';
 const measured=legacy&&Number.isFinite(r.frameTimeMs)&&r.frameTimeMs>0;
 const ms=ok?(measured?r.frameTimeMs:1000/r.fps):null;
 return `<div class="frameSource"><span>${source}</span>${provider?`<b>${provider}</b>`:''}</div>
 <div class="frameValues"><div class="reading">${fps} <small>FPS</small></div>
 <div class="frameLatency"><span>${measured?'帧时间':'折算帧时间'}</span><strong>${Number.isFinite(ms)?ms.toFixed(2):'—'} ms</strong></div></div>
 <p class="frameApp" title="${escapeHtml(name)}">${escapeHtml(name)}</p>`;
}
const parts=()=>metrics.map(([k,,ico])=>`<div>${I(ico)}<span>${hardware(k)}</span></div>`).join('');
function metricFocus(){
 const [,name,ic]=metrics.find(([v])=>v===state.chart);
 return `${performanceBlock()}<div class="grid sub">${section(name+'走势','<div id="graph">'+detailGraph()+'</div>',`<span class="tag">${I(ic)} 近 60 秒</span>`)}
 <div class="column">${section('游戏帧率',`<div id="liveFrames">${gameStats()}</div>${frameInfo()}${btn('show:game','预览游戏页','Gamepad2','btn pale full')}`)}
 ${section('硬件信息',`<div class="parts">${parts()}</div>`)}</div></div>`;
}
const usbMsg=()=>({
 'disabled':'当前服务未启用 USB','remote-adb':'ADB 未使用本机端口','adb-not-found':'缺少随附的 ADB 工具','adb-conflict':'ADB 版本冲突','pending-trust':'手机等待信任，请前往高级设置核对设备','unauthorized':'请在手机上确认这台电脑的 USB 调试授权','app-missing':'请在手机上安装安比助手 · 副屏','tunnel-pending':'正在建立 USB 通道','connected':'USB 通道就绪，请在 A96 前台打开新版助手','waiting':'请接入 USB 数据线并确认手机已开启 USB 调试'
})[live.usbStatus]||'正在读取连接状态';
function liveSteps(){
 const up=!isOff(),wire=state.link==='usb',tunnel=fresh()&&live.usbStatus==='connected';
 const steps=[['数据线',tunnel||fresh()&&['pending-trust','unauthorized','app-missing','tunnel-pending'].includes(live.usbStatus)],['USB 信任',tunnel],['副屏通道',tunnel||up],['手机响应',up]];
 return `<div class="steps">${steps.map(([k,b])=>`<div class="step ${b?'ok':''}"><i>${I(b?'Check':'Minus')}</i><strong>${k}</strong><small>${b?'正常':up?'未使用':'等待'}</small></div>`).join('')}</div>`+hint(!fresh()?'本机助手连接中断，请检查托盘。':wire?'已收到 A96 的 USB 回报。无需开启无线调试或 USB 网络共享。':up?'手机通过已配对的 Wi-Fi 连接。重新插线后优先使用 USB。':usbMsg())+
   (fresh()&&!up?hint(live.sleeping?'电脑已进入低功耗待机，插线后自动恢复。':'电脑采集运行中。可见的实时预览会保持采集。','Activity'):'');
}
function usbLifecycle(){
 const seconds=(key,items,label)=>choice(key,[...new Set([...items,state[key]])].sort((a,b)=>a-b).map(n=>[n,n+' 秒']),label);
 return section('插拔联动',
   setting('Usb','插线自动打开','仅打开已信任、已配对的 A96，每次接入一次。',toggle('deskUsbOpen','插线自动打开'))+
   (state.deskUsbOpen?setting('Smartphone','同时唤醒屏幕','保留手机锁屏，设置了密码时仍需解锁。',toggle('deskUsbWake','同时唤醒屏幕')):'')+
   setting('Cable','拔线自动退出','倒计时后退回上一应用。可在手机上点「继续使用」。',toggle('deskUsbExit','拔线自动退出'))+
   (state.deskUsbExit?field('拔线倒计时',seconds('deskUsbExitSec',[1,3,5,10,15],'拔线倒计时')):''));
}
function sleepSettings(){
 const options=[5,10,15,30,60,120];
 if(!options.includes(state.deskSleepSec))options.push(state.deskSleepSec);
 return section('电脑待机',
   setting('Activity','无连接时暂停采集','手机与实时预览都未使用时，暂停硬件、媒体和游戏采集。保留插线监听，桌宠独立运行。',toggle('deskAutoSleep','无连接时暂停采集'))+
   (state.deskAutoSleep?field('等待时间',choice('deskSleepSec',options.sort((a,b)=>a-b).map(n=>[n,n+' 秒']),'电脑待机等待时间')):''));
}
function connections(){
 const lan=fresh()?live.lan||{}:{},f=reported()||{};
 return `<div class="grid"><div class="column">${section('连接方式',
 `<div class="tiprow">${I('Usb',21)}<div><b>USB 有线优先</b><p>接线后优先使用 USB。无线备用需要单独开启，在同一可信局域网内扫码配对。</p></div></div>
 ${setting('Cable','USB 数据线',live.usbStatus==='connected'?'有线通道已建立':usbMsg(),arrow('connection','连接详情'))}
 ${setting('Wifi','Wi-Fi 备用',lan.restartNeeded?'设置已保存，重启助手后生效':lan.active?'局域网服务正在运行':'局域网服务未开启',toggle('wifi','Wi-Fi 备用'))}
 ${lan.restartNeeded?setting('RefreshCw','重新启动助手','将短暂中断副屏连接',btn('restart','重启助手','','btn pale')):lan.active?setting('Smartphone','配对手机','在手机端扫描一次性配对码',btn('pair','显示配对码','','btn pale')):''}
 ${setting('ShieldCheck','USB 设备管理','核对已信任的设备和新增请求',arrow('classic','高级设置'))}`)}
 ${usbLifecycle()}
 ${section('连接诊断',`<div id="liveSteps">${liveSteps()}</div>`,btn('diagnose','重新检查','RefreshCw','text'))}</div>
 <div class="column"><div class="deviceWrap">${device()}</div>${section('设备参数',facts([['手机型号',escapeHtml(f.model||'等待回报')],['目标设备','OPPO A96 5G'],['显示尺寸','2400 × 1080'],['副屏版本',escapeHtml(f.appVersion||'—')],['显示方向','横屏']]))}
 ${sleepSettings()}
 ${btn('go:main','查看副屏效果','MonitorSmartphone','btn primary')}</div></div>`;
}
function rulesPage(){
 return `<div class="grid"><div class="column">${section('前台应用规则',`<div class="ruleFlow">${flow()}</div>`+
 setting('Gamepad2','游戏自动切页','识别前台游戏窗口，切出或退出游戏后返回原页。',toggle('auto','游戏自动切页'))+
 '<div class="ruleCoverage"><p class="subtle"><strong>Steam 库</strong>　自动识别库内游戏，排除 Wallpaper Engine、平台和辅助程序。</p>'+
 '<p class="subtle"><strong>其他游戏</strong>　请填写实际游戏进程名，替换示例值 ExampleGame。</p></div>'+
 `<div class="proc"><div class="between"><label for="games">自定义进程名</label>${btn('procReset','恢复默认值','','text')}</div><input class="field" id="games" data-key="app" maxlength="256" aria-describedby="gamesHelp" value="${escapeHtml(state.app)}"><p class="subtle" id="gamesHelp">可保留默认值。未识别的游戏可在末尾用 | 追加进程名，省略 .exe。请至少保留一项。</p></div>`+
 `<div class="more">${btn('show:game','预览游戏页','Play','btn pale')}</div>`)}
 ${hint('切页只影响手机副屏，不会启动或关闭游戏。操作手机时，自动切页可能延后。','Lightbulb')}</div>
 <div class="column">${section('触发时间',field('前台持续',slider('wait','前台持续',0,Math.max(state.wait,60),' 秒'))+field('切换倒计时',slider('count','切换倒计时',0,30,' 秒'))+field('返回延迟',slider('delay','返回延迟',0,Math.max(state.delay,120),' 秒'))+`<p class="subtle" id="ruleReturn">${releaseText()}</p>`,btn('ruleReset','重置时间','','text'))}
 ${section('关联页面',setting('Gamepad2','游戏','',arrow('show:game','预览'))+setting('House','主页','',arrow('show:home','预览')))}</div></div>`;
}
function flow(){
 const total=state.wait+state.count;
 return `<div>${I('AppWindow',26)}<b>游戏进入前台</b><small>持续 ${state.wait} 秒</small></div>${I('ArrowRight')}<div>${I('Timer',26)}<b>倒计时 ${state.count} 秒</b><small>${state.count?'可在手机上取消':'跳过倒计时'}</small></div>${I('ArrowRight')}<div>${I('Gamepad2',26)}<b>切到游戏页</b><small>${total?'合计约 '+total+' 秒':'无需等待'}</small></div>`;
}
function releaseText(){
 return `游戏离开前台 ${Math.max(4,state.delay)} 秒后请求返回原页${state.delay<4?'（最短 4 秒）':''}。`;
}
function settingsPage(){
 return `<div class="grid"><div class="column">${section('电脑端偏好',setting('Moon','深色界面','只改变当前浏览器中的控制中心',toggle('shade','深色界面'))+setting('Power','开机自动启动','登录 Windows 后从本项目的启动器运行',state.startup===null?'读取中':toggle('startup','开机自动启动'))+setting('Bell','连接状态通知','在控制中心内提示手机上线与断开',toggle('notify','连接状态通知')))}
 ${section('更多设置',setting('CloudSun','主页天气','选择城市与经纬度',arrow('go:weather','设置'))+setting('Settings','PhoneBox 高级设置','管理快捷键的具体命令与设备信任',arrow('classic','打开'))+setting('CircleHelp','使用说明','了解预览和实际控制的区别',arrow('help','查看')))}</div><div class="column">
 ${section('关于',`<div class="about">${mark}<div><h3>安比助手 · 副屏</h3><p>Anby Hub</p></div></div>`+facts([['电脑版本',escapeHtml(live.version||'2.1.1')],['手机版本',escapeHtml(live.phone?.appVersion||'—')],['底层内核','PhoneBox '+escapeHtml(live.kernelVersion||'0.13.4')]]))}
 ${hint('副屏外观和联动规则需要点按应用。音量、电脑端偏好和切页操作即时生效。','ShieldCheck')}</div></div>`;
}
function size(n){
 if(!Number.isFinite(n))return '—';
 return n>=1073741824?(n/1073741824).toFixed(2)+' GiB':n>=1048576?(n/1048576).toFixed(1)+' MiB':n>=1024?(n/1024).toFixed(1)+' KiB':n+' B';
}
function storagePage(){
 if(!disk)return section('空间占用',hint(disk===false?'未能读取空间占用，请重试':'正在统计程序、备份、缓存和日志…'),btn('storage','重新统计','RefreshCw','text'));
 const rows=[['应用与运行环境',disk.app,'#347c5d'],['版本备份',disk.backup,'#90bd9a'],['可清理缓存',disk.cache,'#e9b270'],['日志和诊断',disk.logs,'#84aece']];
 const total=rows.reduce((n,[,v])=>n+v,0);
 return `<div class="grid"><div class="column">${section('空间占用',`<div class="reading">${size(total)}</div><span class="small muted">所列项目合计 · 不含私人数据和系统临时文件</span><div class="disk">${rows.map(([,v,col])=>`<i style="width:${total?v/total*100:0}%;background:${col}"></i>`).join('')}</div><div class="diskLegend">${rows.map(([n,v,c])=>`<div class="left"><i style="background:${c}"></i><span>${n}</span><b>${size(v)}</b></div>`).join('')}</div>
 ${setting('Trash2','清理受管缓存','保留配置、配对信息、日志和备份',disk.cache?btn('clean','清理缓存','','btn primary'):'<b class="accent">无需清理</b>')}`,btn('storage','重新统计','RefreshCw','text'))}
 ${section('文件位置',setting('Folder','程序和持久数据',String.raw`程序目录及其 Data 子目录`)+setting('HardDrive','日志与临时文件',String.raw`程序目录下的 LocalCache`))}</div>
 <div class="column">${section('自动维护',facts([['受管缓存上限','500 MiB'],['天气数据','24 小时'],['媒体与图片','7 天'],['程序归档日志','7 天'],['USB 归档日志','3 天'],['错误归档日志','30 天']]))}
 ${hint('启动时自动维护缓存。手动清理仅处理允许重新生成的文件，正在使用的文件会跳过。','ShieldCheck')}</div></div>`;
}
function facts(list){return `<div class="facts">${list.map(([a,b])=>`<div class="between"><span>${a}</span><strong>${b}</strong></div>`).join('')}</div>`}
function paletteBlock(){
 return section('副屏配色',`<div class="palList">${Object.entries(palettes).map(([id,[name,a,b,c]])=>`<button class="pal ${state.theme===id?'selected':''}" aria-pressed="${state.theme===id}" data-do="opt:theme:${id}"><span class="swatch" style="background:linear-gradient(118deg,${a} 45%,${b} 46% 72%,${c} 73%)"></span>${name}<span class="grow"></span>${I(state.theme===id?'CircleCheck':'ChevronRight')}</button>`).join('')}</div>`);
}
function artBlock(){
 return section('安比立绘',field('角色大小',slider('art','角色大小',76,101,'%',1))+
 setting('Sparkles','背景星光','',toggle('portrait','背景星光'))+`<p class="subtle">保留原画方向，耳罩和短辫始终在画面左侧。</p>`);
}
function layoutBlock(){
 return section('页面设置',field('默认打开',choice('config',Object.entries(pages).map(([v,[n]])=>[v,n]),'默认打开页面'))+
 setting('ChartLine','主页趋势线','',toggle('enabled','主页趋势线'))+
 setting('Gamepad2','游戏自动切页','',toggle('auto','游戏自动切页'))+
 `<div class="more">${arrow('go:rules','编辑联动规则')}</div>`);
}
function keysPage(){
 return `<div class="grid">${hero()}<div class="column">${section('电脑操作',`<div class="keyList">${state.shortcuts.map((s,i)=>`<button class="key" data-do="edit:${i}" title="绑定动作 · ${i===0?'麦克风静音':commands[state.bindings[i-1]][0]}"><span class="square">${I(i===0?'Mic':commands[state.bindings[i-1]][1])}</span><span>${escapeHtml(s)}</span>${I('PenLine',15)}</button>`).join('')}</div><p class="subtle">点击编辑标签和动作，麦克风位置固定。具体程序路径可在高级设置中修改。</p>`)}</div></div><div class="sub">${section('手机应用',`<div class="twins">${setting('Camera','iVCam','打开手机摄像头应用','<span class="muted sm">手机上操作</span>')}${setting('Music2','手机本地播放器','在手机打开 Musicolet','<span class="muted sm">手机上操作</span>')}</div>`)}</div>`;
}

const textLimits={focusTask:8,nick:4,phrase:15,issCity:16,weatherCity:16};
let rememberedIdle=15;
function intro(icon,title,note){
 return `<div class="compIntro"><span class="compThumb">${icon}</span><div><h3>${title}</h3><p>${note}</p></div></div>`;
}
function cardArt(key){return smallArt(cards[key][2])}
function spectrumStatus(){
 if(!fresh())return '等待电脑端助手连接';
 if(live.anby?.spectrumActive===true)return `<b>${I('Activity',16)}频谱分析中</b><span>正在向配对手机发送频段强度</span>`;
 if(!saved?.spectrumEnabled)return '当前未开启频谱分析';
 if(isOff())return '等待配对手机上线';
 return activeCard()==='spectrum'?'当前未采集，等待电脑播放或手机开始分析':'当前未采集，在手机的音乐中心切到频谱模式后可用';
}
function draftText(k,label,limit,example){
 return `<label class="compInput">${label}<input class="field" type="text" autocomplete="off" data-key="${k}" maxlength="${limit*2}" value="${escapeHtml(state[k])}" aria-label="${label}" placeholder="${example}"></label>`;
}
function responseToggle(){
 return setting('','卡片变化时回应',state.tone==='silent'?'安静模式暂停主动回应':'游戏、时钟和调暗时不打扰',toggle('autoReply','卡片变化时回应'));
}
const noLocation=(key)=>!state[key+'City'].trim()&&state[key+'Lat']===0&&state[key+'Lon']===0;
function startLocation(key){
 // An untouched blank location is stored as ("", 0, 0). Both zeros must be explicit for a named point.
 if(noLocation(key))state[key+'Lat']=state[key+'Lon']=null;
}
function placeProblem(key){
 const name=state[key+'City'].trim(),lat=state[key+'Lat'],lon=state[key+'Lon'];
 if(!name)return noLocation(key)?'':'请填写城市名，或清空位置';
 if(Array.from(name).length>16||/[<>\x00-\x1f\x7f-\x9f]/u.test(name))return '城市名限 16 字，不含尖括号或控制字符';
 if(!Number.isFinite(lat)||Math.abs(lat)>90)return '请输入 −90 到 90 之间的纬度';
 if(!Number.isFinite(lon)||Math.abs(lon)>180)return '请输入 −180 到 180 之间的经度';
 return '';
}
function placeFields(key){
 const fields=[['Lat','纬度',90],['Lon','经度',180]].map(([suffix,label,max])=>{
  const attr=key+suffix;
  return `<label class="compInput">${label}（°）<input class="field" type="number" inputmode="decimal" step="any" min="-${max}" max="${max}" data-key="${attr}" aria-label="${label}" placeholder="−${max} 至 ${max}" value="${!noLocation(key)&&Number.isFinite(state[attr])?state[attr]:''}"></label>`;
 }).join('');
 return `<div class="between issActions">${btn(key+'Preset','示例 · 北京','Pin','btn pale')}${btn(key+'Clear','清空位置','','text')}</div>`+
  draftText(key+'City',key==='weather'?'天气城市':'观测城市',16,'填城市名或使用北京预设')+
  `<div class="issCoords">${fields}</div><p class="issError" role="status">${placeProblem(key)}</p><p class="coordNote">北纬和东经填正数，南纬和西经填负数。</p>`;
}
function issSettings(){
 return placeFields('iss')+
  `<p class="compDescription">国际空间站（ISS）未来 72 小时的过境时间按手机时区显示。观测位置用于本地计算，不影响主页天气。</p>
  <details class="issDetails"><summary>预测条件与有效期</summary>
  <p>过境仰角至少 10°、当地太阳高度不高于 −6°，且空间站有阳光照射时，才标为可能目视。云量和遮挡仍会影响观测。</p>
  <p>电脑按需从 CelesTrak 获取 25544 号轨道数据，缓存 6 小时。轨道历元超过 7 天后需更新。桌面预览不联网查询。</p></details>`;
}
const weatherKey=p=>JSON.stringify([p?.weatherCity?.trim(),p?.weatherLat,p?.weatherLon]);
function serverTime(){
 const now=Date.now();
 return Number.isFinite(live.ts)?live.ts+Math.max(0,now-latest):now;
}
function visibleWeather(){
 const city=state.weatherCity.trim();
 if(!city)return null;
 const key=weatherKey(state);
 if(key!==weatherKey(saved))return {city,unavailable:true};
 if(key!==forecastKey||!forecast)return {city,loading:true};
 if(forecast.unavailable)return forecast;
 const now=serverTime();
 if([forecast.observedAt,forecast.fetchedAt].some(t=>!Number.isFinite(t)||now-t>=7200000||t-now>60000))return {city,unavailable:true};
 return forecast;
}
function weatherDetails(value,report){
 const offset=value.utcOffsetSec;
 const local=Number.isFinite(offset)&&Math.abs(offset)<=50400;
 const observed=new Date(value.observedAt+(local?offset*1000:0)).toISOString().slice(5,16).replace('T',' ');
 const time=(local?'当地':'UTC')+' '+(value.estimatedTime?'约 ':'')+observed;
 const number=(v,unit)=>Number.isFinite(v)?Math.round(v)+unit:'—';
 const solar=s=>typeof s==='string'&&/^([01]\d|2[0-3]):[0-5]\d$/.test(s)?s:'—';
 const sky=report.condition||value.condition||(!report.stale?report.label.split(' ')[0]:'气温');
 const info=[['体感',number(value.feelsLike,'°C')],['湿度',number(value.humidity,'%')],['风速',number(value.windKmh,' km/h')],
  ['日出',solar(value.sunrise)],['日落',solar(value.sunset)]];
 return `<div class="wxPlace">${escapeHtml(value.city)}${report.stale?'<span>缓存</span>':''}</div>
 <div class="wxNow"><strong>${number(value.temperature,'°C')}</strong><b>${escapeHtml(sky)}</b></div>
 <div class="wxValues">${info.map(([name,v])=>`<span>${name}<b>${v}</b></span>`).join('')}</div>
 <p class="wxMeta">${escapeHtml(value.source||'来源暂缺')} · ${time}</p>`;
}
function updateWeatherText(){
 if(route!=='weather'||!$('#weatherInfo'))return;
 const value=visibleWeather(),changed=weatherKey(state)!==weatherKey(saved);
 const busy=weatherRequest?.key===weatherKey(saved),cooldown=forecastKey===weatherKey(saved)?Math.ceil((manualAfter-serverTime())/1000):0;
 const button=$('[data-do=weatherRefresh]');
 button.disabled=!value||changed||busy||cooldown>0||!fresh()||conflict;
 const action=busy?'刷新中':cooldown>0&&!changed?cooldown+' 秒':'刷新';
 if(button.lastElementChild.textContent!==action)button.lastElementChild.textContent=action;
 button.title=conflict?'请先载入最新设置':!fresh()?'请等待本机助手连接':!value||changed?'请先保存天气位置':busy?'正在读取天气':cooldown>0?'手动刷新间隔为 30 秒':'刷新天气';
 let title='尚未设置天气',info='请选择北京预设，或填写城市和经纬度。';
 if(changed){
  title='尚未应用';info=value?'保存后按新位置读取天气。':'保存后主页停止读取天气。';
 }else if(value){
  const report=deskWeather(value,serverTime());
  if(!value.loading&&!value.unavailable&&report.available!==false)return patch('#weatherInfo',weatherDetails(value,report));
  const loading=value.loading&&fresh();
  title=value.city+' · '+(loading?'正在读取':'暂时不可用');
  info=!fresh()?'本机助手未连接，恢复后自动读取。':loading?'等待电脑端助手返回天气。':'未取得有效数据，稍后会重试。';
 }
 patch('#weatherInfo',`<b>${escapeHtml(title)}</b><p>${escapeHtml(info)}</p>`);
}
async function requestWeather(manual=false){
 if(!saved||!fresh()||document.hidden||!$('#panel')||conflict)return;
 if(route!=='weather'&&(state.clock?previewMode()!=='clock':state.tab!=='home'))return;
 const key=weatherKey(saved);
 if(!saved.weatherCity.trim()||key!==weatherKey(state)||weatherRequest?.key===key)return;
 const now=serverTime();
 if(key!==forecastKey){forecastKey=key;forecast=null;weatherNext=manualAfter=0}
 if(now<(manual?manualAfter:weatherNext))return;
 const pending={key};weatherRequest=pending;
 if(manual)manualAfter=now+30000;
 updateWeatherText();
 const current=()=>pending===weatherRequest&&key===weatherKey(saved);
 function schedule(result,retry){
  const now=serverTime(),limit=now+(retry?120000:900000);
  weatherNext=Number.isFinite(result.refreshAfter)?Math.min(limit,Math.max(now+10000,result.refreshAfter)):limit;
  if(Number.isFinite(result.manualAfter))manualAfter=Math.max(manualAfter,Math.min(now+30000,result.manualAfter));
  if(manual&&result.throttled&&route==='weather')flash('刚刚已刷新，请稍后再试');
 }
 try{
  const row=await api('anby/weather'+(manual?'?refresh=1':''));
  if(!current())return;
  if(!row||!Number.isFinite(row.lat)||!Number.isFinite(row.lon)||row.city!==saved.weatherCity.trim()||Math.abs(row.lat-saved.weatherLat)>0.0001||Math.abs(row.lon-saved.weatherLon)>0.0001||
    !Number.isFinite(row.temperature)||!Number.isFinite(row.code)||!Number.isFinite(row.fetchedAt)||!Number.isFinite(row.observedAt))throw Error('天气数据与设置不一致');
  // Only the phone plots the hourly curve. Keep it out of the desktop preview's change check.
  const {hourly,...summary}=row;
  forecast=summary;
  schedule(row,row.stale||visibleWeather()?.unavailable);
 }catch(e){
  if(!current())return;
  forecast=forecast&&Number.isFinite(forecast.temperature)?{...forecast,stale:true}:{city:saved.weatherCity,unavailable:true};
  schedule(e,true);
  if(manual&&!e.throttled&&route==='weather')flash(visibleWeather()?.unavailable?'未取得有效天气，请稍后再试':'刷新失败，暂时显示缓存');
 }finally{
  if(pending===weatherRequest){weatherRequest=null;updateWeatherText();drawPhone()}
 }
}
function weatherPage(){
 return `<div class="grid weatherGrid">${hero()}<section class="panel editor">
 <div class="between weatherHead">${intro(I('CloudSun',26),'主页天气','与手机同步')}
 <button class="btn pale" type="button" data-do="weatherRefresh" aria-label="刷新天气" disabled>${I('RefreshCw',15)}<span>刷新</span></button></div>
 <div id="weatherInfo" role="status"></div><div id="weatherFields">${placeFields('weather')}</div>
 <p class="compDescription">电脑按需向 Open-Meteo 发送所填经纬度，默认与 ECMWF 均不可用时转向 wttr.in。建议使用城市中心坐标。</p>
 <details class="issDetails"><summary>刷新间隔与位置设置</summary>
 <p>天气缓存 15 分钟，读取失败后 2 分钟再试，数据超过 2 小时不再显示。手动刷新间隔为 30 秒。</p>
 <p>天气和空间站过境分别设置。清空天气位置并保存后，停止查询天气。</p></details>
 </section></div>`;
}
function musicSettings(){
 const pending=state.spectrumEnabled!==saved.spectrumEnabled;
 return '<p class="compDescription">默认用简洁模式控制电脑播放。点「频谱」切换模式。手机本地音乐从控制页打开。</p>'+
  setting('','允许分析电脑播放声音','仅供已配对手机显示频谱',toggle('spectrumEnabled','允许分析电脑播放声音'))+
  `<div id="cardLive" role="status">${spectrumStatus()}</div>
  <p class="spectrumDraft">${pending?(state.spectrumEnabled?'应用设置后允许分析':'应用设置后停用分析'):'选择音乐中心或切换模式不会自动授权。'}</p>
  <div class="signalScope">${I('ShieldCheck',21)}<div><b>只发送频段强度</b><p>不使用麦克风，不传原始声音。离开频谱模式或断开手机后停止分析。</p></div></div>
  <p class="compDescription">预览不控制播放，也不会开始分析。总览的主音量会调整电脑系统音量。</p>`;
}
function cardSettings(){
 const key=state.card,[title,note]=cards[key];
 const head=intro(cardArt(key),title,note);
 if(key==='player')return head+musicSettings();
 if(key==='iss')return head+issSettings();
 if(key==='focus')return head+draftText('focusTask','专注任务',8,'最多 8 个字')+
  `<div class="compLabel">单轮时长</div>${seg('focusMin',{15:['15 分钟'],25:['25 分钟'],45:['45 分钟']})}
  <div class="focusNote"><b>${I('Timer',16)}每组 4 轮</b><div class="compLayers"><i></i><i></i><i></i><i></i></div>完成一轮，汉堡叠一层。倒计时和进度保存在手机上。</div>`+responseToggle();
 if(key==='notes')return head+hint('两项都勾选后自动切到「空间站过境」。每天按电脑时间 04:00 重置勾选，主页卡片切回便签。离线时下次连接补一次，不打断游戏或时钟。','ClipboardList')+responseToggle();
 return head;
}
function personality(){
 return intro(I('Sparkles',25),'安比的回应','只显示文字，不朗读、不振动')+
  `<div class="compLabel">回应风格</div>${seg('tone',{daily:['日常'],brief:['简短'],silent:['安静']})}`+
  draftText('nick','怎么称呼你',4,'可留空，最多 4 个字')+
  draftText('phrase','自定义一句话',15,'可留空，最多 15 个字')+
  setting('','点按安比换一句','',toggle('tapReply','点按安比换一句'))+responseToggle()+
  btn('tryReply','试一句回应','Sparkles','btn primary full');
}
function companionEditor(){
 return `<div class="compTabs" role="group" aria-label="编辑内容">${[['cards','卡片设置','SlidersHorizontal'],['character','角色互动','Sparkles']].map(([key,title,icon])=>`<button type="button" aria-pressed="${pane===key}" data-do="pane:${key}">${I(icon,17)}${title}</button>`).join('')}</div>${pane==='character'?personality():cardSettings()}`;
}
function companionPage(){
 return `<div class="grid companionGrid">${hero()}<section class="panel editor" aria-label="陪伴设置">${companionEditor()}</section></div>
 <section class="panel cardShelf sub"><div class="between wrap"><h2>主页默认卡片</h2><span>在手机上可随时换卡。选择默认卡片后，点「应用到手机」同步。</span></div>
 <div class="compChoices">${Object.entries(cards).map(([key,[title,note]])=>`<button class="compChoice c-${key}" data-do="card:${key}" aria-pressed="${state.card===key}"><span class="check">${I('Check',14)}</span><span class="compArt">${cardArt(key)}</span><strong>${title}</strong><small>${note}</small></button>`).join('')}</div></section>`;
}
function updateEditor(){
 const editor=$('.editor');if(!editor)return;
 editor.innerHTML=companionEditor();
 for(const b of $$('.compChoice'))b.setAttribute('aria-pressed',String(b.dataset.do==='card:'+state.card));
 patch('.heroFoot',heroFoot());drawPhone();updateBar();
}
function idleToggle(){
 return `<button type="button" class="toggle" role="switch" data-do="idleControl" aria-label="启用电脑空闲调暗" aria-checked="${state.pcIdleMin>0}"></button>`;
}
function idleState(){
 if(!state.pcIdleMin)return '已关闭自动调暗';
 const sec=live.anby?.idleSec;
 if(!fresh()||!Number.isFinite(sec))return '暂未收到电脑空闲时间';
 return sec<60?'电脑正在使用':'电脑已空闲 '+Math.floor(sec/60)+' 分钟';
}
function screenPage(){
 const times=[[0,'关闭'],...[5,10,15,30,60].map(v=>[v,v+' 分钟'])];
 return `<div class="grid screenGrid">${hero()}<div class="column">
 ${section('时钟模式',`<p class="compDescription">点手机主页的圆形时钟图标，在时钟、秒表和倒计时之间切换。点「退出时钟」或按手机返回键退出。电脑上的计时演示不影响手机。</p>`+
 field('时钟亮度',slider('clockBright','时钟亮度',20,100))+
 btn(state.clock?'leaveClock':'demoClock',state.clock?'退出时钟预览':'预览时钟模式',state.clock?'DoorOpen':'Clock3','btn pale full'))}
 ${section('电脑空闲调暗',field('键鼠空闲',choice('pcIdleMin',times,'键鼠空闲后调暗'))+
 `<div class="idleState" id="idleState">${idleState()}</div><p class="compDescription">仅看电脑键盘和鼠标。空闲达到设定时间后，普通副屏画面调暗约四分之一。电脑恢复操作或断开连接时还原，轻点手机也可唤醒，首次触摸不会触发按钮。</p>`+
 field('像素位移',choice('shift',[[0,'关闭'],[2,'2 px'],[4,'4 px'],[8,'8 px']],'像素位移')),idleToggle())}
 </div></div>`;
}
function pageContents(){
 switch(route){
 case 'connect':return connections();
 case 'layout':return `<div class="grid">${hero()}<div class="column">${layoutBlock()}${section('页面内容',`<h3 class="lineTitle">${I(pages[state.tab][1])}${pages[state.tab][0]}</h3><p class="subtle">${{home:'安比在左侧，时钟和电脑性能在中间，下方卡片可自由切换。',control:'六个电脑按键与两个手机应用入口，底部保留音量条。',game:'电脑预览显示实时帧率和帧时间。请在手机游戏页开始统计，查看平均 FPS、1% Low 和 0.1% Low。'}[state.tab]}</p><div class="more">${arrow(state.tab==='control'?'go:keys':state.tab==='game'?'go:monitor':'go:companion',state.tab==='control'?'编辑快捷键':state.tab==='game'?'查看性能':'设置陪伴卡片')}</div>`)}</div></div>
 <div class="sub">${section('固定页面',`<div class="sceneCards">${Object.entries(pages).map(([k,[n,ic]])=>`<button data-do="show:${k}" class="scene ${state.tab===k?'pick':''}"><span class="square">${I(ic)}</span><div><b>${n}${state.config===k?' · 默认':''}</b><p>${{home:'时钟、性能与卡片',game:'帧率与硬件数据',control:'快捷键与应用入口'}[k]}</p></div>${I('ChevronRight',16)}</button>`).join('')}</div>`)}</div>`;
 case 'theme':return `<div class="grid">${hero()}<div class="column">${paletteBlock()}${artBlock()}</div></div><div class="sub">${section('配色细节',`<div class="themeStrip">${['面板底色','主强调色','辅助色'].map((n,i)=>{const col=palettes[state.theme][i+1];return `<div class="left"><span class="shade" style="background:${col}"></span><div><b>${n}</b><p class="mono">${col.toUpperCase()}</p></div></div>`}).join('')}</div>`,btn('defaultTheme','恢复原主题','RotateCcw','text'))}</div>`;
 case 'keys':return keysPage();
 case 'rules':return rulesPage();
 case 'monitor':return metricFocus();
 case 'screen':return screenPage();
 case 'weather':return weatherPage();
 case 'companion':return companionPage();
 case 'storage':return storagePage();
 case 'settings':return settingsPage();
 default:return overview();
 }
}


let large=false;
function syncBig(){
 const panel=$('.hero'),b=$('[data-do=big]');
 if(!panel)large=false;
 document.documentElement.classList.toggle('lock',large);
 if(!panel)return;
 panel.classList.toggle('big',large);
 b.innerHTML=I(large?'Minimize2':'Maximize2');b.title=large?'退出放大（Esc）':'放大预览';b.setAttribute('aria-label',b.title);
}
function selectTab(id){follow=false;manualCard=null;requestedPage=null;state.tab=id;state.clock=false;render()}
function to(k,clock=false){
 follow=k==='main'&&!clock;manualCard=null;requestedPage=null;
 document.documentElement.classList.remove('navOpen');
 large=false;state.clock=clock||k==='screen';route=k;followView();
 if(k==='screen')demo=newClock();
 if(k==='theme'||k==='companion'||k==='screen'||k==='weather')state.tab='home';
 if(k==='keys')state.tab='control';
 render();window.scrollTo(0,0);
 if(k==='storage')getStorage();if(k==='settings')getStartup();
}
function closeModal(){
 if(!modalId)return;
 if(modalId==='pair')cancelPair();
 modalId=null;$('#overlay').innerHTML='';$('#shell').inert=false;savedFocus?.focus({preventScroll:true});
}
function modal(id,title,content,action='',ok=''){
 savedFocus=document.activeElement;modalId=id;$('#shell').inert=true;
 $('#overlay').innerHTML=`<section class="modal" role="dialog" aria-modal="true" aria-labelledby="dialogtitle"><div class="between"><h2 id="dialogtitle">${title}</h2>${glyph('close','关闭','X','ghost')}</div>${content}<div class="more">${action?btn('close','取消')+btn(action,ok,'','btn primary'):btn('close','知道了','','btn primary')}</div></section>`;
 const input=$('#keyLabel');if(input)input.select();else $('.modal button').focus();
}
function applyKey(){
 const val=$('#keyLabel').value.trim();if(!val){flash('请填写按键名称');$('#keyLabel').focus();return}
 if(editKey)state.bindings[editKey-1]=$('#binding').value;
 state.shortcuts[editKey]=val;state.tab='control';state.clock=false;closeModal();render();flash('已更新草稿，应用后同步到手机');
}
document.addEventListener('keydown',e=>{
 if(e.key==='Escape'){
  if(modalId)closeModal();
  else if(large){large=false;syncBig();$('[data-do=big]')?.focus()}
  else if(state.clock)leaveClock();
  else document.documentElement.classList.remove('navOpen');
 }
 if(e.key==='Enter'&&e.target.id==='keyLabel'&&!e.isComposing)applyKey();
 if(e.key==='Tab'&&modalId){
  const list=$$('.modal button,.modal input,.modal select'),a=list[0],b=list.at(-1);
  if(e.shiftKey&&e.target===a){e.preventDefault();b.focus()}
  if(!e.shiftKey&&e.target===b){e.preventDefault();a.focus()}
 }
});


async function getStorage(){
 try{disk=await api('anby/storage')}catch(e){disk=false;flash(e.message)}
 if(route==='storage')render();
}
async function getStartup(){
 try{state.startup=(await api('anby/startup')).enabled;if(route==='settings')render()}catch(e){flash(e.message)}
}
let pairTask=null;
function cancelPair(){
 if(!pairTask)return;
 clearInterval(pairTask.timer);const id=pairTask.attempt;pairTask=null;
 fetch('/api/pair/cancel?attempt='+encodeURIComponent(id),{method:'POST',keepalive:true}).catch(()=>{});
}
window.addEventListener('pagehide',()=>{if(modalId==='pair')closeModal()});
async function pair(){
 if(pairTask)return;
 const r=await api('pair/start',null);
 if(r?.enabled&&(route!=='connect'||modalId)){
  await api('pair/cancel?attempt='+encodeURIComponent(r.attempt),null);return;
 }
 if(!r?.enabled)return flash('请先开启 Wi-Fi 备用并重启助手');
 const svg='data:image/svg+xml;base64,'+btoa(unescape(encodeURIComponent(r.qr)));
 modal('pair','配对 Wi-Fi 备用',`<p>在同一可信网络中，使用手机助手扫描下方配对码。配对码仅限本人使用。</p><img class="qr" alt="本次配对码" src="${svg}"><p>核对码　${escapeHtml(r.check)}　<span id="remaining"></span></p>`);
 pairTask={attempt:r.attempt};
 const task=pairTask;
 task.timer=setInterval(async()=>{
  const s=$('#remaining');if(!s||pairTask!==task)return;
  const left=Math.ceil((r.expiresAt-Date.now())/1000);
  if(left<=0){closeModal();flash('配对码已失效');return}
  s.textContent=left+' 秒后过期';
  try{const v=await api('pair/status');if(v.claims>r.claims&&pairTask===task){closeModal();flash('已配对')}}catch{}
 },1100);
}
function details(){
 const f=reported()||{},l=fresh()?live.lan||{}:{};
 modal('device','设备和同步状态',facts([['手机型号',deviceLabel()],['通信状态',status()],['手机版本',escapeHtml(f.appVersion||'—')],['上次回报',timeStr(f.lastSeen)],['当前页面',f.clock?clockModes[clockModeOf(f)]:escapeHtml(pages[activePage()]?.[0]||'—')],['当前卡片',!f.clock&&activeCard()?cardTitle(activeCard()):'—'],['电量',batteryText()],['同步状态',syncState()],['Wi-Fi 服务',l.active?'已开启':'已关闭']])+hint(l.restartNeeded?'网络设置变更需重启助手后生效。':'USB 通道与手机当前页面分别检测。手机端未上报时，页面和卡片显示横线。','ShieldCheck'));
}
async function click(e){
 if(e.target.id==='overlay'){closeModal();return}
 const b=e.target.closest('[data-do]');if(!b)return;
 const [act,k,v]=b.dataset.do.split(':');
 switch(act){
 case 'go':return to(k);
 case 'nav':document.documentElement.classList.toggle('navOpen');return;
 case 'mode':state.shade=!state.shade;pref('shade',state.shade);break;
 case 'close':return closeModal();
 case 'toggle':
  if(k==='mute')return changeVolume('mute');
  if(k==='startup'){
   b.disabled=true;
   try{const r=await api('anby/startup',{enabled:!state.startup},'startup');state.startup=r.enabled;flash(r.enabled?'已开启登录自启动':'已关闭登录自启动')}
   finally{b.disabled=false}
  }else if(k==='wifi'&&!state.wifi)return modal('wifi','开启 Wi-Fi 备用','<p>应用并重启助手后，会在局域网开启配对服务。请只在可信网络中启用。日常继续优先使用 USB，无需无线 ADB。</p>','enableWifi','加入草稿');
  else {
   state[k]=!state[k];if(k==='notify')pref(k,state[k]);
   if(k==='spectrumEnabled'){updateEditor();$('.editor [data-do="toggle:spectrumEnabled"]')?.focus({preventScroll:true});return}
   if(route==='companion'&&(k==='tapReply'||k==='autoReply')){
    b.setAttribute('aria-checked',String(state[k]));drawPhone();updateBar();return;
   }
  }
  break;
 case 'enableWifi':closeModal();state.wifi=true;break;
 case 'save':return save();
 case 'undo':return askReload();
 case 'reload':{
  const cfg=await api('anby/config');accept(cfg);closeModal();flash('已载入当前设置');break;
 }
 case 'idleControl':
  if(state.pcIdleMin){rememberedIdle=state.pcIdleMin;state.pcIdleMin=0}else state.pcIdleMin=rememberedIdle;
  break;
 case 'weatherRefresh':return requestWeather(true);
 case 'issPreset':case 'issClear':case 'weatherPreset':case 'weatherClear':{
  const prefix=act.startsWith('iss')?'iss':'weather',preset=act.endsWith('Preset');
  for(const suffix of ['City','Lat','Lon'])state[prefix+suffix]=preset?sampleCity['iss'+suffix]:extension[prefix+suffix];
  if(prefix==='iss')updateEditor();
  else{$('#weatherFields').innerHTML=placeFields('weather');updateBar();updateWeatherText();drawPhone();void requestWeather()}
  $('[data-key="'+prefix+'City"]')?.focus({preventScroll:true});return;
 }
 case 'pane':pane=k;updateEditor();return;
 case 'card':{
  if(!Object.hasOwn(cards,k))return;
  const previousCard=state.card;state.card=k;pane='cards';
  if(state.tab!=='home'||state.clock||(previewCard&&previewCard!==k&&k===previousCard)){state.tab='home';state.clock=false;render()}
  else updateEditor();
  if(e.detail===0)document.querySelector('[data-do="card:'+k+'"]')?.focus({preventScroll:true});
  return;
 }
 case 'tryReply':
  if(state.tab!=='home'||state.clock){state.tab='home';state.clock=false;render()}
  companion?.previewReply?.();return;
 case 'opt':
  if(k==='tab')return selectTab(v);
  state[k]=k==='focusMin'?Number(v):v;state.clock=false;
  if(k==='theme')state.tab='home';
  if(route==='companion'&&state.tab==='home'&&desk){updateEditor();if(e.detail===0)document.querySelector('[data-do="'+b.dataset.do+'"]')?.focus({preventScroll:true});return}
  break;
 case 'show':if(route!=='layout'){route='main';window.scrollTo(0,0)}return selectTab(k);
 case 'metric':state.chart=k;return to('monitor');
 case 'goto':
  if(isOff())return flash('手机已离线');
  {
   const tab=state.tab;
   await api('goto/a35-'+tab+'?countdown=0',null);
   if(route==='main'&&state.tab===tab){
    requestedPage={tab,by:Date.now()+9000};follow=false;patch('.heroFoot',heroFoot());
   }
   flash('已发送切页请求，等待手机确认');return;
  }
 case 'diagnose':await refresh();return flash(isOff()?usbMsg():status());
 case 'defaultTheme':Object.assign(state,{theme:'jade',art:100,portrait:true,tab:'home',clock:false});break;
 case 'ruleReset':Object.assign(state,{wait:5,count:3,delay:20});break;
 case 'procReset':state.app='ExampleGame';break;
 case 'leaveClock':return leaveClock();
 case 'resumeFollow':return to('main');
 case 'clockDemo':return clockDemo();
 case 'demoClock':state.clock=true;break;
 case 'big':large=!large;syncBig();return;
 case 'sync':case 'connection':if(conflict)return askReload();return details();
 case 'help':return modal('help','安比助手 · 副屏 · 操作说明','<p>总览平时跟随手机。点主页、游戏、控制可以在电脑上预览，再点「切到手机」切换实机。画面由相同组件重绘，具体亮度和部分手机数据以实机为准。</p><p>主题、卡片、时钟、按键与连接方式可先编辑，再应用到手机。手机不在线时可保存，下次连接后同步。</p>'+hint('右侧电脑音量、启动开关和缓存清理作用于本机。高级设置保留原版 PhoneBox 入口。','ShieldCheck'));
 case 'classic':window.open('/classic','_blank','noopener,noreferrer');return;
 case 'edit':{
  editKey=Number(k);
  const options=Object.entries(commands).map(([id,[label]])=>`<option value="${id}" ${state.bindings[editKey-1]===id?'selected':''}>${label}</option>`).join('');
  return modal('edit','编辑按键',`<p>按键 ${editKey+1} · 显示名称（最多 7 字）</p><input class="field" id="keyLabel" aria-label="按键名称" maxlength="7" value="${escapeHtml(state.shortcuts[editKey])}">${editKey?field('绑定动作',`<select id="binding" aria-label="绑定动作">${options}</select>`):hint('麦克风开关固定在第一个位置，状态由手机读取。')}`+hint('只能绑定现有动作。要更改文件或程序路径，请在系统设置中进入高级设置。'),'applyKey','更新草稿');
 }
 case 'applyKey':return applyKey();
 case 'storage':return getStorage();
 case 'clean':return modal('clean','清理缓存',`<p>最多可释放 ${size(disk.cache)}。清理后无法撤销，配对记录、设置、当前日志和程序备份均会保留。</p>`+hint('仅删除指定目录中的可重建缓存，跳过正在使用的文件。','ShieldCheck'),'confirmClean','清理');
 case 'confirmClean':{
  closeModal();const r=await api('anby/clean',null,'clean');flash('已释放 '+size(r.bytes)+'，跳过 '+(r.skipped||0)+' 个文件');return getStorage();
 }
 case 'pair':return pair();
 case 'restart':if(dirty())return flash('请先应用或放弃草稿');return modal('restart','重启电脑端助手','<p>将短暂中断连接，助手恢复后自动重新连接。不会重启手机或电脑。</p>','confirmRestart','重启助手');
 case 'confirmRestart':closeModal();await api('restart',null);flash('正在重新连接助手…');return;
 default:return;
 }
 render();
 const target=$$('[data-do]').find(x=>x.dataset.do===b.dataset.do);if(e.detail===0)target?.focus({preventScroll:true});
}
document.addEventListener('click',e=>{click(e).catch(e=>flash(e.message))});
document.addEventListener('input',e=>{
 const el=e.target,k=el.dataset.key;if(!k)return;
 if(k==='app'){state.app=el.value;updateBar();return}
 const place=/^(iss|weather)(Lat|Lon|City)$/.exec(k)?.[1];
 if(place||Object.hasOwn(textLimits,k)){
  if(place)startLocation(place);
  if(el.type==='number')state[k]=Number.isFinite(el.valueAsNumber)?el.valueAsNumber:null;
  else{
   if(!e.isComposing&&Array.from(el.value).length>textLimits[k])el.value=Array.from(el.value).slice(0,textLimits[k]).join('');
   state[k]=el.value;
  }
  if(place){
   if(!state[place+'City'].trim()&&state[place+'Lat']===null&&state[place+'Lon']===null)state[place+'Lat']=state[place+'Lon']=0;
   patch('.issError',placeProblem(place));if(place==='weather')updateWeatherText();
  }
  updateBar();cancelAnimationFrame(focusFrame);focusFrame=requestAnimationFrame(()=>drawPhone());
  return;
 }
 if(el.type!=='range')return;
 state[k]=Number(el.value);el.style.setProperty('--p',100*(state[k]-el.min)/(el.max-el.min)+'%');
 el.nextElementSibling.textContent=state[k]+(['wait','count','delay'].includes(k)?' 秒':'%');
 if(k==='volume'){changing=true;syncVol();return}
 if(k==='art')drawPhone();
 if(k==='clockBright')drawPhone();
 if(k==='wait'||k==='count')$('.ruleFlow').innerHTML=flow();
 if(k==='delay')patch('#ruleReturn',releaseText());
 updateBar();
});
document.addEventListener('change',e=>{
 const el=e.target,k=el.dataset.key;
 if(el.id==='binding'){
  const label=$('#keyLabel'),old=el.dataset.previous||state.bindings[editKey-1];
  if(!label.value.trim()||label.value===commands[old]?.[0])label.value=commands[el.value][0];
  el.dataset.previous=el.value;return;
 }
 if(!k)return;
 if(k==='volume'){changing=false;changeVolume(Number(el.value));return}
 if(el.tagName==='SELECT'){state[k]=['shift','pcIdleMin','deskUsbExitSec','deskSleepSec'].includes(k)?Number(el.value):el.value;if(k==='pcIdleMin'&&state[k])rememberedIdle=state[k];if(k==='config'){state.tab=state.config;state.clock=false}render()}
});
window.addEventListener('beforeunload',e=>{if(dirty()){e.preventDefault();e.returnValue=''}});

async function refresh(){
 if(polling||saving||!saved)return;polling=true;
 const epoch=configEpoch,started=Date.now(),before=state.link,lastLan=live.lan,oldUsb=live.usbStatus,priorPhone=reported();
 try{
  const data=await api('anby/summary');
  if(!data||saving||started<requestAt||epoch!==configEpoch)return;
  const wasClosed=!latest||!fresh();
  normalizeFrames(data);
  if((changing||volFlight||started<=audioAt)&&live.audio)data.audio=live.audio;
  live=data;latest=Date.now();failures=0;record(data);
  state.link=!data.online?'off':data.via==='USB'?'usb':data.via==='Wi-Fi'?'wifi':'off';
  if(!changing&&!volFlight&&started>audioAt){state.volume=audioReady()?Math.round(live.audio.volume):0;state.mute=!!live.audio?.muted}
  let redraw=wasClosed&&(route==='connect'||route==='settings');
  if(data.revision!==saved.revision){
   if(dirty()||modalId||saving)conflict=true;
   else{
    const freshConfig=await api('anby/config');
    if(epoch!==configEpoch)return;
    if(!dirty()&&!saving&&!modalId){accept(freshConfig);redraw=true}else conflict=true;
   }
  }else if(!dirty())conflict=false;
  if(followView())redraw=true;
  if(before!==state.link){
   if(!wasClosed&&state.notify)flash(status());
   if(route==='connect')redraw=true;
  }
  if(route==='connect'&&(wasClosed||oldUsb!==data.usbStatus||priorPhone?.model!==reported()?.model||priorPhone?.appVersion!==reported()?.appVersion||JSON.stringify(data.lan)!==JSON.stringify(lastLan)))redraw=true;
  if(redraw)render();else refreshView();
 }catch(e){
  if(!fresh()){state.link='off';resetSamples();if(followView()||route==='connect')render();else refreshView()}
  if(++failures===2)flash('读取本机状态失败，正在重试');
  if(!(e instanceof TypeError)&&e.name!=='TimeoutError')console.warn(e.message);
 }finally{polling=false}
}
async function boot(){
 try{
  const [style,cfg]=await Promise.all([fetch('/panel/a35.css').then(r=>{if(!r.ok)throw Error('无法载入手机样式');return r.text()}),api('anby/config')]);
  phoneStyle=style;accept(cfg);state.tab=state.config;render();await refresh();
  const schedule=()=>{
   clearTimeout(pollTimer);
   if(document.hidden)return;
   const delay=failures?Math.min(4600,1300*failures):route==='monitor'?1200:route==='main'?1700:route==='companion'&&state.card==='player'?1800:3400;
   pollTimer=setTimeout(async()=>{if(!document.hidden)await refresh();schedule()},delay);
  };
  schedule();
  document.addEventListener('visibilitychange',async()=>{clearTimeout(pollTimer);runClock();if(!document.hidden)await refresh();tickPreview();schedule()});
 }catch(e){$('#shell').innerHTML=`<main class="loading">${mark}<h2>尚未连接控制中心</h2><p>${escapeHtml(e.message)}</p><a href="/">重新连接</a>　<a href="/classic">打开高级设置</a></main>`;console.error(e)}
}
boot();
