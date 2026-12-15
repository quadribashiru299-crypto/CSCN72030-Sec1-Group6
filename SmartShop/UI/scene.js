// The scene stays mounted across all detail-panel changes.
const scene = document.querySelector('#storeScene');
const shade = document.querySelector('#mapShade');
const leftPanel = document.querySelector('#leftGlass');
const rightPanel = document.querySelector('#rightGlass');
const rotors = [...document.querySelectorAll('.mapRotor')];
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)');
let opening = 0, goal = 0, start = 0, changed = 0, speed = 0, angle = 0, last = 0, frame = 0;
function drawScene(now) {
  frame = 0;
  const t = reduceMotion.matches ? 1 : Math.min(1, Math.max(0,(now-changed)/1050));
  opening = start + (goal-start)*t*t*(3-2*t);
  const slide = 41*opening;
  leftPanel.setAttribute('transform','translate('+(-slide)+' 0)');
  rightPanel.setAttribute('transform','translate('+slide+' 0)');
  if (speed && !reduceMotion.matches) {
    angle = (angle + Math.min(60,now-last)*speed*0.0054)%360;
    rotors.forEach(r=>r.setAttribute('transform','rotate('+angle+')'));
  }
  last = now;
  if (t < 1 || (speed && !reduceMotion.matches)) frame=requestAnimationFrame(drawScene);
}
function paintStore(devices) {
  const light=devices.get(8), fan=devices.get(9), door=devices.get(11);
  const brightness=light ? outputLevel(light) : null;
  const level=fan ? outputLevel(fan) : null;
  const state=door?.available ? (door.config?.state ?? door.state) : null;
  const valid=state==='Unlocked'||state==='Locked';
  const lightState=light?.config?.state ?? light?.state;
  if (brightness!==null) shade.style.opacity=String(1-Math.pow(brightness/100,0.65));
  document.querySelector('#doorAssembly').style.visibility=valid?'visible':'hidden';
  const next=state==='Unlocked'?1:0;
  if (valid && next!==goal) {
    start=opening; goal=next; changed=performance.now();
  }
  speed=level||0;
  if (!frame) drawScene(performance.now());
  const lamp=document.querySelector('#mapLight');
  const gate=document.querySelector('#mapDoor');
  lamp.textContent=lightState==='On'?'Lights off':'Lights on';
  gate.textContent=state==='Unlocked'?'Lock door':'Unlock door';
  lamp.disabled=brightness===null;
  gate.disabled=!valid;
  document.querySelector('#sceneStatus').textContent=[
    brightness===null?'Lights unavailable':brightness?'Light '+brightness+'%':'Lights off',
    level===null?'Fan unavailable':'Fan '+level+'%',
    valid?state:'Door unavailable'
  ].join('  ·  ');
}
