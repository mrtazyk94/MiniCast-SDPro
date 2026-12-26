// Exercise the actual embedded board editor with fake DOM, pointer events and clock.
const assert=require('node:assert/strict'),fs=require('node:fs');
const html=fs.readFileSync(__dirname+'/../web/index.html','utf8');
const js=html.slice(html.indexOf('const boards=(()=>'),html.indexOf('const sid=Array.from'));
const board=new Function('$','document','note','request','renderSources','confirm','ctx',
 'let {direct,firmware,linked,live,working,location}=ctx;'+
 'async function once(fn,id){working=true;boards.lock();try{await fn()}catch(e){note(id,e.message,true)}finally{working=false;boards.lock()}}'+js+
 ';return boards');
const paint=new Proxy({}, {get:()=>()=>{}});
function element(){
 return {children:[],value:'',selectedIndex:0,hidden:true,textContent:'',
  getContext:()=>paint,scrollIntoView(){this.scrolled=true},
  append(el){this.children.push(el)},replaceChildren(){this.children=[]},
  getBoundingClientRect:()=>({left:0,top:0,width:400,height:400}),setPointerCapture(){}}
}
function setup(direct=true,boards=true,mode='lan'){
 const nodes=Object.fromEntries([...html.matchAll(/ id="(b\w+)"/g)].map(a=>[a[1],element()]));
 const $=id=>nodes[id],calls=[];
 const clock={board:'none',enabled:false};
 let invalid=false,failed=false;
 async function request(path,body){
  const json=JSON.stringify(clock);
  calls.push([path,body]);
  if(path==='/api/select'){assert.equal(body,'pause');return {mode:'pause'}}
  assert.equal(path,'/api/board');
  if(failed)throw Error('No connection');
  if(invalid)return {board:'bad',enabled:true};
  if(body==='on'||body==='off')clock.enabled=body==='on';
  else if(body!=='get'){clock.board=body;clock.enabled=true}
  if(body==='get')assert.equal(JSON.stringify(clock),json);
  return {...clock}
 }
 const editor=board($,{createElement:element},(k,msg,bad)=>{$(k).textContent=msg;$(k).error=bad},request,
  s=>assert.equal(s.mode,'pause'),()=>true,{direct,firmware:{boards,mode},linked:true,live:false,working:false,location:{hash:'#board'}});
 return {$,editor,clock,calls,invalid(){invalid=true},failed(){failed=true}}
}
(async()=>{
 for(const args of [[false,true],[true,false],[true,true,'joining']]){
  const {editor,calls,$}=setup(...args);editor.reset();await editor.refresh();
  assert.equal(calls.length,0);assert.equal($('board').hidden,true)
 }
 const {$,editor,clock,calls,invalid}=setup();
 await editor.refresh();
 assert.deepEqual(calls,[['/api/board','get']]);assert.equal($('board').scrolled,true);
 assert.equal($('bKey').children.length,28);
 const full='1,ABCDEF,'+Array.from({length:16},(_,i)=>'00'+(i%4)+Math.floor(i/4)+'110BBCDEF').join(',');
 assert.equal(full.length,232);assert.equal(editor.decode(full).length,16);
 for(let i=0;i<28;i++){
  const key=String(i).padStart(2,'0');
  assert.equal(editor.decode('1,000000,'+key+'00442FFFFFF')[0][0],i)
 }
 for(const bad of [false,null,'','none',full+',0000110EEEEEE',full.replace('00','XX'),
       '1,AAAAAA,2800110BBBBBB','1,AAAAAA,0030220BBBBBB','1,AAAAAA,0000113BBBBBB',
       '1,AAAAAA,0000110bbbbbb','1,AAAAAA,0000110BBBBBB,1100110FFFFFF'])assert.equal(editor.decode(bad),undefined);
 const preset=n=>$('bPreset').onchange({target:{selectedIndex:n+1}});
 const event=(clientX,clientY)=>({clientX,clientY,isPrimary:true});
 const drag=(x,y,xx,yy)=>{
  $('bGrid').onpointerdown(event(x,y));$('bGrid').onpointerup(event(xx,yy));
  assert.ok(editor.decode(editor.pack()));
 };
 const check=()=>editor.decode(editor.pack());
 for(let n=0;n<4;n++){preset(n);assert.ok(check())}
 preset(0);
 const first=editor.pack();
 assert.equal(first,'1,0A1521,1400311BAFFEA,15301108ED3FF,200122078CEFF,162122281F4C3,0003110FFBD72,0213110FF9DA4,03231108BD7FF,0433110C6A4FF');
 drag(50,50,350,50);
 assert.deepEqual(check()[0].slice(1,5),[3,0,1,1]);
 $('bUndo').onclick();assert.equal(editor.pack(),first);
 drag(294,96,145,65);assert.equal(check()[0][3],2);
 drag(245,50,245,50);assert.equal(check().length,9);
 $('bDel').onclick();assert.equal(check().length,8);
 $('bAdd').onclick();assert.equal(check().length,9);
 drag(55,144,55,144);$('bAdd').onclick();assert.equal(check().length,10);
 $('bKey').onchange({target:{value:'14'}});
 $('bColor').onchange({target:{value:'#1a2b3c'}});
 $('bStyle').onchange({target:{selectedIndex:1}});
 $('bBg').onchange({target:{value:'#112233'}});
 assert.equal(check()[9][0],14);assert.equal(check()[9][6],'1A2B3C');assert.equal(check()[9][5],1);
 assert.ok(editor.pack().startsWith('1,112233,'));
 assert.ok(editor.dirty());await editor.refresh();assert.equal(calls.length,1);
 await $('bSave').onclick();assert.equal(clock.board,editor.pack());assert.ok(clock.enabled);
 assert.equal(calls.length,2);assert.equal($('bNotice').hidden,false);
 const snapshot=clock.board;
 await $('bSwitch').onclick();assert.equal(clock.board,snapshot);assert.equal(clock.enabled,false);
 await $('bSwitch').onclick();assert.ok(clock.enabled);
 assert.ok(!calls.some(c=>c[0]==='/api/select'));
 await $('bShow').onclick();assert.deepEqual(calls.at(-1),['/api/select','pause']);
 preset(1);await $('bShow').onclick();
 assert.equal(clock.board,editor.pack());
 assert.deepEqual(calls.slice(-2),[['/api/board',editor.pack()],['/api/select','pause']]);
 invalid();preset(2);await $('bShow').onclick();
 assert.equal(calls.at(-1)[0],'/api/board');assert.ok($('bMsg').error);assert.ok(editor.dirty());
 const test=setup();test.failed();await test.editor.refresh();
 assert.ok(test.$('bEdit').disabled);assert.ok(test.$('bMsg').error);
 console.log('PASS standalone web editor, strict wire, gestures, 28 keys, presets, save/enable/pause and errors')
})().catch(error=>{console.error(error);process.exitCode=1})
