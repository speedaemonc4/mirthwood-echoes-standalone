// Node 22+, disposable local standalone fixture only. No provider or game required.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { once } from 'node:events';
const port=Number(process.argv[2]);
assert(Number.isInteger(port) && port>1024 && port<65536 && port!==17841);
const host='127.0.0.1:'+port;
const api='http://'+host+'/api/';
const url='ws://'+host+'/api/voices/live';
const timeout=setTimeout(()=>{throw new Error('speech timeout');},60000);
const voices=await (await fetch(api+'voices')).json();
assert(voices.settings.enabled);
const voice=voices.cast[0].id;
const text='The rain has stopped. *I smile.* The river is rising.';
const connect=async()=>{
    const ws=new WebSocket(url,'echoes.speech.v1');
    ws.binaryType='arraybuffer';
    await once(ws,'open');
    assert.equal(ws.protocol,'echoes.speech.v1');
    return ws;
};
const ws=await connect();
const run=(words,expected)=>new Promise((resolve,reject)=>{
    const id=randomUUID().replaceAll('-','');
    const start=performance.now(),times=[];
    let end=0;
    ws.onclose=()=>reject(new Error('Socket closed early'));
    ws.onmessage=({data})=>{
        try {
            if(typeof data==='string'){
                assert.equal(data,id);
                assert.equal(times.length,expected.length);
                ws.onclose=null;
                resolve(times);
                return;
            }
            const raw=Buffer.from(data);
            const offset=4+raw.readUInt32LE();
            const meta=JSON.parse(raw.toString('utf8',4,offset));
            assert.equal(meta.id,id);
            assert.equal(meta.index,times.length);
            assert(meta.start>=end && meta.end>meta.start && meta.end<=words.length);
            end=meta.end;
            assert.equal(meta.narrated,expected[meta.index]);
            assert.equal(meta.voice,meta.narrated?'narrator':voice);
            assert(meta.cues.length>0 && meta.cues.every(c=>c.end>meta.start && c.end<=end));
            assert.equal(raw.toString('ascii',offset,offset+4),'RIFF');
            assert.equal(raw.length-offset,8+raw.readUInt32LE(offset+4));
            times.push(Math.round(performance.now()-start));
        } catch(error){reject(error);}
    };
    ws.send(JSON.stringify({id,voice,text:words}));
});
const first=await run(text,[false,true,false]);
const second=await run('Good morning.',[false]);
const third=await run(text,[false,true,false]);
ws.close();
const start=performance.now();
const legacy=await fetch(api+'voices/speech',{method:'POST',headers:{'Content-Type':'application/json'},
    body:JSON.stringify({voice,text})});
assert.equal(legacy.status,200);
assert.deepEqual((await legacy.json()).map(part=>part.narrated),[false,true,false]);
const httpMs=Math.round(performance.now()-start);
const cancel=await connect();
cancel.send(JSON.stringify({id:randomUUID().replaceAll('-',''),voice,text}));
cancel.close();
assert.equal((await fetch(api+'voices/live')).status,400);
assert.equal((await fetch(api+'voices/live',{headers:{Origin:'https://example.invalid'}})).status,403);
clearTimeout(timeout);
console.log(JSON.stringify({first,second,third,httpMs}));
