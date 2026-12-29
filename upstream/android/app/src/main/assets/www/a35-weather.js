import {deskWeather,weatherTime} from './a35-ui.js';
// Keep every forecast point at the provider's timestamp. Break the line across gaps.

const wxHour=3600000;
const wxNumber=Number.isFinite;
const wxDegree=n=>wxNumber(n)?Math.round(n)+'°':'—';
const wxSun=s=>/^(?:[01]\d|2[0-3]):[0-5]\d$/.test(s)?s:'—';
function wxLineIcon(path){
  return `<svg viewBox="0 0 24 24" aria-hidden="true" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="${path}"/></svg>`;
}
const wxPin=wxLineIcon('M20 10c0 5-8 12-8 12S4 15 4 10a8 8 0 1 1 16 0ZM15 10a3 3 0 1 1-6 0 3 3 0 0 1 6 0');
const wxRefresh=wxLineIcon('M20 10a8 8 0 1 0-1 6M20 4v6h-6');
const wxRise=wxLineIcon('M2 17h20M5 21h14M6 17a6 6 0 0 1 12 0M9 6l3-3 3 3M12 3v5M3 10l2 2M21 10l-2 2');
const wxSet=wxLineIcon('M2 17h20M5 21h14M6 17a6 6 0 0 1 12 0M9 5l3 3 3-3M12 8V2M3 10l2 2M21 10l-2 2');
const wxDrop=wxLineIcon('M12 2C10 6 5 10 5 14a7 7 0 0 0 14 0c0-4-5-8-7-12ZM9 14q0 3 3 3');
const wxWind=wxLineIcon('M3 8h10a3 3 0 1 0-3-3M2 12h17a2.5 2.5 0 1 0-2.5-2.5M4 16h9a3 3 0 1 1-3 3');
let wxChartId=0;

export function forecastWindow(raw,now){
  const seen=new Set(),points=[];
  if(!Array.isArray(raw?.hourly))return points;
  for(const sample of raw.hourly.slice(0,96)){
    const t=sample?.at,v=sample?.temp;
    if(!wxNumber(t)||!wxNumber(v)||v< -100||v>70||t<now||t>now+24*wxHour||seen.has(t))continue;
    points.push({at:t,temp:v});seen.add(t);
  }
  return points.sort((a,b)=>a.at-b.at);
}

function drawWeatherChart(container,raw,now){
  const points=forecastWindow(raw,now);
  const plot=container.querySelector('.wx-plot'),hint=container.querySelector('.wx-hint');
  const at=Number(plot.querySelector('input')?.dataset.at);
  if(points.length<2){
    plot.innerHTML='<div class="wx-no-data">暂无足够的预报数据</div>';hint.textContent='';return;
  }
  const gid='wx-temp-'+ ++wxChartId,offset=raw.utcOffsetSec;
  const time=t=>weatherTime(t,offset);
  const gaps=points.slice(1).map((p,i)=>p.at-points[i].at).sort((a,b)=>a-b);
  const step=Math.min(3*wxHour,gaps[Math.floor((gaps.length-1)/2)]);
  const temps=points.map(p=>p.temp),lo=Math.min(...temps),hi=Math.max(...temps),span=Math.max(3,hi-lo);
  const x=t=>+(21+318*(t-now)/(24*wxHour)).toFixed(2);
  const y=v=>+(40-(v-(lo+hi)/2)*40/span).toFixed(2);
  const xy=points.map(p=>[x(p.at),y(p.temp)]);
  const lines=[];
  for(let i=0;i<points.length;i++){
    if(!i||points[i].at-points[i-1].at>1.55*step)lines.push([]);
    lines[lines.length-1].push(xy[i]);
  }
  const track=lines.filter(line=>line.length>1).map(line=>{
    const d='M'+line.join(' L');
    return `<path d="${d} V69 H${line[0][0]}Z" fill="url(#${gid})"/><path d="${d}" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linejoin="round"/>`;
  }).join('');
  const dot=(i,r)=>`<circle cx="${xy[i][0]}" cy="${xy[i][1]}" r="${r}" fill="currentColor"/>`;
  const lowest=temps.indexOf(lo),highest=temps.indexOf(hi);
  const extremes=[highest,...(lo===hi?[]:[lowest])].map(i=>{
    const [cx,cy]=xy[i];
    return dot(i,3.3)+`<text class="wx-extreme" x="${cx}" y="${cy+(i===highest?-7:15)}">${wxDegree(temps[i])}</text>`;
  }).join('');
  // The axes use city time even if the phone is in a different time zone.
  const ticks=[0,6,12,18,24].map(k=>{
    const t=now+k*wxHour,cx=x(t);
    return `<path d="M${cx} 14 V70" stroke="currentColor" stroke-opacity=".14" stroke-dasharray="2 4"/><text x="${cx}" y="90">${time(t)}</text>`;
  }).join('');
  hint.textContent='轻触曲线查看';
  plot.innerHTML=`<svg viewBox="0 0 360 94" preserveAspectRatio="none" aria-hidden="true">
    <defs><linearGradient id="${gid}" x2="0" y2="1"><stop stop-color="currentColor" stop-opacity=".32"/><stop offset="1" stop-color="currentColor" stop-opacity="0"/></linearGradient></defs>
    ${ticks}${track}${points.map((_,i)=>dot(i,1.8)).join('')}${extremes}
    <g class="wx-cross" visibility="hidden"><path d="M0 8 V72" stroke="currentColor" stroke-dasharray="2 2"/><circle r="4.4" stroke-width="2" stroke="white" fill="currentColor"/></g>
    </svg><input type="range" class="wx-scrub" min="0" max="1000" step="1" value="0" aria-label="选择预报时刻">`;
  const slider=plot.querySelector('input'),cross=plot.querySelector('.wx-cross');
  let selected=-1;
  function select(i){
    if(i===selected)return;
    selected=i;slider.dataset.at=String(points[i].at);
    const [cx,cy]=xy[i];
    cross.setAttribute('visibility','visible');cross.setAttribute('transform','translate('+cx+' 0)');
    cross.querySelector('circle').setAttribute('cy',cy);
    const localDay=t=>Math.floor((t+(offset??-new Date(t).getTimezoneOffset()*60)*1000)/(24*wxHour));
    const label=(localDay(points[i].at)>localDay(now)?'明天 ':'')+time(points[i].at)+'  '+wxDegree(points[i].temp);
    hint.textContent=label;slider.setAttribute('aria-valuetext',label);
  }
  const prior=points.findIndex(p=>p.at===at);
  if(prior>=0){
    slider.value=String(Math.round(1000*(at-now)/(24*wxHour)));
    select(prior);
  }
  slider.addEventListener('input',()=>{
    const t=now+Number(slider.value)/1000*24*wxHour;
    const nearest=points.reduce((n,p,i)=>Math.abs(p.at-t)<Math.abs(points[n].at-t)?i:n,0);
    select(nearest);
  });
  slider.addEventListener('keydown',e=>{
    if(!['ArrowRight','ArrowLeft'].includes(e.key))return;
    e.preventDefault();
    const i=Math.max(0,Math.min(points.length-1,selected+(e.key==='ArrowRight'?1:-1)));
    slider.value=String(Math.round(1000*(points[i].at-now)/(24*wxHour)));select(i);
  });
}


export function createWeatherSheet({sheet,open,icon,refresh}){
  let raw=null,painted,stamp=0,connected=false,signature='',pending=false,chartMinute=-1;
  const active=()=>sheet.isConnected&&sheet.dataset.kind==='weather'&&!sheet.hidden;
  const q=s=>sheet.querySelector(s);
  const put=(s,v)=>{const el=q(s);if(el.textContent!==v)el.textContent=v;};
  function button(){
    const btn=q('.wx-refresh');
    const busy=pending||raw?.loading||raw?.refreshing;
    const wait=Math.min(30,Math.max(0,Math.ceil(((raw?.manualAfter||0)-stamp)/1000)));
    btn.disabled=!connected||!refresh||!!busy||!raw?.city||wait>0;
    const label=!refresh?'演示':!connected?'离线':busy?'更新':wait?wait+'s':'刷新';
    put('.wx-refresh span',label);
    const aria=wait?'请在 '+wait+' 秒后刷新':'刷新天气';
    if(btn.getAttribute('aria-label')!==aria)btn.setAttribute('aria-label',aria);
  }
  async function request(){
    if(!active()||pending||!connected||!refresh||q('.wx-refresh').disabled)return;
    const owner=q('.wx-refresh');
    pending=true;button();
    let value;
    try{value=await refresh();}catch{/* The cached reading, if any, remains visibly marked. */}
    finally{
      pending=false;
      if(active()){
        button();
        if(owner===q('.wx-refresh')&&value!==undefined){
          const message=value?.throttled?'已是最近一次结果':value?.available===false||!value||value.stale?'未取得新数据':'已更新';
          put('.wx-feedback',message);
          setTimeout(()=>{if(active()&&owner===q('.wx-refresh'))put('.wx-feedback','');},2200);
        }
      }
    }
  }
  function paint(){
    if(!active())return;
    const info=deskWeather(raw,stamp);
    const city=String(raw?.city??'').trim();
    const sig=[connected,info.stale,info.available,Math.floor(stamp/60000)].join(':');
    button();
    // The existing panel tick can fire several times a second. Only draw a
    // changed card and do not create a page-level timer for the chart.
    if(raw===painted&&sig===signature)return;
    const changed=painted!==raw||!signature||chartMinute!==Math.floor(stamp/60000);
    signature=sig;painted=raw;
    put('.wx-city',city||'天气详情');
    q('.wx-city').title=city;
    q('.wx-data').hidden=!info.available;
    q('.wx-empty').hidden=info.available;
    if(!info.available){
      put('.wx-at','');put('.wx-label',info.label);
      put('.wx-message',!city?'在电脑控制中心的「主页天气」里设置城市。':!connected?'请连接电脑后再试。':raw?.loading?'正在通过电脑查询当地天气…':'暂未取得有效天气，将自动重试。');
      q('.wx-plot').replaceChildren();
      return;
    }
    const time=t=>weatherTime(t,raw.utcOffsetSec);
    const cached=info.stale||!connected;
    const fallback=String(raw.source).toLowerCase()==='wttr.in';
    put('.wx-at',(cached?'缓存 · ':'')+(raw.estimatedTime?'约 ':'')+time(raw.observedAt));
    q('.wx-at').classList.toggle('wx-warn',cached);
    put('.wx-temp',wxDegree(raw.temperature));
    put('.wx-condition',info.condition||'气温');
    q('.wx-condition').classList.toggle('wx-long',info.condition.length>3);
    put('.wx-feel','体感 '+wxDegree(raw.feelsLike));
    put('.wx-humidity',wxNumber(raw.humidity)&&raw.humidity>=0&&raw.humidity<=100?Math.round(raw.humidity)+'%':'—');
    put('.wx-speed',wxNumber(raw.windKmh)&&raw.windKmh>=0?Math.round(raw.windKmh)+' km/h':'—');
    put('.wx-rise',wxSun(raw.sunrise));put('.wx-set',wxSun(raw.sunset));
    put('.wx-credit',(fallback?'备用 · ':'')+(raw.source||'天气服务'));
    put('.wx-updated',time(raw.fetchedAt)+' 获取');
    q('.wx-icon').innerHTML=icon(info.icon);
    if(changed){chartMinute=Math.floor(stamp/60000);drawWeatherChart(q('.wx-data'),raw,stamp);}
  }
  function show(){
    open('weather','天气详情',`
      <div class="wx-data" hidden>
        <div class="wx-now"><span class="wx-icon"></span><b class="wx-temp"></b>
          <div class="wx-sky"><b class="wx-condition"></b><small class="wx-feel"></small></div>
          <div class="wx-side">
            <span>${wxDrop}湿度</span><b class="wx-humidity"></b>
            <span>${wxWind}风速</span><b class="wx-speed"></b>
          </div>
        </div>
        <div class="wx-sun"><span>${wxRise}日出 <b class="wx-rise"></b></span><span>${wxSet}日落 <b class="wx-set"></b></span></div>
        <div class="wx-forecast"><div class="wx-title">未来 24 小时<output class="wx-hint"></output></div><div class="wx-plot"></div></div>
        <div class="wx-foot"><span class="wx-credit"></span><span class="wx-feedback" role="status"></span><span class="wx-updated"></span></div>
      </div>
      <div class="wx-empty" hidden>${icon('cloud')}<b class="wx-label"></b><span class="wx-message"></span></div>`);
    const title=q('header strong');
    title.innerHTML=wxPin+'<span class="wx-city"></span><small class="wx-at"></small>';
    title.insertAdjacentHTML('afterend',`<button type="button" class="wx-refresh">${wxRefresh}<span>刷新</span></button>`);
    q('.wx-refresh').addEventListener('click',request);
    signature='';painted=null;paint();
  }
  return {show,update(value,now,online){raw=value;stamp=now;connected=online;if(active())paint();}};
}
