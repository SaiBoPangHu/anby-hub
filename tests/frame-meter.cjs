// Pure JS regression checks. No clock, network, phone or Windows service.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const script=fs.readFileSync(path.join(__dirname,'../upstream/android/app/src/main/assets/www/a35-frames.js'));
(async()=>{
 const {frameMeter}=await import('data:text/javascript;base64,'+script.toString('base64'));
 const t0=1700000000000;
 const batch=(seq,s,us)=>({seq,at:t0+s*1000,us});
 const payload=(s,batches,extra={})=>({source:'presentmon',status:'ok',updatedAt:t0+s*1000,pid:53,app:'Alpha.exe',session:'a',batches,...extra});
 const read=(meter,s,batches,extra={})=>meter.read(payload(s,batches,extra),t0+s*1000);
 const flat=Array(100).fill(10000),base=batch(0,0,flat);
 const m=frameMeter();
 const first=read(m,0,[base]);
 assert.equal(first.avg,null);assert.equal(first.fps,100);
 m.command('measure',t0);
 const one=batch(1,1,flat.slice(1)),two=batch(2,2,[40000]);
 let r=read(m,1,[base,one]);assert.equal(r.count,99);
 assert.equal(r.low1,null);assert.equal(r.low01,null);
 r=read(m,2,[two,one,two]);assert.equal(r.count,100);
 assert.equal(r.low1,25);assert.equal(r.low01,null);
 assert.equal(r.avg,100e6/1030000);
 // A dropped /state response is recovered using the next four-batch window.
 const late=[3,4,5,6].map(s=>batch(s,s,flat));
 r=read(m,6,late);assert.equal(r.count,500);
 assert.equal(r.low1,5e6/80000);
 for(let i=0;i<5;i++)assert.equal(read(m,6,late).count,500);
 const gap=batch(8,8,[8000]);r=read(m,8,[gap]);
 assert.equal(r.count,501);assert.equal(r.hist.at(-2),null);
 // No frames from a partial batch, a paused interval, a lost connection or a hidden page.
 m.command('measure',t0+8100);
 assert.equal(read(m,9,[batch(9,9,flat)]).count,501);
 m.command('measure',t0+9200);
 assert.equal(read(m,10,[batch(10,10,flat)]).count,501);
 assert.equal(read(m,11,[batch(11,11,flat)]).count,601);
 m.leave();
 assert.equal(read(m,14,[12,13,14].map(s=>batch(s,s,flat))).count,601);
 assert.equal(read(m,15,[batch(15,15,flat)]).count,701);
 assert.equal(read(m,16,[],{status:'no_frames'}).count,701);
 assert.equal(read(m,17,[batch(17,17,flat)]).count,701);
 assert.equal(read(m,18,[batch(18,18,flat)]).count,801);
 r=read(m,19,[batch(19,19,flat)],{updatedAt:t0+1000});
 assert.equal(r.status,'stale');assert.equal(r.count,801);
 assert.equal(read(m,30,[batch(30,30,flat)]).count,801);
 for(const invalid of [[],[NaN],[0],[-4],[1,2.5],[null],[Number.MAX_SAFE_INTEGER,20]]){
  r=read(m,31,[batch(31,31,invalid)]);assert.equal(r.count,801);
 }
 // A session rollover with the same PID retires the prior run, even if old data reappears.
 const alt={session:'b'};
 r=read(m,32,[batch(0,32,flat)],alt);assert.equal(r.count,0);assert.equal(r.state,'idle');
 m.command('measure',t0+32000);
 r=read(m,33,[batch(1,33,flat)],alt);assert.equal(r.count,100);
 r=read(m,34,[batch(34,34,flat)]);assert.equal(r.status,'stale');assert.equal(r.count,100);
 r=read(m,35,[batch(2,35,flat)],alt);assert.equal(r.count,100);
 r=read(m,36,[batch(3,36,flat)],{...alt,pid:101,app:'Beta.exe'});
 assert.equal(r.count,0);assert.equal(r.state,'idle');
 // Interrupted CSV delivery must not clear the previous minute or bridge a gap.
 const interrupted=frameMeter();
 read(interrupted,0,[base]);interrupted.command('measure',t0);
 read(interrupted,1,[batch(1,1,flat)]);
 read(interrupted,2,[],{status:'no_frames'});
 const continued=read(interrupted,3,[batch(2,3,flat)]);
 assert.deepEqual(continued.hist,[100,100,null,100]);
 assert.equal(continued.count,100);
 const ended=read(interrupted,4,[],{status:'waiting',pid:null,app:null,session:null});
 assert.equal(ended.state,'idle');assert.equal(ended.count,0);
 // Compare every step of a longer measurement to an independent, full sort.
 const n=frameMeter();read(n,0,[base]);n.command('measure',t0);
 const all=[],meanFps=a=>a.length?a.length*1e6/a.reduce((acc,v)=>acc+v,0):null;
 for(let i=1;i<=95;i++){
  const us=Array.from({length:100},(_,j)=>(j===21&&i%3===0)?30000+i:2000+((i*313+j*137)%7100));
  all.push(...us);
  r=read(n,i,[batch(i,i,us)]);
  const sorted=all.slice().sort((a,b)=>b-a);
  assert.equal(r.avg,meanFps(all));
  assert.equal(r.low1,meanFps(sorted.slice(0,Math.floor(all.length/100))));
  assert.equal(r.low01,meanFps(sorted.slice(0,Math.floor(all.length/1000))));
  assert.equal(r.count,all.length);
  assert(r.histAt.every(t=>t>=t0+(i-60)*1000));
 }
 n.command('new',t0+95500);
 r=read(n,96,[batch(96,96,flat)]);assert.equal(r.count,0);assert.equal(r.avg,null);
 console.log('PASS 9,500 exact frame intervals, thresholds, replay, missed batches, inactive boundaries, process/session switches and reset');
})().catch(e=>{console.error(e);process.exitCode=1});
