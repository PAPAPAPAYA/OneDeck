
'use strict';
const NS='http://www.w3.org/2000/svg';
const POOL=81;
const P={winXp:1, lossXp:0.25, slope:0.5, endlessMult:1.5, packMode:'A', endless:false, tilt:5, shapeMode:'fix', esc:10, xpUp:'two', perfXp:true, bonusRoll:false};
function isFixMode(){ return P.shapeMode==='fix'||P.shapeMode==='fixw'; }
function shapeAt(r){
	if(P.shapeMode==='flat63') return [6,3];
	if(P.shapeMode==='flat64') return [6,4];
	if(isFixMode()) return [6,4];
	if(r<=3) return [3,2];
	if(r<=7) return [4,3];
	return P.shapeMode==='ramp63'?[6,3]:[6,4];
}
let TH=[], NEED=[], SIZES=[], N=29;

/* ---------- svg helpers ---------- */
function mk(tag,attrs,parent){
	const e=document.createElementNS(NS,tag);
	if(attrs) for(const k in attrs) e.setAttribute(k,attrs[k]);
	if(parent) parent.appendChild(e);
	return e;
}
function txt(e,s){ e.textContent=s; return e; }
function lin(d0,d1,r0,r1){
	const k=(r1-r0)/(d1-d0);
	return { f:v=>r0+(v-d0)*k, inv:px=>d0+(px-r0)/k };
}
function chartBox(id,h){
	const c=document.getElementById(id);
	const w=Math.max(300,c.clientWidth||c.getBoundingClientRect().width);
	c.innerHTML='';
	const svg=mk('svg',{viewBox:'0 0 '+w+' '+h,width:w,height:h,role:'img'},c);
	return {svg,w,h};
}
function frame(svg,m,w,h){ mk('rect',{x:m.l,y:m.t,width:w-m.l-m.r,height:h-m.t-m.b,fill:'none','class':'axline'},svg); }
function dline(svg,x,y1,y2,color,op){ mk('line',{x1:x,x2:x,y1:y1,y2:y2,stroke:color,'stroke-dasharray':'3 3','stroke-opacity':op==null?0.6:op},svg); }
function polyPath(pts){ return pts.map((p,i)=>(i?'L':'M')+p[0].toFixed(1)+' '+p[1].toFixed(1)).join(''); }
function stepPts(data,x,y){
	const pts=[];
	for(let i=0;i<data.length-1;i++){
		pts.push([x.f(data[i][0]),y.f(data[i][1])]);
		pts.push([x.f(data[i+1][0]),y.f(data[i][1])]);
	}
	const L=data[data.length-1];
	pts.push([x.f(L[0]),y.f(L[1])]);
	return pts;
}
function axBottom(svg,x,ticks,y0){
	mk('line',{x1:x.f(ticks[0]),x2:x.f(ticks[ticks.length-1]),y1:y0,y2:y0,'class':'axline'},svg);
	ticks.forEach(t=>{
		const px=x.f(t);
		mk('line',{x1:px,x2:px,y1:y0,y2:y0+5,'class':'axline'},svg);
		txt(mk('text',{x:px,y:y0+17,'text-anchor':'middle','class':'axtext'},svg),String(t));
	});
}
function axLeft(svg,y,ticks,x0){
	mk('line',{x1:x0,x2:x0,y1:y.f(ticks[0]),y2:y.f(ticks[ticks.length-1]),'class':'axline'},svg);
	ticks.forEach(t=>{
		const py=y.f(t);
		mk('line',{x1:x0-5,x2:x0,y1:py,y2:py,'class':'axline'},svg);
		txt(mk('text',{x:x0-8,y:py+4,'text-anchor':'end','class':'axtext'},svg),String(t));
	});
}
function axTitle(svg,x,y,s,anchor){ txt(mk('text',{x:x,y:y,'text-anchor':anchor||'start','class':'axtext'},svg),s); }
function pickTicks(n){
	const step=n>32?10:5, t=[1];
	for(let v=step;v<n;v+=step) t.push(v);
	if(n-t[t.length-1]<2) t.pop();
	t.push(n);
	return t.filter((v,i,a)=>a.indexOf(v)===i);
}

/* ---------- tooltip ---------- */
const tip=document.getElementById('tooltip');
function showTip(html,cx,cy){
	tip.innerHTML=html;
	tip.style.opacity='1';
	const tw=tip.offsetWidth, th=tip.offsetHeight;
	let x=cx+14, y=cy-12;
	if(x+tw>window.innerWidth-8) x=cx-tw-14;
	if(y+th>window.innerHeight-8) y=window.innerHeight-th-8;
	if(y<4) y=4;
	tip.style.left=x+'px'; tip.style.top=y+'px';
}
function hideTip(){ tip.style.opacity='0'; }
function bindTips(scope){
	(scope||document).querySelectorAll('[data-tip]').forEach(el=>{
		el.addEventListener('pointerenter',e=>showTip(el.getAttribute('data-tip'),e.clientX,e.clientY));
		el.addEventListener('pointerleave',hideTip);
	});
}

/* ---------- economy model ---------- */
function rebuildEconomy(){
	N = (P.packMode==='A' ? 29 : (P.packMode==='B' ? 27 : 41)) + (P.xpUp==='two' ? 2 : 0);
	SIZES=[];
	for(let n=1;n<=N;n++) SIZES.push(P.packMode==='A' ? (n<=5?2:3) : (P.packMode==='B'?3:2));
	TH=[]; NEED=[]; let t=0;
	for(let n=1;n<=N;n++){
		const need=1+Math.floor(P.slope*(n-1));
		t+=need; TH.push(t); NEED.push(need);
	}
}
function mulberry32(a){
	return function(){
		a|=0; a=a+0x6D2B79F5|0;
		let t=Math.imul(a^(a>>>15),1|a);
		t=(t+Math.imul(t^(t>>>7),61|t))^t;
		return ((t^(t>>>14))>>>0)/4294967296;
	};
}
function runBattles(p,run,rnd,endless){
	let wins=0, losses=0, xp=0;
	const sh=shapeAt(run), wN=sh[0], lC=sh[1];
	const isFix=isFixMode();
	const fixB=isFix?(run<=3?4:(P.shapeMode==='fixw'?(run<=7?8:12):(run<=7?7:10))):0;
	const fullW=isFix?(run<=3?2:run<=7?4:6):wN;
	const wMult=(P.xpUp==='two')?(run>=16?2:run>=10?1.5:1):1;
	if(isFix){
		let curP=p, tail=0;
		for(let c=0;c<fixB;c++){
			if(rnd()<curP){wins++;xp+=P.winXp*wMult;} else {losses++;xp+=P.lossXp;}
			if(wins>=fullW){ tail++; if(tail>1) curP=Math.max(0.2,curP-P.esc/100); }
		}
	}else{
		while(wins<wN && losses<lC){ if(rnd()<p){wins++;xp+=P.winXp*wMult;} else {losses++;xp+=P.lossXp;} }
		if(endless && wins>=wN && wN>=6){
			let cur=p;
			while(losses<lC){
				if(rnd()<cur){wins++;xp+=P.winXp*P.endlessMult*wMult;}
				else {losses++;xp+=P.lossXp;}
				cur=Math.max(0.2,cur-P.esc/100);
			}
		}
	}
	if(P.perfXp) xp*=(isFix?(wins>=fullW+2?2:wins>=fullW?1:0.5):(wins>=fullW?2:0.5));
	return {xp, wins, fullW};
}
function simulate(){
	const TRIALS=1200, MAXRUNS=100;
	const tl=P.tilt/100, eff=p=>Math.min(0.95,p+tl);
	const lbl=(base,effP,suffix)=>(base*100)+(P.tilt>0?'→'+Math.round(effP*100):'')+'% '+suffix;
	const scen=[0.5,0.6,0.7].map(v=>({p:eff(v),label:lbl(v,eff(v),'停')}));
	if(P.endless && !isFixMode()) scen.push({p:eff(0.6),label:lbl(0.6,eff(0.6),'无尽'),endless:true},
		{p:eff(0.7),label:lbl(0.7,eff(0.7),'无尽'),endless:true});
	const rows = scen.map(s=>{
		const rnd=mulberry32(20261205);
		const grads=[]; const runSum={}, runCnt={};
		let ends=0, noPack=0, firstSum=0, mid0=0, mid1=0, mid2=0;
		for(let t=0;t<TRIALS;t++){
			let bank=0, next=1, cards=0, run=0, costDebt=0;
			const grantsByRun=[];
			while(run<MAXRUNS && cards<POOL){
				run++;
				const rb=runBattles(s.p,run,rnd,s.endless);
				bank+=rb.xp;
				let bankGrants=0;
				while(next<=N && bank>=TH[next-1]){ bankGrants++; next++; }
				const owed=costDebt+((P.xpUp==='two'&&(run===10||run===16))?1:0);
				const taken=Math.min(owed,bankGrants);
				costDebt=owed-taken;
				const granted=bankGrants-taken;
				for(let k=next-granted;k<next;k++) cards=Math.min(POOL,cards+SIZES[k-1]);
				let bonus=0;
				if(P.bonusRoll){
					for(let i=rb.wins-rb.fullW;i>0;i--) if(rnd()<0.4) bonus++;
				}
				for(let i=0;i<bonus;i++) cards=Math.min(POOL,cards+SIZES[Math.min(next-1,SIZES.length-1)]);
				ends++; if(granted+bonus===0) noPack++;
				runSum[run]=(runSum[run]||0)+(granted+bonus);
				runCnt[run]=(runCnt[run]||0)+1;
				if(run===1) firstSum+=granted+bonus;
				grantsByRun.push(granted+bonus);
			}
			for(let r=12;r<grantsByRun.length;r++){
				const g=grantsByRun[r];
				if(g===0) mid0++; else if(g===1) mid1++; else mid2++;
			}
			grads.push(run);
		}
		grads.sort((a,b)=>a-b);
		const q=qv=>grads[Math.min(grads.length-1,Math.floor(qv*(grads.length-1)))];
		const means=[];
		for(let r=1;r<=32;r++){ if(runCnt[r]) means.push(runSum[r]/runCnt[r]); else break; }
		const midN=mid0+mid1+mid2;
		return {
			label:s.label,
			p10:q(0.1), med:q(0.5), p90:q(0.9),
			nopack:Math.round(noPack/ends*100),
			means, firstRun:firstSum/TRIALS,
			mid:midN?{zero:Math.round(mid0/midN*100),one:Math.round(mid1/midN*100),two:100-Math.round(mid0/midN*100)-Math.round(mid1/midN*100)}:null
		};
	});
	const bandMeans=p=>{
		const rnd=mulberry32(20261205);
		const runSum={}, runCnt={};
		for(let t=0;t<TRIALS;t++){
			let bank=0, next=1, cards=0, run=0, costDebt=0;
			while(run<MAXRUNS && cards<POOL){
				run++;
				bank+=runBattles(p,run,rnd,false).xp;
				let bankGrants=0;
				while(next<=N && bank>=TH[next-1]){ bankGrants++; next++; }
				const owed=costDebt+((P.xpUp==='two'&&(run===10||run===16))?1:0);
				const taken=Math.min(owed,bankGrants);
				costDebt=owed-taken;
				const granted=bankGrants-taken;
				for(let k=next-granted;k<next;k++) cards=Math.min(POOL,cards+SIZES[k-1]);
				runSum[run]=(runSum[run]||0)+granted;
				runCnt[run]=(runCnt[run]||0)+1;
			}
		}
		const means=[];
		for(let r=1;r<=32;r++){ if(runCnt[r]) means.push(runSum[r]/runCnt[r]); else break; }
		return means;
	};
	const s60p=scen[1].p, pLo=Math.max(0.05,s60p-0.10), pHi=Math.min(0.95,s60p+0.10);
	const pace={low:bandMeans(pLo), high:bandMeans(pHi), pLo, pHi};
	return {rows, stop60:rows[1], pace};
}

/* ---------- chart 1: G ladder ---------- */
const SLOT=[[0,2],[4,3],[8,4],[32,4]];
const CEIL=[[0,10],[4,11],[6,12],[10,13],[20,14],[32,14]];
const MILE=[
	{g:1, text:'定向解锁 — 10 种定向包上线;p 基础 0.75(首局结算页即可选)'},
	{g:2, text:'金包上线 — 常规容量、保底 1 张 Rare(全池野卡)'},
	{g:4, text:'卡位 2→3;卡组上限 10→11;局制 3/2→4/3(提案)'},
	{g:6, text:'卡组上限 →12'},
	{g:8, text:'卡位 3→4;敌卡组包上线(需先存敌卡组;存敌卡组 G1 起可用);局制 4/3→6/4(提案)'},
	{g:10, text:'卡组上限 →13'},
	{g:20, text:'卡组上限 →14(G20 双选已删,领取走经验条)'}
];
function drawLadder(grad){
	const B=chartBox('chart-ladder',240);
	const m={t:34,r:14,b:32,l:36};
	const x=lin(0,32,m.l,B.w-m.r), y=lin(0,15.5,B.h-m.b,m.t);
	if(grad){
		mk('rect',{x:x.f(grad.p10),y:m.t,width:x.f(grad.p90)-x.f(grad.p10),height:B.h-m.t-m.b,fill:'var(--s1)','fill-opacity':0.09},B.svg);
		txt(mk('text',{x:x.f(Math.min(Math.max((grad.p10+grad.p90)/2,21),31)),y:B.h-m.b-6,'text-anchor':'middle','class':'axtext'},B.svg),'毕业窗口(本页模拟) '+grad.p10+'–'+grad.p90);
	}
	frame(B.svg,m,B.w,B.h);
	const seg=(a,b,val,v,above)=>{
		txt(mk('text',{x:x.f((a+b)/2),y:above?y.f(v)-6:y.f(v)+14,'text-anchor':'middle','class':'svglbl'},B.svg),String(val));
	};
	seg(0,4,2,2,false); seg(4,8,3,3,false); seg(8,14,4,4,false);
	seg(0,4,10,10,true); seg(4,6,11,11,true); seg(6,10,12,12,true); seg(10,20,13,13,true); seg(20,32,14,14,true);
	mk('path',{d:polyPath(stepPts(CEIL,x,y)),fill:'none',stroke:'var(--s1)','stroke-width':2},B.svg);
	mk('path',{d:polyPath(stepPts(SLOT,x,y)),fill:'none',stroke:'var(--s2)','stroke-width':2},B.svg);
	dline(B.svg,x.f(1),m.t,B.h-m.b,'var(--s1)',0.45);
	if(grad) dline(B.svg,x.f(grad.med),m.t,B.h-m.b,'var(--muted-fg)',0.55);
	MILE.forEach((d,i)=>{
		const ly=B.h-m.b+(i%2?29:15);
		mk('line',{x1:x.f(d.g),x2:x.f(d.g),y1:B.h-m.b,y2:ly-13,'class':'axline'},B.svg);
		txt(mk('text',{x:x.f(d.g),y:ly,'text-anchor':'middle','class':'axtext'},B.svg),'G'+d.g);
	});
	axBottom(B.svg,x,[0,12,16,24,32],B.h-m.b);
	axLeft(B.svg,y,[0,5,10,15],m.l);
	axTitle(B.svg,m.l,m.t-8,'卡位 / 卡组上限');
	axTitle(B.svg,B.w-m.r,B.h-2,'局','end');
	const hit=mk('g',null,B.svg);
	MILE.forEach(d=>{
		const r=mk('rect',{x:x.f(d.g)-7,y:m.t,width:14,height:B.h-m.t-m.b,fill:'transparent'},hit);
		r.addEventListener('pointermove',e=>showTip('<b>G'+d.g+'</b> '+d.text,e.clientX,e.clientY));
		r.addEventListener('pointerleave',hideTip);
	});
	if(grad){
		const r=mk('rect',{x:x.f(grad.p10),y:m.t,width:x.f(grad.p90)-x.f(grad.p10),height:B.h-m.t-m.b,fill:'transparent'},hit);
		r.addEventListener('pointermove',e=>showTip('<b>毕业窗口(本页模拟)</b><br>60% 停 · p10 '+grad.p10+' / 中位 '+grad.med+' / p90 '+grad.p90+' 局<br>毕业 = 状态非解锁,全部包型退场',e.clientX,e.clientY));
		r.addEventListener('pointerleave',hideTip);
	}
}

/* ---------- chart 2: XP thresholds ---------- */
function drawXP(){
	const B=chartBox('chart-xp',250);
	const m={t:30,r:44,b:36,l:40};
	const total=TH[N-1], maxNeed=NEED[N-1];
	const x=lin(0.5,N+0.5,m.l,B.w-m.r);
	const yl=lin(0,Math.ceil(total*1.08),B.h-m.b,m.t);
	const yr=lin(0,Math.max(2,maxNeed+1),B.h-m.b,m.t);
	const bw=Math.min(12,(x.f(2)-x.f(1))*0.55);
	for(let i=0;i<N;i++){
		mk('rect',{x:x.f(i+1)-bw/2,y:yr.f(NEED[i]),width:bw,height:yr.f(0)-yr.f(NEED[i]),fill:'var(--s2)','fill-opacity':0.45},B.svg);
	}
	frame(B.svg,m,B.w,B.h);
	let d='M'+x.f(1).toFixed(1)+' '+yl.f(TH[0]).toFixed(1);
	for(let i=1;i<N;i++) d+='H'+x.f(i+1).toFixed(1)+'V'+yl.f(TH[i]).toFixed(1);
	mk('path',{d:d,fill:'none',stroke:'var(--s1)','stroke-width':2},B.svg);
	if(P.packMode==='A'){
		dline(B.svg,x.f(5.5),m.t,B.h-m.b,'var(--muted-fg)',0.5);
		txt(mk('text',{x:x.f(5.5),y:m.t-6,'text-anchor':'middle','class':'axtext'},B.svg),'容量 2→3');
	}
	txt(mk('text',{x:x.f(1)+4,y:yl.f(TH[0])-8,'class':'svglbl'},B.svg),String(TH[0]));
	const endLbl=txt(mk('text',{'text-anchor':'end','class':'svglbl b'},B.svg),String(total));
	endLbl.setAttribute('x',Math.min(x.f(N)+5,B.w-m.r));
	endLbl.setAttribute('y',yl.f(total)-8);
	endLbl.setAttribute('text-anchor',x.f(N)+30>B.w-m.r?'end':'start');
	const yStep=total>150?50:(total>60?40:20);
	const yTicks=[]; for(let v=0;v<=total;v+=yStep) yTicks.push(v);
	axBottom(B.svg,x,pickTicks(N),B.h-m.b);
	axLeft(B.svg,yl,yTicks,m.l);
	const nTicks=maxNeed>=4?[0,Math.ceil(maxNeed/2),maxNeed]:[0,maxNeed];
	axLeft(B.svg,yr,nTicks,B.w-m.r);
	axTitle(B.svg,m.l,m.t-8,'累计经验 XP');
	axTitle(B.svg,B.w-m.r+6,m.t-8,'本档');
	axTitle(B.svg,B.w-m.r,B.h-2,'领取序号 n(容量 '+(P.packMode==='A'?'1–5 ×2 卡,之后 ×3 卡':P.packMode==='B'?'全程 ×3 卡':'全程 ×2 卡')+')','end');
	const guide=mk('line',{y1:m.t,y2:B.h-m.b,stroke:'var(--muted-fg)','stroke-dasharray':'2 2','stroke-opacity':0},B.svg);
	const dot=mk('circle',{r:4,fill:'var(--s1)','fill-opacity':0},B.svg);
	const ov=mk('rect',{x:m.l,y:m.t,width:B.w-m.l-m.r,height:B.h-m.t-m.b,fill:'transparent'},B.svg);
	ov.addEventListener('pointermove',e=>{
		const r=ov.getBoundingClientRect();
		const p=Math.max(1,Math.min(N,Math.round(x.inv(e.clientX-r.left))));
		guide.setAttribute('x1',x.f(p)); guide.setAttribute('x2',x.f(p));
		guide.style.strokeOpacity=0.5;
		dot.setAttribute('cx',x.f(p)); dot.setAttribute('cy',yl.f(TH[p-1]));
		dot.style.fillOpacity=1;
		showTip('<b>第 '+p+' 次领取</b> · 容量 '+SIZES[p-1]+' 卡<br>本档 +'+NEED[p-1]+' XP · 累计 '+TH[p-1]+' / '+total,e.clientX,e.clientY);
	});
	ov.addEventListener('pointerleave',()=>{
		guide.style.strokeOpacity=0; dot.style.fillOpacity=0; hideTip();
	});
}

/* ---------- chart 3: picks per run ---------- */
function drawPacing(pd,pace){
	const B=chartBox('chart-pacing',235);
	const m={t:26,r:16,b:36,l:36};
	const means=pd.means.slice(0,32);
	const R=means.length;
	const low=pace?pace.low:null, high=pace?pace.high:null;
	let maxMean=Math.max.apply(null,means);
	if(high) for(let r=0;r<Math.min(R,high.length);r++) if(high[r]>maxMean) maxMean=high[r];
	const ymax=maxMean+0.5;
	const x=lin(0.5,R+0.5,m.l,B.w-m.r), y=lin(0,ymax,B.h-m.b,m.t);
	frame(B.svg,m,B.w,B.h);
	const bw=Math.min(24,(x.f(2)-x.f(1))*0.6);
	for(let r=1;r<=R;r++){
		const v=means[r-1];
		mk('rect',{x:x.f(r)-bw/2,y:y.f(v),width:bw,height:y.f(0)-y.f(v),fill:'var(--s1)'},B.svg);
		if(r<=6) txt(mk('text',{x:x.f(r),y:y.f(v)-6,'text-anchor':'middle','class':'svglbl'},B.svg),v.toFixed(1));
		if(low && high && r-1<low.length && r-1<high.length && low[r-1]!=null && high[r-1]!=null){
			const cx=x.f(r), lo=low[r-1], hi=high[r-1];
			mk('line',{x1:cx,x2:cx,y1:y.f(lo),y2:y.f(hi),stroke:'var(--s2)','stroke-width':1.2,'stroke-opacity':0.9},B.svg);
			mk('line',{x1:cx-5,x2:cx+5,y1:y.f(hi),y2:y.f(hi),stroke:'var(--s2)','stroke-width':1.6},B.svg);
			mk('line',{x1:cx-5,x2:cx+5,y1:y.f(lo),y2:y.f(lo),stroke:'var(--s2)','stroke-width':1.6},B.svg);
		}
	}
	if(pd.med<=R){
		dline(B.svg,x.f(pd.med),m.t,B.h-m.b,'var(--muted-fg)',0.55);
		txt(mk('text',{x:x.f(pd.med),y:m.t+10,'text-anchor':'middle','class':'axtext'},B.svg),'毕业中位 '+pd.med);
	}
	axBottom(B.svg,x,pickTicks(R),B.h-m.b);
	const yTicks=[]; for(let v=0;v<=Math.floor(ymax);v++) yTicks.push(v);
	axLeft(B.svg,y,yTicks,m.l);
	axTitle(B.svg,m.l,m.t-8,'领取 / 局');
	axTitle(B.svg,B.w-m.r,B.h-2,'局','end');
	const ov=mk('rect',{x:m.l,y:m.t,width:B.w-m.l-m.r,height:B.h-m.t-m.b,fill:'transparent'},B.svg);
	ov.addEventListener('pointermove',e=>{
		const r=ov.getBoundingClientRect();
		const p=Math.max(1,Math.min(R,Math.round(x.inv(e.clientX-r.left))));
		let tip='<b>第 '+p+' 局</b> · 平均 '+means[p-1].toFixed(2)+' 次/局';
		if(low && high && p-1<low.length && p-1<high.length && low[p-1]!=null && high[p-1]!=null)
			tip+='<br>胜率 '+(pace.pLo*100).toFixed(0)+'%–'+(pace.pHi*100).toFixed(0)+'%: '+low[p-1].toFixed(2)+' – '+high[p-1].toFixed(2);
		showTip(tip,e.clientX,e.clientY);
	});
	ov.addEventListener('pointerleave',hideTip);
}

/* ---------- chart 4: graduation ranges ---------- */
function drawGrad(rows){
	const c=document.getElementById('chart-grad');
	const w=Math.max(300,c.clientWidth||c.getBoundingClientRect().width);
	c.innerHTML='';
	const rowH=28, rowsN=rows.length;
	const labelW=Math.max(96,Math.min(160,w*0.24));
	const col2W=92;
	const m={t:14,r:8,b:36,l:labelW};
	const h=rowsN*rowH+m.t+m.b;
	const svg=mk('svg',{viewBox:'0 0 '+w+' '+h,width:w,height:h,role:'img','aria-label':'毕业局数分布与无包局占比'},c);
	const maxP90=Math.max.apply(null,rows.map(r=>r.p90));
	const maxNp=Math.max.apply(null,rows.map(r=>r.nopack));
	const d1=Math.max(46,maxP90+4), d2=Math.max(40,maxNp+10);
	const x1=lin(10,d1,m.l,w-m.r-col2W-18), x2=lin(0,d2,w-m.r-col2W,w-m.r);
	mk('line',{x1:x2.f(0)-10,x2:x2.f(0)-10,y1:m.t,y2:h-m.b,'class':'axline'},svg);
	rows.forEach((row,i)=>{
		const cy=m.t+i*rowH+rowH/2;
		txt(mk('text',{x:m.l-8,y:cy+4,'text-anchor':'end','class':'svglbl'},svg),row.label);
		mk('rect',{x:x1.f(row.p10),y:cy-6,width:x1.f(row.p90)-x1.f(row.p10),height:12,rx:6,fill:'var(--s1)','fill-opacity':0.22},svg);
		mk('circle',{cx:x1.f(row.med),cy:cy,r:4,fill:'var(--s1)'},svg);
		txt(mk('text',{x:x1.f(row.p90)+8,y:cy+4,'class':'svglbl b'},svg),String(row.med));
		mk('rect',{x:x2.f(0),y:cy-5,width:x2.f(row.nopack)-x2.f(0),height:10,fill:'var(--s3)','fill-opacity':0.5},svg);
		txt(mk('text',{x:x2.f(row.nopack)+5,y:cy+4,'class':'axtext'},svg),row.nopack+'%');
		const hit=mk('rect',{x:0,y:cy-rowH/2,width:w-m.r,height:rowH,fill:'transparent'},svg);
		hit.addEventListener('pointermove',e=>showTip('<b>'+row.label+'</b><br>毕业 p10 '+row.p10+' · 中位 '+row.med+' · p90 '+row.p90+' 局<br>无包局 '+row.nopack+'%(结算页须显示经验条)',e.clientX,e.clientY));
		hit.addEventListener('pointerleave',hideTip);
	});
	const t1=[10,20,30,40]; if(d1>=50) t1.push(50);
	axBottom(svg,x1,t1,h-m.b);
	const t2=[0,20,40]; if(d2>55) t2.push(60);
	axBottom(svg,x2,t2,h-m.b);
	axTitle(svg,m.l,h-2,'毕业局数(点=中位)');
	axTitle(svg,x2.f(0),h-2,'无包局占比');
}

/* ---------- tiles ---------- */
const KINDS=[
	{n:'复活∪苏醒',u:18,r:5},{n:'信徒∪放逐',u:8,r:6},{n:'诅咒',u:14,r:5},{n:'埋葬',u:14,r:4},
	{n:'遗言',u:3,r:4},{n:'强化',u:5,r:3},{n:'强化反应',u:3,r:1},{n:'多次攻击',u:3,r:2},
	{n:'被动',u:9,r:8},{n:'utility',total:11}
];
function buildKinds(){
	const grid=document.getElementById('kinds-grid');
	grid.innerHTML='';
	KINDS.forEach(k=>{
		const tile=document.createElement('div');
		tile.className='tile';
		let inner;
		if(k.total){
			inner='<div class="n">'+k.n+'</div><div class="c">'+k.total+' 卡</div>'+
				'<div class="bar"><span style="width:100%;background:var(--muted-fg);opacity:.35"></span></div>'+
				'<div class="sub">11 卡 · U/R 未拆</div>';
		}else{
			const total=k.u+k.r, rp=Math.round(k.r/total*100);
			inner='<div class="n">'+k.n+'</div><div class="c">'+total+' 卡</div>'+
				'<div class="bar">'+
				'<span style="width:'+(k.u/total*100).toFixed(1)+'%;background:var(--blue)"></span>'+
				'<span style="width:'+(k.r/total*100).toFixed(1)+'%;background:var(--gold)"></span></div>'+
				'<div class="sub">'+k.u+'✦ · '+k.r+'✦✦✦ · Rare '+rp+'%</div>';
		}
		tile.innerHTML=inner;
		grid.appendChild(tile);
	});
}

/* ---------- render pipeline ---------- */
const $=id=>document.getElementById(id);
function readAll(){
	P.winXp=parseFloat($('in-win').value);
	P.lossXp=parseFloat($('in-loss').value);
	P.slope=parseFloat($('in-slope').value);
	P.endlessMult=parseFloat($('in-emult').value);
	P.packMode=$('in-packmode').value;
	P.endless=$('in-endless').checked;
	P.tilt=parseInt($('in-tilt').value,10)||0;
	P.shapeMode=$('in-shapemode').value;
	P.xpUp=$('in-xpup').value;
	P.perfXp=$('in-perfxp').checked;
	P.bonusRoll=$('in-bonusroll').checked;
	P.esc=parseInt($('in-esc').value,10);
	$('in-bonusroll').disabled=!isFixMode();
	$('out-win').textContent=P.winXp;
	$('out-loss').textContent=P.lossXp.toFixed(2);
	$('out-slope').textContent=P.slope.toFixed(2);
	$('out-emult').textContent=P.endlessMult.toFixed(2);
	$('out-tilt').textContent='+'+P.tilt+' pt';
	$('out-esc').textContent='−'+P.esc+' pt';
	$('in-endless').disabled=isFixMode();
	$('in-esc').disabled=(!isFixMode()&&!P.endless);
	$('in-emult').disabled=!P.endless;
}
function cardsText(){
	const packs=N-(P.xpUp==='two'?2:0);
	if(P.packMode==='A') return '前5×2 + '+(packs-5)+'×3 = '+(10+(packs-5)*3)+' ≥ 81(另含 2 次升级购买)';
	if(P.packMode==='B') return packs+'×3 = '+(packs*3)+' ≥ 81(另含 2 次升级购买)';
	return packs+'×2 = '+(packs*2)+' ≥ 81(另含 2 次升级购买)';
}
let lastSim=null;
function renderAll(){
	rebuildEconomy();
	lastSim=simulate();
	const s60=lastSim.stop60;
	$('chip-n').textContent=N;
	$('chip-cards').textContent=cardsText();
	$('chip-xp').textContent=TH[N-1]+' XP';
	$('chip-formula').textContent='need(n)=1+⌊'+P.slope.toFixed(2)+'(n−1)⌋';
	$('lbl-perfxp').textContent=isFixMode()
		?'表现分档 XP(提案:溢出胜场 ≥目标+2 ×2 / 达标 ×1 / 未达标 ×0.5)'
		:'表现分档 XP(提案 12-07:满胜局经验 ×2 / 未满胜局 ×0.5,以方差破锁步)';
	$('hd-s60').textContent=s60.label;
	$('chip-grad-k').textContent='毕业中位('+s60.label+')';
	$('chip-grad').textContent=s60.med+' 局';
	$('chip-grad-r').textContent='p10 '+s60.p10+' – p90 '+s60.p90+'('+s60.label+')';
	$('chip-nopack-k').textContent='无包局占比('+s60.label+')';
	$('chip-nopack').textContent=s60.nopack+'%';
	$('chip-first-k').textContent='首局领取('+s60.label+')';
	$('chip-first').textContent=s60.firstRun.toFixed(1)+' 次';
	const mid=s60.mid;
	$('chip-mid-k').textContent='中后期节奏 · 1包局('+s60.label+')';
	$('chip-mid').textContent=mid?mid.one+'%':'—';
	$('chip-mid-s').textContent=mid?('第12局–毕业:0包 '+mid.zero+'% · ≥2包 '+mid.two+'%'):'毕业过早,窗口不足';
	drawLadder({p10:s60.p10,med:s60.med,p90:s60.p90});
	drawXP();
	drawPacing(s60, lastSim.pace);
	drawGrad(lastSim.rows);
}
let rafPend=false;
function scheduleRender(){
	if(rafPend) return;
	rafPend=true;
	requestAnimationFrame(()=>{ rafPend=false; readAll(); renderAll(); });
}
function bindControls(){
	['in-win','in-loss','in-slope','in-emult','in-packmode','in-tilt','in-endless','in-shapemode','in-xpup','in-perfxp','in-bonusroll','in-esc']
		.forEach(id=>$(id).addEventListener('input',scheduleRender));
}
let resizePend=false;
window.addEventListener('resize',()=>{
	if(resizePend) return;
	resizePend=true;
	requestAnimationFrame(()=>{ resizePend=false; renderAll(); });
});
buildKinds();
bindTips();
bindControls();
readAll();
renderAll();
