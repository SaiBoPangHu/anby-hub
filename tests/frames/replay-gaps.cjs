// node tests/frames/replay-gaps.cjs [path/to/batches.csv]
// Replay timestamped frame intervals locally. No device, service or game needed.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const www=path.join(__dirname,'../../upstream/android/app/src/main/assets/www');
const moduleCode=fs.readFileSync(path.join(www,'a35-frames.js'));
const batch=(seq,at,us=Array(100).fill(10000))=>({seq,at,us});
const packet=(b,overrides={})=>({session:'test',pid:17,app:'Test.exe',status:'ok',
  source:'presentmon',updatedAt:b.at,batches:[b],...overrides});
(async()=>{
  const {frameMeter}=await import('data:text/javascript;base64,'+moduleCode.toString('base64'));
  const t=1700000000000,seed=batch(0,t),one=batch(1,t+1000);
  const begin=()=>{
    const m=frameMeter();
    m.read(packet(seed),t);m.command('measure',t);m.read(packet(one),one.at);
    return m;
  };
  const m=begin();
  const held=m.read(packet(one),t+2100);
  assert.deepEqual(held.histAt,[t,t+1000]);
  assert.equal(held.count,100);assert.equal(held.fps,100);
  const catchup=batch(2,t+3020,Array(200).fill(10000));
  const next=m.read(packet(catchup),catchup.at);
  assert.deepEqual(next.hist,[100,100,100]);assert.equal(next.count,300);
  const expired=m.read(packet(catchup),catchup.at+2501);
  assert.equal(expired.status,'stale');assert.equal(expired.ready,false);
  assert.equal(expired.fps,undefined);assert.deepEqual(expired.hist,next.hist);
  const delayed=m.read(packet(batch(3,t+5040)),t+5600);
  assert.deepEqual(delayed.hist,[100,100,100,100]);assert.equal(delayed.count,400);
  const stalled=begin();
  const empty=stalled.read(packet(one,{status:'no_frames',batches:[]}),t+2000);
  assert.equal(empty.ready,false);assert.equal(empty.count,100);
  assert.deepEqual(empty.hist,[100,100]);
  const covered=stalled.read(packet(catchup),catchup.at);
  assert.deepEqual(covered.hist,[100,100,100]);assert.equal(covered.count,300);
  const longer=stalled.read(packet(batch(3,t+6100)),t+6100);
  assert.deepEqual(longer.hist,[100,100,100,null,100]);
  // The first packet after leaving the page may be a duplicate. Keep the
  // boundary until the first unseen sequence, even for a short interruption.
  const hidden=begin();hidden.leave();
  hidden.read(packet(one),t+1500);
  const returned=hidden.read(packet(batch(2,t+2000)),t+2000);
  assert.deepEqual(returned.hist,[100,100,null,100]);assert.equal(returned.count,100);
  const reset=hidden.read(packet(seed,{session:'next',pid:18}),t+2000);
  assert.equal(reset.state,'idle');assert.equal(reset.count,0);assert.deepEqual(reset.hist,[100]);
  // Rounding once on the raw rate avoids the old 58.47 -> 58.5 -> 59 case.
  const rounded=frameMeter().read(packet(batch(1,t,[17102]),{fps:58.5}),t);
  assert.equal(Math.round(rounded.fps),58);
  console.log('PASS short gaps, delayed repeats, expiration, no duplicate samples, hidden page, new session and raw rounding');
  if(!process.argv[2])return;
  const rows=fs.readFileSync(process.argv[2],'utf8').trim().split(/\r?\n/).slice(1);
  const meter=frameMeter();
  let last,session,window=[],beginAt,frames=0,count=0,totalUs=0,heldReads=0,breaks=0;
  for(const row of rows){
    const [,run,at,seq,values]=row.split(',');
    const b=batch(+seq,+at,values.split(' ').map(Number));
    if(session!==run){session=run;window=[];last=null;count=totalUs=0;beginAt=b.at;}
    if(last&&b.seq===last.seq+1&&b.at-last.at>1500&&b.at-last.at<=2500){
      const replay=meter.read(packet(last,{session,batches:window}),last.at+1000);
      assert.equal(replay.histAt.at(-1),last.at);assert.equal(replay.count,count);
      heldReads++;
    }
    window=[...window,b].slice(-4);
    const state=meter.read(packet(b,{session,batches:window}),b.at);
    const elapsed=b.us.reduce((a,v)=>a+v,0);
    assert.equal(state.fps,1e6*b.us.length/elapsed);
    if(!last)meter.command('measure',b.at);
    else if(b.at-elapsed/1000>=beginAt){
      count+=b.us.length;totalUs+=elapsed;
    }
    assert.equal(state.count,count);
    if(count)assert.equal(state.avg,1e6*count/totalUs);
    if(last&&b.seq===last.seq+1&&b.at-last.at<=2500&&state.hist.at(-2)===null)breaks++;
    frames+=b.us.length;last=b;
  }
  assert.ok(rows.length&&frames);assert.equal(breaks,0);
  console.log('PASS replay',JSON.stringify({batches:rows.length,frames,heldReads,unwarrantedBreaks:breaks}));
})().catch(e=>{console.error(e);process.exitCode=1});
