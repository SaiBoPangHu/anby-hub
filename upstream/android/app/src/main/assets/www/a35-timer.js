
/* Local elapsed time never depends on the PC's clock correction or on
 * receiving one tick per second. Persist only transitions, not the ticks. */
const timerLimit=359999000;
const timerPad=v=>String(v).padStart(2,'0');
function timerDigits(ms,down=false){
  const t=(down?Math.ceil:Math.floor)(ms/1000);
  return [Math.floor(t/3600),Math.floor(t/60)%60,t%60].map(timerPad).join(':');
}
export function deskTimers(saved,now=Date.now){
  const totalOk=n=>Number.isInteger(n)&&n>=1000&&n<=timerLimit&&n%1000===0;
  const total=totalOk(saved?.countdown?.total)?saved.countdown.total:300000;
  function record(kind){
    const limit=kind==='countdown'?total:timerLimit;
    const value=saved?.[kind];
    if(value&&Number.isInteger(value.elapsed)&&value.elapsed>=0&&value.elapsed<=limit&&
        ['paused','running','done'].includes(value.state)&&Number.isSafeInteger(value.anchor)&&value.anchor>=0)
      return {state:value.state,elapsed:value.elapsed,anchor:value.anchor,limit};
    return {state:'idle',elapsed:0,anchor:0,limit};
  }
  const entries={stopwatch:record('stopwatch'),countdown:record('countdown')};
  let mode=['stopwatch','countdown'].includes(saved?.mode)?saved.mode:'clock';
  const elapsed=(r,at)=>Math.min(r.limit,r.elapsed+(r.state==='running'?Math.max(0,at-r.anchor):0));
  function read(kind=mode,at=now()){
    if(kind==='clock')return null;
    const r=entries[kind],value=elapsed(r,at),down=kind==='countdown';
    return {clockMode:kind,timerState:r.state,timerMs:down?r.limit-value:value,timerTotal:down?r.limit:0};
  }
  function advance(){
    const at=now(),finished=[];
    for(const k of ['stopwatch','countdown']){
      const r=entries[k];
      if(r.state==='running'&&elapsed(r,at)>=r.limit){
        r.elapsed=r.limit;r.state='done';r.anchor=0;finished.push(k);
      }
    }
    return finished;
  }
  function apply(action,value){
    if(action==='mode'){
      if(!['clock','stopwatch','countdown'].includes(value)||mode===value)return false;
      mode=value;return true;
    }
    const r=entries[mode],at=now();
    if(!r)return false;
    if(action==='set'){
      if(mode!=='countdown'||r.state!=='idle'||!totalOk(value))return false;
      r.limit=value;
    }else if(action==='toggle'){
      if(r.state==='running'){
        r.elapsed=elapsed(r,at);r.anchor=0;r.state=r.elapsed===r.limit?'done':'paused';
      }else{
        if(r.state==='done')r.elapsed=0;
        r.state='running';r.anchor=at;
      }
    }else if(action==='reset'&&r.state!=='running'){
      r.state='idle';r.elapsed=0;r.anchor=0;
    }else return false;
    return true;
  }
  return {
    read,advance,apply,get mode(){return mode;},
    persist:()=>({mode,stopwatch:{...entries.stopwatch},countdown:{...entries.countdown,total:entries.countdown.limit}})
  };
}

const timerSymbols={
  clock:'<circle cx="12" cy="12" r="9.5"/><path d="M12 6.5V12l4 2.4"/>',
  stopwatch:'<circle cx="12" cy="14" r="8"/><path d="M9 2h6m-3 0v4m5 2 2.5-2.5M12 14l3-4"/>',
  countdown:'<path d="M5 3h14M5 21h14M7 3v3c0 3.2 3.7 5.2 5 6 1.3-.8 5-2.8 5-6V3M7 21v-3c0-3.2 3.7-5.2 5-6 1.3.8 5 2.8 5 6v3M9.5 18h5"/>',
  start:'<path d="m7 4 12 8-12 8Z" fill="currentColor"/>',
  pause:'<path stroke-width="4" d="M8 5v14M16 5v14"/>',
  reset:'<path d="M4 10a8.4 8.4 0 1 1 1 7M4 4v6h6"/>',
  edit:'<path d="m4 16 12-12a2.83 2.83 0 0 1 4 4L8 20l-5 1zM14 6l4 4"/>'
};
const timerIcon=name=>`<svg width="19" height="19" aria-hidden="true" viewBox="0 0 24 24" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" fill="none">${timerSymbols[name]}</svg>`;
const timerTabs=[['clock','时钟'],['stopwatch','秒表'],['countdown','倒计时']];
const timerTag=(name,label)=>`<button type="button" data-timer="${name}">${label}</button>`;
export function mountDeskTimer(root,options={}){
  const {load,save,notify,report,wall=()=>new Date()}=options;
  const model=deskTimers(load?.());
  const tabs=document.createElement('div'),panel=document.createElement('div');
  tabs.id='deskTimerTabs';panel.id='deskTimerPanel';
  tabs.hidden=panel.hidden=true;
  tabs.setAttribute('role','group');tabs.setAttribute('aria-label','时钟模式');
  tabs.innerHTML=timerTabs.map(([k,label])=>timerTag(k,timerIcon(k)+label)).join('');
  const custom=['时','分','秒'].map((unit,i)=>`<div class="dt-cell">
    <button type="button" data-step="${i}" data-delta="1" aria-label="增加${unit}">＋</button>
    <span><b>00</b>${unit}</span>
    <button type="button" data-step="${i}" data-delta="-1" aria-label="减少${unit}">−</button></div>`).join('');
  panel.innerHTML=`<div class="dt-view">
    <div class="dt-digits" role="timer"></div>
    <div class="dt-middle">
      <div class="dt-presets">${[1,5,10,25].map(n=>timerTag('set-'+n,n+' 分钟')).join('')}${timerTag('edit',timerIcon('edit')+'自定义')}</div>
      <div class="dt-meta"><span class="dt-state"></span><span class="dt-now"></span></div>
      <div class="dt-line" hidden><i></i></div>
    </div>
    <div class="dt-actions">${timerTag('reset',timerIcon('reset')+'复位')}${timerTag('toggle','开始')}</div>
  </div>
  <div class="dt-edit" hidden><div class="dt-dials">${custom}</div>
    <div class="dt-actions">${timerTag('cancel','取消')}${timerTag('clear','清零')}${timerTag('confirm','确定')}</div>
  </div>`;
  root.prepend(tabs);
  root.querySelector('#deskClockControl').before(panel);
  const find=s=>panel.querySelector(s),toggle=find('[data-timer="toggle"]');
  const write=(el,text)=>{if(el.textContent!==text)el.textContent=text;};
  let active=false,editor=null,version=0,held=0,holdButton=null,ignoreClick=null;
  const tabButtons=Array.from(tabs.querySelectorAll('button'));
  const cells=Array.from(panel.querySelectorAll('.dt-cell b'));
  const presetButtons=Array.from(panel.querySelectorAll('[data-timer^=set-]'));
  function refreshBadges(){
    let badge='';
    for(const b of tabButtons){
      const key=b.dataset.timer;
      b.setAttribute('aria-pressed',String(model.mode===key));
      const status=model.read(key)?.timerState;
      b.dataset.badge=status||'';
      if(key==='countdown'&&(status!=='done'||model.mode===key))b.lastChild.textContent='倒计时';
      if(status==='done'||(status==='running'&&badge!=='done'))badge=status;
    }
    root.ownerDocument.body.dataset.deskTimer=badge;
  }
  let digitDue=0,pausedApp=false;
  // Start can fall between wall-clock ticks. Use the timer's own second
  // boundary only while its digits are visible.
  function paintTime(){
    digitDue=0;
    if(!active||editor||pausedApp||model.mode==='clock')return;
    const {timerState:state,timerMs:ms,timerTotal:total}=model.read();
    const down=model.mode==='countdown',running=state==='running';
    write(find('.dt-digits'),timerDigits(ms,down));
    if(down&&total&&state!=='idle')find('.dt-line i').style.transform='scaleX('+ms/total+')';
    if(running&&(!down||ms>1000)){
      const next=down?(ms%1000||1000):1000-ms%1000;
      digitDue=setTimeout(paintTime,next+2);
    }
  }
  function view(){
    if(!active||editor||pausedApp||model.mode==='clock')return;
    if(!digitDue)paintTime();
    const d=wall();
    write(find('.dt-now'),'现在 '+[d.getHours(),d.getMinutes(),d.getSeconds()].map(timerPad).join(':'));
  }
  function draw(){
    clearTimeout(digitDue);digitDue=0;
    refreshBadges();
    const mode=model.mode,visible=active&&mode!=='clock';
    tabs.hidden=!active;panel.hidden=!visible;
    if(active)root.dataset.timerMode=mode;else delete root.dataset.timerMode;
    if(!visible)return;
    find('.dt-view').hidden=!!editor;find('.dt-edit').hidden=!editor;
    if(editor){drawEditor();return;}
    const {timerState:s,timerTotal:total}=model.read();
    const running=s==='running',done=s==='done',down=mode==='countdown',presets=down&&s==='idle';
    panel.dataset.state=s;
    find('.dt-presets').hidden=!presets;
    find('.dt-meta').hidden=presets;
    find('.dt-line').hidden=!down||presets;
    for(const b of presetButtons)b.setAttribute('aria-pressed',String(Number(b.dataset.timer.slice(4))*60000===total));
    const customButton=find('[data-timer=edit]');
    customButton.setAttribute('aria-pressed',String(![1,5,10,25].includes(total/60000)));
    write(find('.dt-state'),done?(down?'倒计时结束':'已到上限'):running?(down?'倒计时中':'正在计时'):s==='paused'?'已暂停':'准备计时');
    find('[data-timer=reset]').disabled=running||s==='idle';
    toggle.innerHTML=timerIcon(running?'pause':'start')+(running?'暂停':done?'再来一次':s==='paused'?'继续':'开始');
    view();
  }
  // One deadline avoids waiting for the next wall-clock tick at zero.
  let deadline;
  function scheduleFinish(){
    clearTimeout(deadline);
    const down=model.read('countdown');
    if(!pausedApp&&down.timerState==='running')deadline=setTimeout(()=>{
      tick();
      if(model.read('countdown').timerState==='running')scheduleFinish();
    },down.timerMs);
  }
  scheduleFinish();
  function suspend(){
    pausedApp=true;endRepeat();
    clearTimeout(digitDue);digitDue=0;clearTimeout(deadline);
  }
  function resume(){
    pausedApp=false;tick();scheduleFinish();
  }
  function persist(){
    scheduleFinish();
    save?.(model.persist());
    version++;draw();
    if(active)report?.();
  }
  let reminder;
  function tick(){
    if(pausedApp)return;
    const done=model.advance();
    if(done.length){
      persist();
      if(done.includes('countdown')){
        if(active&&model.mode!=='countdown'){
          const tab=tabs.querySelector('[data-timer=countdown]');
          tab.lastChild.textContent='时间到';
          clearTimeout(reminder);
          reminder=setTimeout(()=>{tab.lastChild.textContent='倒计时';},4000);
        }
        notify?.('倒计时结束');
      }
    }else view();
  }
  function drawEditor(){
    cells.forEach((el,i)=>write(el,timerPad(editor[i])));
    find('[data-timer=confirm]').disabled=!editor.some(Boolean);
  }
  function endRepeat(){
    clearTimeout(held);held=0;holdButton=null;
  }
  function step(b){
    if(!editor)return;
    const i=Number(b.dataset.step),mod=i?60:100;
    editor[i]=(editor[i]+Number(b.dataset.delta)+mod)%mod;drawEditor();
  }
  panel.addEventListener('pointerdown',e=>{
    const b=e.target.closest('[data-step]');
    ignoreClick=null;
    if(!b||!editor||!e.isPrimary)return;
    endRepeat();holdButton=b;
    b.setPointerCapture?.(e.pointerId);
    held=setTimeout(function repeat(){
      if(b!==holdButton||!editor)return;
      ignoreClick=b;step(b);held=setTimeout(repeat,110);
    },430);
  });
  for(const event of ['pointerup','pointercancel','lostpointercapture'])panel.addEventListener(event,endRepeat);
  panel.addEventListener('contextmenu',e=>{if(e.target.closest('[data-step]'))e.preventDefault();});
  function act(e){
    const b=e.target.closest('button');
    if(!active||!b||b.disabled)return;
    if(b.hasAttribute('data-step')){
      if(b!==ignoreClick||e.detail===0)step(b);ignoreClick=null;return;
    }
    const key=b.dataset.timer;
    if(!key)return;
    if(model.advance().length){persist();notify?.('计时结束');return;}
    if(tabs.contains(b)){
      endRepeat();editor=null;
      if(model.apply('mode',key))persist();else draw();
    }else if(key==='edit'){
      editor=timerDigits(model.read().timerTotal).split(':').map(Number);draw();
    }else if(key==='cancel'){cancel();}
    else if(key==='clear'){editor=[0,0,0];drawEditor();}
    else if(key==='confirm'&&editor){
      const [h,m,s]=editor;
      if(model.apply('set',((h*60+m)*60+s)*1000)){editor=null;persist();}
    }else if(key.startsWith('set-')){
      if(model.apply('set',Number(key.slice(4))*60000))persist();
    }else if(model.apply(key))persist();
  }
  function cancel(){
    if(!editor)return false;
    endRepeat();editor=null;draw();return true;
  }
  tabs.addEventListener('click',act);panel.addEventListener('click',act);
  function show(on){
    endRepeat();editor=null;active=on;
    if(!on&&model.read('stopwatch').timerState==='idle'&&model.read('countdown').timerState==='idle'&&model.mode!=='clock'){
      model.apply('mode','clock');persist();
    }else draw();
    if(on)tick();
  }
  return {show,tick,cancel,suspend,resume,get version(){return version;},report:()=>active?model.read():null};
}
