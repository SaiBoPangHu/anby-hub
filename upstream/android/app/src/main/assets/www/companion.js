import {mountLive} from './companion-live.js';
import {smallArt,burgerIcon} from './companion-art.js';

// Keep legacy Office / experiment handlers dormant. Only these cards may be
// restored, selected from the picker or announced in a new phone heartbeat.
const names = {focus:'汉堡专注钟',notes:'六分街便签',player:'音乐中心',iss:'空间站过境'};
const key='anby.phone.v1';
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const clean=(v,len)=>Array.from(String(v??'').trim()).slice(0,len).join('');
const available=v=>typeof v==='string'&&Object.prototype.hasOwnProperty.call(names,v);
const cardId=(v,fallback='focus')=>v==='spectrum'?'player':available(v)?v:fallback;
const duration=v=>[15,25,45].includes(v)?v:25;
const pad=v=>String(v).padStart(2,'0');
const left=v=>pad(Math.floor(v/60))+':'+pad(v%60);
const hm=d=>pad(d.getHours())+':'+pad(d.getMinutes());
// One integer per PC-local 04:00..03:59 day. utcOffset is minutes east of UTC,
// including the computer's current DST. Never substitute the handset's time.
const DAY=86400000,firstStamp=Date.UTC(2000,0,1),lastStamp=Date.UTC(2100,0,1);
const validCycle=n=>Number.isInteger(n)&&n>=firstStamp/DAY-1&&n<=lastStamp/DAY;
export function notesCycle(frame){
  const ts=frame?.ts,offset=frame?.utcOffset;
  if(!Number.isSafeInteger(ts)||ts<firstStamp||ts>=lastStamp||
     !Number.isInteger(offset)||Math.abs(offset)>14*60)return null;
  return Math.floor((ts+(offset-240)*60000)/DAY);
}
function legacyCycle(value){
  // Versions up to 1.5.3 stored a local calendar date with a zero-based month.
  if(typeof value!=='string'||!/^\d{4}-\d{1,2}-\d{1,2}$/.test(value))return null;
  const [y,m,d]=value.split('-').map(Number),utc=Date.UTC(y,m,d),date=new Date(utc);
  return date.getUTCFullYear()===y&&date.getUTCMonth()===m&&date.getUTCDate()===d?utc/DAY:null;
}
const button=(op,label,cls='',extra='')=>`<button type="button" data-ab="${op}" class="${cls}" ${extra}>${label}</button>`;
const art={focus:0,notes:1,player:2,lab:3,office:4,iss:5};
const toggleSvg=paused=>`<svg width="24" height="24" viewBox="0 0 24 24" aria-hidden="true" fill="currentColor">${paused?'<path d="M6 3L21 12 6 21Z"/>':'<path d="M5 4h5v16H5zm9 0h5v16h-5z"/>'}</svg>`;
const officeKeys={
  word:[['prevComment','上一批注'],['addComment','新建批注'],['nextComment','下一批注']],
  ppt:[['prevSlide','上一页'],['blackSlide','黑屏'],['nextSlide','下一页']]
};

// The phone owns the current card, countdown and notes. A PC preview is ephemeral
// and never reads or writes phone storage, sends a shortcut, or starts a poll.
export function mountCompanion(box,{preview=false,notify=()=>{},office,send,fetchOrbit,mediaAction,createWeather,canSee=()=>true,onCard=()=>{}}={}){
  const find=s=>box.querySelector(s);
  const center=find('.a-center'), portrait=find('.a-portrait'), player=find('.a-player');
  if(!center||!portrait||!player)return null;
  const add=(parent,cls,tag='div')=>{
    const el=document.createElement(tag);el.className=cls;parent.append(el);return el;
  };
  const talk=add(portrait,'ab-reply','button'), pick=add(portrait,'ab-picker','button');
  talk.type=pick.type='button';talk.dataset.ab='reply';pick.dataset.ab='picker';
  talk.setAttribute('aria-label','查看安比回应');
  const quote=add(talk,'ab-quote','span');quote.hidden=true;
  pick.innerHTML='<svg viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><rect x="2" y="2" width="7" height="7" rx="2"/><rect x="12" y="2" width="6" height="7" rx="2"/><rect x="2" y="12" width="7" height="6" rx="2"/><rect x="12" y="12" width="6" height="6" rx="2"/></svg>卡片';
  const slot=add(center,'ab-slot'),sheet=add(center,'ab-sheet');
  sheet.hidden=true;sheet.setAttribute('role','dialog');
  let saved={},storageError=false;
  if(!preview)try{saved=JSON.parse(localStorage.getItem(key)||'{}')||{};}catch{storageError=true;}
  const state={
    selected:cardId(saved.selected,cardId(saved.pref?.card)),pref:{...saved.pref},
    min:duration(saved.min),task:clean(saved.task,8)||'专注时光',
    until:Number(saved.until)||0,remain:Math.min(2700,Math.max(0,Number(saved.remain)||0)),
    rounds:[0,1,2,3,4].includes(saved.rounds)?saved.rounds:0,
    notes:[clean(saved.notes?.[0],6)||'刮刮卡',clean(saved.notes?.[1],6)||'录像店营业'],
    checks:[!!saved.checks?.[0],!!saved.checks?.[1]],
    notesCycle:validCycle(saved.notesCycle)?saved.notesCycle:null
  };
  if(state.notesCycle===null&&saved.date)state.date=saved.date;
  // The saved card is always "player". A spectrum lease is an explicit,
  // session-local choice; restoring a card must never start PC audio analysis.
  // Normalize the old *default* separately, so reconnecting cannot overwrite
  // a valid manual selection (including the daily notes or completed ISS card).
  if(state.pref.card!==undefined)state.pref.card=cardId(state.pref.card);
  const oldMode=saved.selected!==state.selected||saved.pref?.card!==state.pref.card;
  let spectrumMode=false,previewMode=null;
  // Only a tap that finishes today's pair schedules the jump. Reopening a
  // completed card, reconnecting or receiving a state tick must not do so.
  let notesJump=0, migrateState=oldMode||saved.fullAt!==undefined||saved.reminded!==undefined;
  function cancelNotesJump(){clearTimeout(notesJump);notesJump=0;}
  function syncNotesDay(cycle){
    // Only accepted PC samples reach here, including while another page is on
    // screen. A duplicate or older packet must not restore yesterday's card.
    if(preview||!alive||!validCycle(cycle)||
       (state.notesCycle!==null&&cycle<=state.notesCycle))return;
    const previous=state.notesCycle??legacyCycle(state.date);
    state.notesCycle=cycle;delete state.date;
    if(previous===null||previous>=cycle){save();return;}
    cancelNotesJump();
    state.checks=[false,false];
    state.selected='notes';
    // Preserve text that is being edited. Close obsolete card-specific sheets.
    if(['sound','all-iss','visible-iss','detail'].includes(sheet.dataset.kind))close();
    if(sheet.dataset.kind==='picker')picker();
    dismiss();seenCard='notes';
    save();draw();
  }
  function toggleNote(i){
    if(state.selected!=='notes'||!sheet.hidden||(i!==0&&i!==1))return;
    cancelNotesJump();
    state.checks[i]=!state.checks[i];
    if(!state.checks.every(Boolean))return;
    speak('今日委托，全部完成。');
    notesJump=setTimeout(()=>{
      notesJump=0;
      if(!alive||state.selected!=='notes'||!sheet.hidden||document.hidden||!canSee())return;
      if(state.checks.every(Boolean))state.selected='iss';
      localUpdate();
    },900);
  }
  let prefs={},connected=false,pc={},stamp=0,busy=false,replyId=0,lastKey='',lastEvent='',
      timer=0,alive=true,announced='',seenCard='',currentSecond=-1;
  const save=()=>{
    if(preview)return;
    try{localStorage.setItem(key,JSON.stringify(state));}
    catch{if(!storageError)notify('无法保存到手机，本次更改仅当前有效');storageError=true;}
  };
  const dismiss=()=>{clearTimeout(timer);quote.hidden=true;};
  function speak(line,manual=false){
    if((!manual&&(prefs.autoReply===false||prefs.tone==='silent'))||document.body.classList.contains('dimmed')||document.hidden)return;
    const nick=clean(prefs.nick,4);
    quote.textContent=(nick?nick+'，':'')+clean(line,19);
    quote.hidden=false;
    clearTimeout(timer);timer=setTimeout(dismiss,5200);
  }
  function say(force=false){
    if(force!==true&&prefs.tapReply===false)return notify('点按回应已关闭');
    const lines=[clean(prefs.phrase,15),prefs.tone==='brief'?names[state.selected]+'。':({
      focus:state.until?'这轮我来计时。':'先做一件事。汉堡可以等。',
      notes:state.checks.every(Boolean)?'今日委托，全部完成。':'今天的委托，记得收尾。',
      office:'准备好了，再切下一页。',
      iss:'看一眼天空，记得挑晴天。',
      lab:'进度我来盯。结论你来定。',
      player:spectrumMode?'低音和高音，都在这里。':'耳机就位。今天听什么？'
    })[state.selected],'收到。我在这里。','休息一下，也算任务进度。'].filter(Boolean);
    speak(lines[replyId++%lines.length],true);
  }
  let latest={};
  const live=mountLive({slot,sheet,preview,send,mediaAction,fetchOrbit,canSee,notify,speak,open});
  const weather=createWeather?.({sheet,open});
  function close(){sheet.hidden=true;sheet.replaceChildren();delete sheet.dataset.kind;}
  function hiding(){cancelNotesJump();live.hiding();}
  function leave(){cancelNotesJump();close();live.stop();dismiss();}
  function open(kind,title,html){
    cancelNotesJump();
    sheet.setAttribute('aria-label',title);sheet.dataset.kind=kind;
    sheet.innerHTML=`<header><strong>${title}</strong>${button('close','关闭')}</header>`+html;
    sheet.hidden=false;live.hiding();
  }
  function focusHint(){
    return state.until?'专注中':state.remain?'已暂停':state.rounds===4?'四轮已完成':state.min+' 分钟 / 轮';
  }
  function picker(){
    const city=clean(prefs.issCity,16),done=state.checks.filter(Boolean).length;
    const hints={
      focus:focusHint(),
      notes:done===2?'全部完成':'已完成 '+done+' / 2',
      player:state.selected==='player'&&spectrumMode?'频谱模式':'简洁模式',
      iss:city?(Array.from(city).length<=3?city+' · 预报':city):'未设观测地'
    };
    const check='<svg class="ab-selected" viewBox="0 0 20 20" aria-hidden="true"><circle cx="10" cy="10" r="10" fill="currentColor"/><path d="m5.7 10.2 2.8 2.9 5.8-6.1" fill="none" stroke="var(--a-lime)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></svg>';
    const cards=Object.keys(names).map(k=>{
      const active=k===state.selected;
      const copy=`<span class="ab-caption"><b>${names[k]}</b><small>${esc(hints[k])}</small></span>`;
      return button('use-'+k,smallArt(art[k])+copy+(active?check:''),
        active?'ab-chosen':'',`aria-pressed="${active}"`);
    }).join('');
    const monitor='<svg width="19" height="19" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><rect x="2" y="4" width="20" height="13" rx="2.5"/><path d="M12 17v4m-4 0h8"/></svg>';
    const arrow='<svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true"><path d="m6 3 5 5-5 5" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"/></svg>';
    const follow=monitor+'跟随电脑默认<span>'+names[cardId(prefs.card)]+'</span>'+arrow;
    open('picker','首页卡片',`<div class="ab-grid">${cards}</div>${button('default',follow,'ab-default')}`);
  }
  function editFocus(){
    const active=!!(state.until||state.remain);
    open('focus','汉堡专注钟',`<label>任务<input type="text" maxlength="8" value="${esc(state.task)}" aria-label="专注任务"></label>
      <div class="ab-line">${[15,25,45].map(m=>button('minutes',m+' 分钟',m===state.min?'ab-chosen':'',`data-min="${m}" ${active?'disabled':''}`)).join('')}</div>
      <small>${active?'如需改时长，请先重置本轮。':'每轮收集一层，四轮后建议休息 15 分钟。'}</small>
      <div class="ab-line">${button('reset',active?'重置本轮':'清空轮次','',active||state.rounds?'':'disabled')}${button('save-focus','保存','ab-primary')}</div>`);
  }
  function editNotes(){
    open('notes','六分街便签',`${state.notes.map((n,i)=>`<label>委托 ${i+1}<input type="text" aria-label="便签 ${i+1}" maxlength="6" value="${esc(n)}"></label>`).join('')}
      <small>两项勾完切到「空间站过境」。电脑时间每天 04:00 重置，离线时下次连接补上。</small>
      <div class="ab-line">${button('save-notes','保存到手机','ab-primary')}</div>`);
  }
  const isLate=e=>e?.status==='running'&&stamp-e.updatedAt>=180000;
  const status=e=>e.status==='failed'?'执行失败':e.status==='done'?'已结束':isLate(e)?'更新超时':'运行中';
  let lastLab='';
  function labDetails(){
    const e=pc.experiment;
    lastLab=JSON.stringify([connected,e,isLate(e)]);
    if(!connected||!e){open('detail','实验进度','<p>在电脑的 Tools / Experiment 文件夹查看接入说明。只有主动上报的本机脚本才会显示在这里。</p>');return;}
    open('detail',status(e)+' · 最近上报',`<p>${esc(e.title)} · ${esc(e.stage)}<br>${esc(e.note)||'没有附加说明'}</p>
      <small>${hm(new Date(e.updatedAt))} 更新 · ${isLate(e)?'已超过 3 分钟，当前状态未知':'进度仅代表执行状态'}</small>${button('detail','刷新详情')}`);
  }
  const activeOffice=()=>connected&&(pc.office==='word'||pc.office==='ppt')?pc.office:null;
  const idleCard=(k,title,tip)=>`<div class="ab-row">${smallArt(art[k])}<div class="ab-stack"><strong>${title}</strong><small>${tip}</small></div></div>`;
  function draw(){
    if(state.selected!=='player')spectrumMode=false;
    const k=spectrumMode?'spectrum':state.selected,f=state,now=Date.now(),e=pc.experiment,o=k==='office'?activeOffice():null;
    if(announced!==k){announced=k;onCard(k);}
    const showPlayer=k==='player';
    if(player.hidden===showPlayer)player.hidden=!showPlayer;
    if(slot.hidden!==showPlayer)slot.hidden=showPlayer;
    if(k==='spectrum'||k==='iss'){
      lastKey='';if(slot.dataset.card!==k)slot.dataset.card=k;
      live.update(k,prefs,latest);return;
    }
    live.update(k,prefs,latest);
    // Keep focus/scroll and touch targets stable during telemetry and clock ticks.
    const cache=k+'|'+(k==='focus'?[f.rounds,!!f.until,f.min,f.task].join('|'):
      k==='notes'?JSON.stringify([f.notes,f.checks]):
      k==='lab'?JSON.stringify([connected,e,isLate(e)]):[o,busy,connected].join('|'));
    if(cache!==lastKey){
      lastKey=cache;slot.dataset.card=k;currentSecond=-1;
      if(k==='focus'){
        slot.innerHTML=button('edit-focus',`<span class="ab-orbit">${burgerIcon(f.rounds)}
          <svg viewBox="0 0 84 84" class="ab-ring"><circle cx="42" cy="42" r="39" fill="none" stroke="#ffffff38" stroke-width="4"/><circle class="ab-progress" cx="42" cy="42" r="39" fill="none" stroke="var(--a-lime)" stroke-linecap="round" stroke-width="4" pathLength="100" stroke-dasharray="0 100"/></svg></span>
          <span class="ab-stack"><span class="ab-split"><b>${esc(f.task)}</b><small>${f.rounds} / 4 轮</small></span>
          <strong class="ab-time"></strong><span class="ab-bars">${[1,2,3,4].map(n=>`<i class="${n<=f.rounds?'done':''}"></i>`).join('')}</span>
          <small class="ab-help"></small></span>`,'ab-main','aria-label="修改任务、时长或重置"')+
          button('toggle',toggleSvg(!f.until),'ab-disc',`aria-label="${f.until?'暂停':f.remain?'继续':'开始'}专注"`);
      }else if(k==='notes'){
        const done=f.checks.filter(Boolean).length;
        const pencil='<svg aria-hidden="true" width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"><path d="M4 16 16 4a2.8 2.8 0 0 1 4 4L8 20l-5 1zM14 6l4 4"/></svg>';
        const mark='<svg aria-hidden="true" width="19" height="19" viewBox="0 0 20 20"><rect x="2" y="2" width="16" height="16" rx="5" fill="none" stroke="currentColor" stroke-width="1.6"/><path d="m6 10 3 3 5-6" fill="none" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></svg>';
        slot.innerHTML=button('edit-notes',smallArt(1),'ab-pic','aria-label="编辑便签"')+
          `<div class="ab-stack">${button('edit-notes',`<b>六分街便签 ${pencil}</b><small>${done===2?'全部完成':done+' / 2'}</small>`,'ab-split','aria-label="编辑六分街便签"')}
          <span class="ab-line">${f.notes.map((n,i)=>button('check',mark+`<span>${esc(n)}</span>`,f.checks[i]?'ab-checked':'',`data-n="${i}" aria-pressed="${f.checks[i]}"`)).join('')}</span></div>`;
      }else if(k==='lab'){
        const exact=e?.total>0&&Number.isFinite(e?.current)?100*e.current/e.total:Number(e?.progress)||0;
        const pct=Math.max(0,Math.min(100,Math.floor(exact*10)/10));
        const step=e?.total>0?`${Number(e.current)}/${Number(e.total)} · `:'';
        const eta=e?.etaSec!=null&&!isLate(e)&&e.status==='running'?` · 约 ${Math.ceil(e.etaSec/60)} 分`:'';
        slot.innerHTML=button('detail',!connected||!e?idleCard(k,!connected?'电脑离线':'等待实验上报','点此查看本机脚本接入说明'):
          `${smallArt(3)}<span class="ab-stack"><span class="ab-split"><b>${esc(e.title)}</b><small class="${e.status==='failed'||isLate(e)?'ab-alert':''}">${status(e)}</small></span>
          <strong>${pct}% <small>${step}${esc(e.stage)}${eta}</small></strong>
          <span class="ab-track"><i style="width:${pct}%"></i></span><small>${esc(e.note)||'点按查看详情'}</small></span>`,'ab-main');
      }else if(k==='office'){
        slot.innerHTML=!o?idleCard(k,connected?'等待 Word 或幻灯片放映':'电脑离线','按键已停用 · 回到对应窗口后恢复'):
          `<div class="ab-split"><b>${o==='ppt'?'PowerPoint · 放映':'Word · 审阅'}</b><small>仅前台可用</small></div>
          <div class="ab-line">${officeKeys[o].map(([code,title],i)=>button('office',title,i===1?'ab-primary':'',`data-key="${code}" ${busy?'disabled':''}`)).join('')}</div>`;
      }else slot.replaceChildren();
    }
    if(k==='focus'){
      const sec=f.until?Math.max(0,Math.ceil((f.until-now)/1000)):f.remain||f.min*60;
      if(sec!==currentSecond){
        currentSecond=sec;slot.querySelector('.ab-time').textContent=left(sec);
        slot.querySelector('.ab-progress').setAttribute('stroke-dasharray',`${Math.max(0,100*(1-sec/(f.min*60)))} 100`);
        slot.querySelector('.ab-help').textContent=f.until?'专注中 · 点此编辑':f.remain?'已暂停 · 点此编辑':f.rounds===4?'汉堡齐了，休息 15 分钟':'轻点修改任务和时长';
      }
    }
  }
  function update(panel,view={}){
    latest=view;prefs=panel||{};pc=view.state?.anby||{};
    connected=view.online===true;
    stamp=view.now?.getTime?.()||Date.now();
    weather?.update(view.weather,stamp,connected);
    const now=Date.now();
    const card=cardId(prefs.card),min=duration(prefs.focusMin),task=clean(prefs.focusTask,8)||'专注时光';
    let changed=migrateState;
    migrateState=false;
    if(state.pref.card!==card){
      cancelNotesJump();
      state.selected=card;state.pref.card=card;changed=true;close();
    }
    if(preview){
      const mode=card==='player'&&prefs.musicMode==='spectrum';
      if(mode!==previewMode){previewMode=mode;spectrumMode=mode&&state.selected==='player';}
    }
    // Never restart an active round when applying a theme or receiving a reconnect.
    if(state.pref.task!==task){state.task=task;state.pref.task=task;changed=true;}
    if(state.until&&now>=state.until){
      state.until=state.remain=0;state.rounds=Math.min(4,state.rounds+1);
      changed=true;
      speak(state.rounds===4?'汉堡齐了，休息 15 分钟。':prefs.tone==='brief'?`已完成 ${state.rounds} 轮。`:`第 ${state.rounds} 层好了。歇一下？`);
    }
    if(state.pref.min!==min&&!state.until&&!state.remain){state.min=min;state.pref.min=min;changed=true;}
    if(changed){
      save();
      // A round can finish while the chooser is open. Do not replace its
      // touch targets on telemetry updates or start another timer.
      if(sheet.dataset.kind==='picker')sheet.querySelector('[data-ab=use-focus] small').textContent=focusHint();
    }
    if(seenCard&&seenCard!==state.selected){
      dismiss();
      if(!preview)speak(prefs.tone==='brief'?names[state.selected]:'已换到'+names[state.selected]+'。');
    }
    seenCard=state.selected;
    if(prefs.tone==='silent'&&prefs.tapReply===false)dismiss();
    const e=pc.experiment;
    if(sheet.dataset.kind==='detail'&&lastLab!==JSON.stringify([connected,e,isLate(e)]))labDetails();
    if(state.selected==='lab'&&connected&&e){
      const event=e.title+'|'+status(e);
      if(!preview&&lastEvent!==event&&e.status!=='running')speak(e.status==='done'?'执行结束，请核对结果。':'执行中断，看看日志。');
      lastEvent=event;
    }else if(connected&&!e)lastEvent='';
    draw();
  }
  function localUpdate(){
    save();update(prefs,latest);
  }
  async function act(ev){
    const b=ev.target.closest('[data-ab]');
    if(!b||!box.contains(b)||b.disabled){
      if(ev.target.closest('[data-op="connect"],[data-op="overview"],[data-op^="go-"]'))leave();
      return;
    }
    const op=b.dataset.ab;
    if(op==='music-mode'){
      if(state.selected!=='player'||!sheet.hidden||(!preview&&(!canSee()||document.hidden)))return;
      spectrumMode=!spectrumMode;
      draw();
      return;
    }
    if(live.action(op,b,close))return;
    if(op==='reply')return say();
    if(op==='picker'){
      find('.a-wire:not([hidden]) [data-op="dismiss"]')?.click();
      if(sheet.hidden||sheet.dataset.kind!=='picker')return picker();
      return close();
    }
    if(op==='close')return close();
    if(op==='detail'&&state.selected==='lab')return labDetails();
    if(op==='edit-focus')return editFocus();
    if(op==='edit-notes')return editNotes();
    if(op==='minutes'){
      sheet.querySelectorAll('[data-min]').forEach(el=>el.classList.toggle('ab-chosen',el===b));return;
    }
    if(op==='reset'){
      if(!b.hasAttribute('data-confirm')){b.dataset.confirm='1';b.textContent='确认重置';return;}
      if(state.until||state.remain)state.until=state.remain=0;else state.rounds=0;
      close();
    }else if(op==='save-focus'){
      state.task=clean(sheet.querySelector('input').value,8)||'专注时光';
      if(!state.until&&!state.remain)state.min=duration(Number(sheet.querySelector('[data-min].ab-chosen')?.dataset.min));
      close();
    }else if(op==='save-notes'){
      const inputs=sheet.querySelectorAll('input');
      for(let i=0;i<2;i++){
        const line=clean(inputs[i].value,6);
        if(line&&line!==state.notes[i]){state.notes[i]=line;state.checks[i]=false;}
      }
      close();
    }else if(op==='toggle'){
      const now=Date.now();
      if(state.until){
        if(state.until>now){state.remain=Math.ceil((state.until-now)/1000);state.until=0;}
      }else{
        if(state.rounds===4)state.rounds=0;
        state.until=now+(state.remain||state.min*60)*1000;state.remain=0;
      }
    }else if(op==='check'){
      toggleNote(Number(b.dataset.n));
    }else if(op==='office'){
      if(state.selected!=='office')return;
      if(preview)return notify('预览不会向电脑发送按键');
      const app=activeOffice(),code=b.dataset.key;
      if(!app||!officeKeys[app].some(([v])=>v===code)||busy||!office)return;
      busy=true;draw();
      try{await office(code);}catch(e){if(alive)notify(e.message||'请检查当前窗口');}
      finally{busy=false;if(alive)draw();}
      return;
    }else if(op.startsWith('use-')||op==='default'){
      if(sheet.dataset.kind!=='picker'||!sheet.contains(b))return;
      if(op!=='default'&&!available(op.slice(4)))return;
      // Tapping the highlighted music tile returns to the displayed mode.
      // Entering music from a different tile still starts in simple mode.
      if(op!=='use-player'||state.selected!=='player')spectrumMode=false;
      state.selected=op==='default'?cardId(prefs.card):cardId(op.slice(4));close();
    }else return;
    localUpdate();
  }
  const stopKeys=e=>{if(e.key!=='Escape')e.stopPropagation();};
  sheet.addEventListener('keydown',stopKeys);box.addEventListener('click',act);
  return {update,syncNotesDay,showWeather:()=>{dismiss();weather?.show();},hiding,leave,previewReply:()=>{if(preview)say(true);},destroy(){
    alive=false;cancelNotesJump();live.destroy();dismiss();box.removeEventListener('click',act);sheet.removeEventListener('keydown',stopKeys);
    for(const el of [sheet,slot,talk,pick])el.remove();player.hidden=false;
  }};
}
