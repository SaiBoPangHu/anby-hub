// A passive USB view. The existing five-second desk report is the only
// subscription and expiry mechanism. No new sockets, polling or persistent data.
const services=['codex','antigravity'];
const groups={codex:'Codex',gemini:'Gemini',claude:'Claude & GPT',other:'其他'};
const periods={'5h':'5 小时',week:'周额度',other:'其他额度'};
const order={'5h':0,week:1,other:2};
const states={unknown:'待核实',offline:'未运行',idle:'空闲',running:'执行中',
  waiting:'待确认',completed:'已完成',ended:'已结束',failed:'已失败',interrupted:'已中断'};
const quotaStates={unknown:'等待数据',loading:'查询中',ok:'更新于',
  cached:'缓存于',timeout:'查询超时',error:'查询失败',offline:'暂不可用'};
const has=(map,key)=>Object.prototype.hasOwnProperty.call(map,key);
const count=n=>Number.isSafeInteger(n)&&n>0?n:0;
const stamp=n=>Number.isSafeInteger(n)&&n>0&&n<8640000000000000?n:0;
const pad=n=>String(n).padStart(2,'0');
const hm=d=>pad(d.getHours())+':'+pad(d.getMinutes());
const expired=(row,now)=>!!stamp(row?.reset)&&row.reset<=now;
const failed=s=>s==='failed'||s==='interrupted';
const choice=(key,option,label)=>`<button type="button" data-ai-${key}="${option}" aria-pressed="false">${label}</button>`;
const icon=path=>`<svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="${path}"/></svg>`;
const aiGlyph=icon('M10 4q1 7 8 8-7 1-8 8-1-7-8-8 7-1 8-8Zm9-2v6m-3-3h6');
const logos=[icon('m4 6 6 6-6 6m9 0h7'),icon('M3 18c6-1 6-13 9-13s3 12 9 13M7 15l5-2 5 2')];
const waitIcon=icon('M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM12 6v6l4 2');
const linkIcon=icon('M9 3v5m6-5v5m-9 0h12v3a6 6 0 0 1-12 0Zm6 9v4');

function value(limit,now){
  if(expired(limit,now))return '等待刷新';
  const pct=limit?.percent,amount=limit?.amount;
  if(Number.isFinite(pct)&&pct>=0&&pct<=100)return Math.round(pct*10)/10+'%';
  return Number.isFinite(amount)&&amount>=0?'余量 '+(amount>=1e7?amount.toExponential(2):String(+amount.toFixed(2))):'—';
}
function setText(el,s){if(el.textContent!==s)el.textContent=s;}
function select(button,selected){
  if(button.getAttribute('aria-pressed')!==String(selected))button.setAttribute('aria-pressed',String(selected));
}

// Messages are assembled here from a tiny vocabulary. No text, title,
// account or path from the PC is copied to the DOM, history or storage.
function noticeText(n){
  if(!services.includes(n.id))return '';
  const name=n.id==='codex'?'Codex':'Antigravity';
  if(['completed','ended','failed','interrupted'].includes(n.kind))return name+' · '+states[n.kind];
  if(n.kind!=='low'||![5,20].includes(n.threshold)||!has(groups,n.group)||!has(periods,n.period))return '';
  const label=n.group==='other'?name:groups[n.group];
  return label+' · '+periods[n.period]+'低于 '+n.threshold+'%';
}

// The three rails share one short-lived count. No new poll, message
// history or persistent identifier. A silent page consumes its events.
export function deskAlerts(open){
  const rails=new Map();
  let capable=false,waiting=0,seq=0,deadline=0,tip=null,hideTimer=0;
  let page='',view='',silent=true;
  function dismiss(){
    if(tip){clearTimeout(hideTimer);tip.remove();tip=null;}
  }
  function render(){
    for(const [id,{badge}] of rails){
      const hide=id!==page||view!=='active'||!waiting;
      if(badge.hidden!==hide)badge.hidden=hide;
      if(hide)continue;
      setText(badge,waiting>99?'99+':String(waiting));
      badge.setAttribute('aria-label','打开 AI 工作台，'+waiting+' 项待确认，请在电脑处理');
    }
  }
  function clear(){
    dismiss();deadline=0;
    if(waiting){waiting=0;render();}
  }
  return {
    get capable(){return capable;},
    attach(id,stage){
      const badge=document.createElement('button');
      badge.type='button';badge.className='ai-badge';badge.hidden=true;
      badge.onclick=()=>{if(page===id&&view==='active'&&waiting)open(id);};
      stage.querySelector('.a-nav').append(badge);
      rails.set(id,{badge,stage});render();
      return ()=>{
        if(page===id)dismiss();
        if(rails.get(id)?.stage===stage)rails.delete(id);
        badge.onclick=null;badge.remove();
      };
    },
    context(id,status,mute){
      if(deadline&&performance.now()>=deadline)clear();
      if(page===id&&view===status&&silent===mute)return;
      dismiss();page=id;view=status;silent=mute;
      if(status!=='active')clear();
      render();
    },
    reset(){capable=false;clear();},
    accept(reply,requested,onSamePage){
      capable=reply?.aiAlerts===true;
      if(!capable){clear();return;}
      const n=reply.aiNotice,fresh=stamp(n?.seq)>seq;
      if(fresh)seq=n.seq;
      if(requested!=='active'||view!=='active')return;
      deadline=performance.now()+12000;
      const next=count(reply.aiWaiting);
      if(next!==waiting){waiting=next;render();}
      const home=rails.get('a35-home');
      if(!fresh||silent||!onSamePage||page!=='a35-home'||!home)return;
      const text=noticeText(n);
      if(!text)return;
      dismiss();
      tip=document.createElement('div');tip.className='ai-tip';tip.setAttribute('role','status');
      tip.textContent=text;home.stage.append(tip);
      hideTimer=setTimeout(dismiss,3300);
    }
  };
}

export function mountDeskBoard(box,io){
  const stage=box.querySelector('.a35-control'),apps=stage.querySelector('.a-apps');
  const tile=document.createElement('button');
  tile.type='button';tile.hidden=true;tile.className='ai-tile';
  tile.innerHTML=aiGlyph+'<div><b>AI 工作台</b><span>任务与剩余额度</span></div>'+icon('m9 5 7 7-7 7');
  apps.append(tile);
  const title=apps.querySelector('h2'),initialTitle=title.textContent;
  let root=null,active=false,capable=false,tab='tasks',group='gemini',source='';
  const offsets=[0,0];
  let snapshot=null,received=0,checked=0,mode='loading',revision=0,epoch=0;
  let nextPaint=0;
  const q=(s,el=root)=>el.querySelector(s);
  const shown=()=>active&&io.visible();
  const demand=()=>capable&&shown()?tab:'';
  const when=(ms,seconds=false)=>{
    if(!stamp(ms))return '—';
    const d=io.wall(ms),today=io.wall(io.clock());
    const day=d.toDateString()===today.toDateString()?'':(d.getMonth()+1)+'/'+d.getDate()+' ';
    return day+hm(d)+(seconds?':'+pad(d.getSeconds()):'');
  };
  function resetText(limit,now){
    const at=stamp(limit?.reset);
    if(!at||at<=now)return '';
    const delta=Math.ceil((at-now)/60000);
    return (delta<60?delta+' 分钟后':when(at))+' 重置';
  }
  function footer(){
    if(!shown())return;
    const label=mode==='offline'?'离线缓存':mode==='error'?'上次同步':'任务更新';
    setText(q('.ai-sync'),mode==='loading'?'正在同步':label+' '+when(mode==='live'?checked:received,true));
  }
  // Only static markup is interpolated. Service data is rendered as text
  // from the allowlists above and numeric values, never as server HTML.
  function mount(){
    root=document.createElement('section');root.className='ai-board';
    root.innerHTML=`<div class="ai-portrait"><b class="ai-bubble" aria-live="polite"></b>
      <div class="ai-art"><img alt="安比" draggable="false" src="a35-ai.png"></div>
      <div class="ai-link">${linkIcon}<span></span></div></div>
      <div class="ai-main"><div class="ai-header">
      <button type="button" class="ai-back" aria-label="返回控制页">${icon('m15 5-7 7 7 7')}AI 工作台</button>
      <div class="ai-switch" role="group" aria-label="工作台页面">${choice('tab','tasks','任务')}${choice('tab','quota','额度')}</div></div>
      ${services.map((id,i)=>`<section class="ai-service" data-ai-id="${id}">
        <div class="ai-top"><h3>${logos[i]}${i?'Antigravity':'Codex'}</h3>
        <div class="ai-status">${waitIcon}<b></b></div>
        ${i?`<div hidden class="ai-switch ai-groups" role="group" aria-label="Antigravity 额度组">
          ${choice('group','gemini','Gemini')}${choice('group','claude','Claude &amp; GPT')}</div>`:''}
        <button hidden type="button" class="ai-more" data-ai-more="${i}" aria-label="下一组额度"></button>
        <span class="ai-at" hidden></span></div>
        <div class="ai-task"><div class="ai-note"><span></span><span></span></div>
        <div class="ai-short"><span></span><strong></strong><span></span></div></div>
        <div class="ai-limits" hidden></div></section>`).join('')}
      <div class="ai-footer"><span class="ai-sync"></span><span class="ai-hint"></span></div></div>`;
    stage.append(root);
    root.addEventListener('click',e=>{
      const b=e.target.closest('button');
      if(!b||!shown())return;
      if(b.matches('.ai-back')){returnToSource();return;}
      if(b.dataset.aiTab&&b.dataset.aiTab!==tab){
        io.haptic();tab=b.dataset.aiTab;paint();io.report();
      }else if(b.dataset.aiGroup&&b.dataset.aiGroup!==group){
        io.haptic();group=b.dataset.aiGroup;offsets[1]=0;paint();
      }else if(b.dataset.aiMore!==undefined){
        io.haptic();offsets[Number(b.dataset.aiMore)]++;paint();
      }
    });
  }
  function service(el,s,i,now){
    const quotas=tab==='quota',state=has(states,s.state)?s.state:'unknown';
    const status=q('.ai-status',el),at=q('.ai-at',el),bar=q('.ai-groups',el);
    const limits=Array.isArray(s.limits)?s.limits.filter(row=>has(groups,row?.group)&&has(periods,row?.period)):[];
    // The usual two Antigravity groups get dedicated switches. If a host
    // also reports custom windows, page them locally without querying again.
    const buckets=[];
    for(const key of Object.keys(groups)){
      const list=limits.filter(l=>l.group===key).sort((a,b)=>order[a.period]-order[b.period]);
      for(let k=0;k<list.length;k+=2)buckets.push(list.slice(k,k+2));
    }
    const switchable=i===1&&buckets.length===2&&buckets[0][0].group==='gemini'&&buckets[1][0].group==='claude';
    const more=q('.ai-more',el),paged=!switchable&&buckets.length>1;
    offsets[i]=paged?offsets[i]%buckets.length:0;
    const records=(switchable?buckets.find(rows=>rows[0].group===group):buckets[offsets[i]])||[];
    const selected=records[0]?.group,model=i&&selected?groups[selected]+' · ':'';
    const primary=records.find(l=>l.period==='5h')||records[0];
    for(const row of records)if(stamp(row.reset)>now)nextPaint=Math.min(nextPaint,row.reset);
    const since=stamp(s.since),active=count(s.active),waiting=count(s.waiting);
    const quota=has(quotaStates,s.quotaState)?s.quotaState:'unknown';
    const cached=quota!=='ok'&&records.length>0, issue=quota==='timeout'||quota==='error'||quota==='offline';
    const capture=stamp(s.captured)?when(s.captured,true):'—';
    const updated=quotaStates[quota]+(stamp(s.captured)?(cached&&quota!=='cached'?' · 缓存 ':' ')+capture:'');
    const stateLabel=state==='waiting'&&waiting>1?waiting+' 项待确认':states[state];
    el.dataset.kind=quotas?'quota':state;
    status.hidden=quotas;setText(q('b',status),stateLabel);
    if(bar){
      bar.hidden=!quotas||!switchable;
      if(!bar.hidden)for(const b of bar.children)select(b,b.dataset.aiGroup===group);
    }
    more.hidden=!quotas||!paged;
    if(!more.hidden)setText(more,model+(offsets[i]+1)+' / '+buckets.length+'　›');
    at.hidden=!quotas||switchable||paged;
    setText(at,model+updated);
    at.classList.toggle('ai-warn',cached||issue);
    const task=q('.ai-task',el),list=q('.ai-limits',el);
    list.hidden=!quotas;task.hidden=quotas;
    if(!quotas){
      const detail=q('.ai-note',el);
      const whenLabel=state==='running'?'检测到执行':state==='waiting'?'检测到等待':states[state];
      setText(detail.firstChild,since?when(since)+' '+whenLabel:'最近变化 —');
      const mins=Math.floor((now-since)/60000);
      const waitingTime=since&&mins>0?'已等待约 '+(mins>59?Math.floor(mins/60)+' 小时':mins+' 分钟'):'请在电脑处理';
      setText(detail.lastChild,state==='waiting'?waitingTime:active?active+' 项运行中':
        failed(state)||state==='ended'?'请回原应用查看':state==='completed'?'任务已完成':'');
      const short=q('.ai-short',el);
      setText(short.firstChild,primary?model+periods[primary.period]+(Number.isFinite(primary.percent)?'剩余':''):'剩余额度');
      const show=value(primary,now);setText(q('strong',short),show);
      short.classList.toggle('ai-warn',cached||issue||show==='等待刷新');
      setText(short.lastChild,cached||!records.length?updated:resetText(primary,now));
      return;
    }
    // Preserve touch and keyboard focus on the group switch. Only the two
    // period rows change; missing values never imply an exhausted quota.
    // At most two visible rows per service. Allocate on first use, then
    // reuse them across quota tabs, same-page changes and minute ticks.
    if(!list.childElementCount){
      list.innerHTML='<div class="ai-meter"><div><span></span><small></small><b></b></div><div class="ai-track"><i></i></div></div>'.repeat(2)+'<span></span>';
    }
    for(let k=0;k<2;k++){
      const meter=list.children[k],row=records[k];
      meter.hidden=!row;
      if(!row)continue;
      const pct=row.percent;
      setText(q('span',meter),periods[row.period]);
      setText(q('small',meter),resetText(row,now));
      setText(q('b',meter),value(row,now));
      const track=q('.ai-track',meter);
      track.hidden=expired(row,now)||!Number.isFinite(pct)||pct<0||pct>100;
      if(!track.hidden)track.firstChild.style.width=pct+'%';
      meter.classList.toggle('ai-low',!track.hidden&&pct<20);
    }
    const note=list.lastElementChild;
    note.hidden=!!records.length&&!switchable&&!paged;
    if(!note.hidden){
      note.classList.toggle('ai-warn',issue||cached);
      setText(note,!records.length?'剩余额度　—':updated);
    }
    el.classList.toggle('ai-cached',cached);
  }
  function paint(){
    if(!shown())return;
    const now=io.clock(),offline=mode==='offline',loading=mode==='loading',error=mode==='error';
    nextPaint=now+60000-now%60000;
    const rows=services.map(id=>snapshot?.services.find(s=>s?.id===id)||{});
    const waiting=rows.reduce((a,s)=>a+count(s.waiting),0),running=rows.reduce((a,s)=>a+count(s.active),0);
    const ended=rows.some(s=>s.state==='completed'||s.state==='ended');
    const issue=rows.some(s=>failed(s.state));
    const unavailable=rows.every(s=>!s.state||s.state==='unknown');
    const hint=offline?'连接已断开':error?'同步暂不可用':loading?'正在同步':waiting?'有 '+waiting+' 项待确认':
      issue?'任务需要查看':running?'正在执行 '+running+' 项':ended?'最近一项已结束':unavailable?'状态待核实':'暂时没有任务';
    setText(q('.ai-bubble'),hint);
    setText(q('.ai-link span'),offline?'USB 已断开':'USB 已连接');
    root.dataset.mode=mode;root.dataset.tab=tab;
    for(const b of root.querySelectorAll('[data-ai-tab]'))select(b,b.dataset.aiTab===tab);
    rows.forEach((s,i)=>service(q('[data-ai-id="'+services[i]+'"]'),s,i,now));
    const note=q('.ai-hint');
    setText(note,offline||error?(received?'仅显示上次同步的数据':'尚无可用数据'):
      loading?'正在读取电脑状态':waiting?'请在电脑处理确认':issue?'请在电脑查看原因':
      rows.some(s=>s.quotaState==='timeout'||s.quotaState==='error')?'部分额度未能更新':
      tab==='quota'?'显示剩余额度':ended?'可在电脑查看结果':'暂无待办');
    note.classList.toggle('ai-warn',!!(waiting||issue||error||offline));
    footer();
  }
  function capability(yes){
    if(capable===yes)return;
    capable=yes;tile.hidden=!yes;
    apps.classList.toggle('ai-enabled',yes);
    title.textContent=yes?'常用工具':initialTitle;
  }
  function invalidate(){
    ++epoch;revision=0;
    capability(false);
    if(active){mode='offline';paint();}
    else forget();
  }
  function forget(){snapshot=null;received=checked=revision=0;mode='loading';}
  function close(silent=false){
    if(!active)return;
    active=false;++epoch;offsets.fill(0);source='';
    stage.classList.remove('ai-open');
    root.remove();q('.ai-art img').removeAttribute('src');root=null;forget();
    if(!silent){io.haptic();io.report();}
  }
  function returnToSource(){
    const origin=source;
    if(!origin){close();return;}
    close(true);io.haptic();io.returnTo(origin);
  }
  function open(origin=''){
    if(!capable||active||!io.visible())return;
    io.haptic();active=true;tab='tasks';++epoch;source=origin;
    stage.classList.add('ai-open');
    mount();
    if(source)q('.ai-back').setAttribute('aria-label',source==='a35-game'?'返回游戏页':'返回主页');
    paint();io.report();
  }
  tile.onclick=()=>open();
  return {
    get active(){return active;},
    get epoch(){return epoch;},
    get revision(){return revision;},
    demand,open,close,invalidate,
    back(){
      if(!active)return false;
      if(tab==='quota'){tab='tasks';paint();io.report();}
      else returnToSource();
      return true;
    },
    // One report can complete after leaving the page or losing a connection.
    // Only a current generation is allowed to update a live board.
    accept(reply,requested){
      if(reply?.ok!==true||reply.aiCap!==true){capability(false);close(true);return;}
      capability(true);
      if(!requested||!shown())return;
      const data=reply.ai;
      if(data&&count(data.revision)&&Array.isArray(data.services)){
        snapshot=data;revision=data.revision;
      }else if(!revision||data!=null){mode='error';paint();return;}
      checked=stamp(reply.aiCheckedAt)||stamp(snapshot.checkedAt);
      received=io.clock();
      const redraw=!!data||mode!=='live'||received>=nextPaint;
      mode='live';
      if(redraw)paint();else footer();
    },
    failure(){if(active){mode='error';revision=0;paint();}},
    tick(){if(shown()&&io.clock()>=nextPaint)paint();},
    destroy(){++epoch;close(true);tile.onclick=null;tile.remove();}
  };
}
