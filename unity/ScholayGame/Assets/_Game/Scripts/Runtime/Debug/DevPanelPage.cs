#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace ScholayGame
{
    /// Legacy HTTP view for local tools that connect to DevServer.
    /// Written without double quotes so it can live in a C# verbatim string.
    // CSS ID selectors start with * so the C# preprocessor skips them in release builds.
    public static class DevPanelPage
    {
        public const string Html = @"<!doctype html>
<html lang='zh-CN'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>开发者面板</title>
<style>
:root{--bg:#10231d;--panel:#173129;--line:#2b4a3f;--ink:#e9f2ec;--dim:#93ab9f;--accent:#ffc174;--on:#7fe0c8;--bad:#ff8a73}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--ink);font:14px/1.45 -apple-system,'PingFang SC','Hiragino Sans GB',sans-serif}
header{position:sticky;top:0;z-index:2;background:#0c1b16;border-bottom:1px solid var(--line);padding:10px 14px;display:flex;gap:14px;align-items:center;flex-wrap:wrap}
header h1{font-size:16px;margin:0;color:var(--accent)}
*#conn{font-size:12px;padding:2px 8px;border-radius:10px;background:#244;color:var(--on)}
*#conn.off{background:#4a2420;color:var(--bad)}
*#live{color:var(--dim);font-size:12px;flex:1;min-width:240px}
main{padding:12px 14px;display:grid;grid-template-columns:repeat(auto-fill,minmax(330px,1fr));gap:12px}
section{background:var(--panel);border:1px solid var(--line);border-radius:10px;padding:12px}
section.wide{grid-column:1/-1}
h2{font-size:14px;margin:0 0 8px;color:var(--accent)}
.row{display:flex;flex-wrap:wrap;gap:6px;margin:4px 0}
button{background:#22433a;color:var(--ink);border:1px solid #345c50;border-radius:7px;padding:6px 10px;font:inherit;cursor:pointer}
button:hover{background:#2b564a}
button.on{background:var(--on);color:#0c1b16;border-color:var(--on);font-weight:600}
button.small{padding:3px 7px;font-size:12px}
.kv{display:grid;grid-template-columns:auto 1fr;gap:2px 10px;font-size:13px}
.kv span:nth-child(odd){color:var(--dim)}
.hint{color:var(--dim);font-size:12px;margin:4px 0}
.item{display:flex;gap:8px;align-items:flex-start;margin:4px 0}
.item button{flex:none;min-width:96px}
.item .desc{color:var(--dim);font-size:12px;padding-top:4px}
.slots{display:grid;grid-template-columns:repeat(10,1fr);gap:4px}
.slot{background:#0f211b;border:1px solid var(--line);border-radius:6px;min-height:44px;padding:2px 4px;font-size:11px}
.slot b{color:var(--dim);font-weight:400}
.tabs{display:flex;flex-wrap:wrap;gap:6px;margin-bottom:8px}
.param{display:grid;grid-template-columns:170px 1fr 64px 30px;gap:8px;align-items:center;margin:3px 0}
.param label.changed{color:var(--accent)}
.param input{width:100%}
.param .val{text-align:right;font-variant-numeric:tabular-nums}
*#toast{position:fixed;right:14px;bottom:14px;background:#0c1b16;border:1px solid var(--accent);color:var(--ink);padding:8px 12px;border-radius:8px;opacity:0;transition:opacity .2s;max-width:60vw}
*#toast.show{opacity:1}
</style></head><body>
<header><h1>开发者面板</h1><span id='conn'>连接中…</span><span id='live'></span></header>
<main>
<section><h2>状态</h2><div class='kv' id='state'></div><div class='hint' id='kit'></div>
<h2 style='margin-top:10px'>技能（游戏里 U 页 + 1-0）</h2><div id='skills'></div>
<h2 style='margin-top:10px'>巴克 · 变身测试</h2>
<div class='row'><button onclick='act(`rage`)'>怒气满</button><button data-flag='ragelock' onclick='act(`ragelock`)'>怒气锁满</button><button onclick='act(`vajra`)'>直接进金刚</button></div>
<div class='hint'>不在巴克时会先切到巴克。怒气锁满：普通状态下怒气一直是满的，可以反复按技能 1 变身。</div></section>
<section><h2>开关</h2>
<div class='row'>
<button data-flag='hitboxes' onclick='act(`hitboxes`)'>判定框 F2</button>
<button data-flag='god' onclick='act(`god`)'>无敌 F6</button>
<button data-flag='ammo' onclick='act(`ammo`)'>无限子弹 F7</button>
<button data-flag='nocd' onclick='act(`nocd`)'>技能无冷却</button>
<button data-flag='keys' onclick='act(`keys`)'>按键显示 F9</button>
<button data-flag='freeze' onclick='act(`freeze`)'>怪物冻结</button>
</div>
<div class='hint'>判定框：黄带＝子弹能打中的深度范围；绿框＝打得中的怪；灰框＝打不中；橙/红框＝怪的攻击范围；紫框＝近身范围；蓝虚线＝下一发跳射落点；白框＝子弹。</div>
<h2 style='margin-top:10px'>时间</h2>
<div class='row' id='speeds'></div>
<div class='row'><button id='pause' onclick='act(`pause`)'>暂停 F4</button><button onclick='act(`step`)'>前进一帧 F5</button><button onclick='act(`fullscreen`)'>全屏 / 窗口 F10</button></div>
</section>
<section><h2>战役</h2>
<div class='row'>跳到 <select id='cycle'><option value=''>沿用当前周目</option><option value='1'>一周目</option><option value='2'>二周目</option><option value='3'>三周目</option></select><span class='hint'>换了周目，局内技能和资源从头算</span></div>
<div class='row'><button onclick='act(`campaignskip`)'>跳过这个房间</button><button onclick='act(`campaign`,cyc({v:0}))'>回据点</button><button onclick='act(`campaignreset`)'>清空存档</button></div>
<div class='row'><button onclick='act(`campaign`,cyc({v:1}))'>第 1 章</button><button onclick='act(`campaign`,cyc({v:2}))'>第 2 章</button><button onclick='act(`campaign`,cyc({v:3}))'>第 3 章</button><button onclick='act(`campaign`,cyc({v:4}))'>第 4 章</button><button onclick='act(`campaign`,cyc({v:5}))'>第 5 章</button><button onclick='act(`campaign`,cyc({v:6}))'>第 6 章</button></div>
<div class='row'><button onclick='act(`campaign`,{v:7,k:1})'>一周目终战</button><button onclick='act(`campaign`,{v:7,k:2})'>二周目终战</button><button onclick='act(`campaign`,{v:7,k:3})'>三周目终战</button><button onclick='act(`campaign`,{v:8,k:3})'>隐藏战</button></div>
<div class='hint'>每章：普通房 → 精英房 →（第 1 章一周目有趣味关）→ 关底 Boss（池内随机）。通关一章回据点看记忆碎片。</div>
</section>
<section><h2>角色 · 刷怪</h2>
<div class='row' id='chars'></div>
<div class='row'><button onclick='act(`spawn1`)'>面前刷 1 只 F8</button><button onclick='act(`spawn3`)'>刷 3 只</button><button onclick='act(`tough`)'>刷 1 只双索牵引机甲</button><button onclick='act(`killall`)'>清掉全部怪</button></div>
<div class='row'><button onclick='act(`boss`)'>召唤 Boss：王子</button><button data-flag='endless' onclick='act(`endless`)'>无尽刷怪</button></div>
<div class='hint'>无尽刷怪：场上小怪少于设定数量时，每隔一会在你两侧屏幕外补一只（持盾机甲为主，三成是双索牵引机甲）。数量和间隔在下面「怪物」数值里调。Boss：单次受击不硬直，打空黄色的破防条会倒地 1.6 秒；红色长条是冲撞预警，橙色圆圈是震地预警；半血后变快。</div>
<div class='row'><button onclick='act(`heal`)'>回满血</button><button onclick='act(`refill`)'>补满子弹</button></div>
<h2 style='margin-top:10px'>给所有怪上状态</h2><div class='row' id='statuses'></div>
</section>
<section><h2>经费 · 试剂</h2>
<div class='row'><span id='money'></span></div>
<div class='row'><button onclick='act(`currency`,{v:100})'>+100 经费</button></div>
<div class='slots' id='slots'></div>
<div id='reagents'></div>
</section>
<section><h2>器械</h2><div class='hint' id='owned'></div><div id='treasures'></div><div class='row'><button onclick='act(`cleartreasures`)'>清空器械</button></div></section>

<section class='wide'><h2>调参（拖动立即生效）</h2>
<div class='row'><button onclick='act(`save`)'>保存（下次启动生效，正式版也带上）</button><button onclick='act(`resetgroup`,{v:curGroup})'>恢复这一组默认</button><button onclick='act(`resetall`)'>全部恢复默认</button><button onclick='act(`reload`)'>重新读取已保存</button></div>
<div class='hint' id='tinfo'></div>
<div class='tabs' id='groups'></div>
<div id='params'></div>
</section>
</main>
<div id='toast'></div>
<script>
const $=s=>document.querySelector(s);
let st=null,tuning=null,curGroup=null,timer=null;
function toast(m){const t=$('#toast');t.textContent=m;t.classList.add('show');clearTimeout(t._h);t._h=setTimeout(()=>t.classList.remove('show'),2200);}
async function api(p){const r=await fetch(p,{cache:'no-store'});return r.json();}
async function act(a,extra){let u='/api/do?a='+a;if(extra)for(const k in extra)u+='&'+k+'='+encodeURIComponent(extra[k]);
 try{const r=await api(u);if(!r.ok&&r.msg)toast(r.msg);else if(r.ok&&r.msg&&(a==='save'||a==='reload'))toast(r.msg);}catch(e){toast('游戏没响应');}
 refresh();if(a.startsWith('reset')||a==='reload'||a==='save')loadTuning();}
function cyc(o){const c=$('#cycle').value;if(c)o.k=c;return o;}
function esc(s){return String(s??'').replace(/[&<>']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','\u0027':'&#39;'}[c]));}
function render(){
 const p=st.player||{};
 $('#live').textContent=`帧率 ${Math.round(st.fps)} · 速度 ${st.paused?'暂停':st.speed+'x'} · 怪物 ${st.enemies} · 数值来源 ${st.tuningSource}（已改 ${st.tuningChanged} 项）`;
 const kv=[['角色',`${p.name??'-'} · ${p.weapon??''}`],['状态',p.state],['生命',`${p.hp}/${p.maxHp}`],['弹药',p.maxAmmo>0?`${p.ammo}/${p.maxAmmo}`:'无限'],
  ['深度 / 高度',`${(+p.depth).toFixed(2)} / ${(+p.height).toFixed(2)}`],['朝向',p.facing>0?'右':'左'],['本跳已射',`${p.airShots}/${p.maxAirShots}`],['形态',p.form??'无']];
 if(p.stats)for(const k in p.stats){const v=p.stats[k];if(Math.abs(v-1)>1e-4&&!(k==='暴击率'&&v===0)&&!(k==='生命上限'))kv.push([k,'×'+v]);}
 $('#state').innerHTML=kv.map(([k,v])=>`<span>${esc(k)}</span><span>${esc(v)}</span>`).join('');
 $('#kit').textContent=p.kit?('特色：'+p.kit):'';
 $('#skills').innerHTML=(p.skills||[]).map((s,i)=>`<div class='item'><button onclick='act(&#96;skill&#96;,{v:${i}})'>${i+1} ${esc(s.name)}${s.cd>0?' · '+s.cd.toFixed(1)+'s':''}</button><span class='desc'>${esc(s.why?s.why+'。':'')}${esc(s.desc)}（已用 ${s.uses} 次）</span></div>`).join('')||'<div class=hint>没有技能</div>';
 document.querySelectorAll('[data-flag]').forEach(b=>b.classList.toggle('on',!!st.flags[b.dataset.flag]));
 $('#pause').classList.toggle('on',st.paused);
 $('#speeds').innerHTML=[1,0.5,0.25,0.1].map(s=>`<button class='${st.speed==s?'on':''}' onclick='act(&#96;speed&#96;,{v:${s}})'>${s}x</button>`).join('');
 $('#chars').innerHTML=st.characters.map((n,i)=>`<button class='${p.index===i?'on':''}' onclick='act(&#96;switch&#96;,{v:${i}})'>${esc(n)}</button>`).join('');
 $('#statuses').innerHTML=st.statusList.map(s=>`<button class='small' onclick='act(&#96;status&#96;,{v:&#96;${s.id}&#96;})'>${esc(s.name)}</button>`).join('');
 const r=st.run||{treasures:[],reagents:[]};
 $('#money').textContent=`经费 ${r.currency??0}`+(r.dropped?` · 遗落 ${r.dropped}`:'');
 $('#slots').innerHTML=(r.reagents||[]).map((x,i)=>`<div class='slot'><b>${(i+1)%10}</b><br>${x?esc(x.name)+' ×'+x.count:''}</div>`).join('');
 $('#reagents').innerHTML=st.reagentList.map(it=>`<div class='item'><button onclick='act(&#96;reagent&#96;,{v:&#96;${it.id}&#96;})'>${esc(it.name)}</button><span class='desc'>${esc(it.desc)}</span></div>`).join('');
 $('#owned').textContent='已有：'+(r.treasures.length?r.treasures.join('、'):'无');
 $('#treasures').innerHTML=st.treasureList.map(it=>`<div class='item'><button onclick='act(&#96;treasure&#96;,{v:&#96;${it.id}&#96;})'>${esc(it.name)}</button><span class='desc'>${esc(it.desc)}</span></div>`).join('');
 if(tuning&&p.id&&!curGroup){curGroup=p.id;renderTuning();}
}
async function refresh(){try{st=await api('/api/state');$('#conn').textContent='已连接';$('#conn').classList.remove('off');render();}
 catch(e){$('#conn').textContent='游戏没在运行';$('#conn').classList.add('off');}}
async function loadTuning(){try{tuning=await api('/api/tuning');renderTuning();}catch(e){}}
function renderTuning(){
 if(!tuning)return;
 if(!curGroup)curGroup=(st&&st.player&&st.player.id)||tuning.groups[0].id;
 $('#tinfo').textContent=`数值来源：${tuning.source} · 已改 ${tuning.changed} 项（橙色的是和默认值不同的）`;
 $('#groups').innerHTML=tuning.groups.map(g=>`<button class='${g.id===curGroup?'on':''}' onclick='curGroup=&#96;${g.id}&#96;;renderTuning()'>${esc(g.title)}</button>`).join('');
 const g=tuning.groups.find(x=>x.id===curGroup);
 $('#params').innerHTML=(g?g.params:[]).map(p=>{const step=p.int?1:(p.max-p.min)/200;
  return `<div class='param'><label class='${p.changed?'changed':''}' title='默认 ${p.def}'>${esc(p.label)}</label>`+
   `<input type='range' min='${p.min}' max='${p.max}' step='${step}' value='${p.value}' data-key='${p.key}' data-int='${p.int}' data-def='${p.def}'>`+
   `<span class='val'>${fmt(p.value,p.int)}</span><button class='small' title='恢复默认' onclick='act(&#96;reset&#96;,{k:&#96;${p.key}&#96;})'>↺</button></div>`;}).join('');
 document.querySelectorAll('#params input').forEach(inp=>{inp.oninput=()=>{const v=+inp.value;inp.nextElementSibling.textContent=fmt(v,inp.dataset.int==='true');
  inp.previousElementSibling.classList.toggle('changed',Math.abs(v-(+inp.dataset.def))>1e-4);
  clearTimeout(inp._t);inp._t=setTimeout(()=>act('set',{k:inp.dataset.key,v}),120);};});
}
function fmt(v,isInt){return isInt?Math.round(v):(+v).toFixed(3).replace(/0+$/,'').replace(/\.$/,'');}
refresh();loadTuning();setInterval(refresh,400);
</script></body></html>";
    }
}
#endif
