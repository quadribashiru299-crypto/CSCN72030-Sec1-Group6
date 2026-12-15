// Both screens display the controller's confirmed setting.
function outputLevel(device) {
  const state = device.config?.state ?? device.state;
  const value = Number(device.config?.value ?? device.value);
  if (!device.available || !state || !Number.isFinite(value)) return null;
  return state === 'Off' ? 0 : Math.max(0, Math.min(100, value));
}

function showEquipment(host, device) {
  const fan = device.id === 9;
  const level = outputLevel(device);
  let view = host.querySelector('.equipment-view');
  if (!view) {
    view = document.createElement('div');
    view.className = 'equipment-view';
    view.dataset.device = String(device.id);
    const blades = Array.from({length:5}, (_,i) =>
      '<path transform="rotate('+i*72+')" d="M-5 -6 Q-23 -29 -10 -42 Q3 -49 20 -37 Q5 -27 6 -6Z" fill="url(#blade)"/>').join('');
    view.innerHTML = `<svg viewBox="0 0 300 125" width="100%" aria-hidden="true" style="display:block;border-radius:10px;background:#102839">
    <defs>
      <linearGradient id="blade" x2="1" y2="1"><stop stop-color="#dbfffb"/><stop offset="1" stop-color="#33adad"/></linearGradient>
      <radialGradient id="halo"><stop stop-color="#fffac3"/><stop offset=".45" stop-color="#ffcd62" stop-opacity=".7"/><stop offset="1" stop-color="#ffbd59" stop-opacity="0"/></radialGradient>
    </defs>
    ${fan ? `<g stroke="#295063" stroke-width="4" stroke-linecap="round">
      ${Array.from({length:7},(_,i)=>'<path d="M21 '+(27+i*12)+'h55m148 0h55"/>').join('')}</g>
      <g transform="translate(150 62.5)">
      <circle r="55" fill="#0b1f2f" stroke="#54758a" stroke-width="4"/>
      <circle r="49" fill="none" stroke="#294558" stroke-width="2"/>
      <g class="rotor" style="transform-origin:0 0;transform-box:view-box">${blades}</g>
      <circle r="11" fill="#204b5b" stroke="#bbf4eb" stroke-width="3"/><circle r="4" fill="#74dacf"/></g>`
      : `<path fill="#203e53" d="M0 102H300V125H0Z"/><path stroke="#8ca8bb" stroke-width="3" d="M150 0V29"/>
      <circle cx="150" cy="58" r="15" fill="#607889"/>
      <g class="glow"><ellipse cx="150" cy="73" rx="148" ry="102" fill="url(#halo)"/>
      <path d="M116 53L33 110H267L184 53Z" fill="#ffda73" opacity=".22"/>
      <ellipse cx="150" cy="110" rx="117" ry="10" fill="url(#halo)"/>
      <circle cx="150" cy="58" r="15" fill="#fffac5"/></g>
      <path fill="#49a8ae" d="M139 24H161L190 55H110Z"/><path d="M110 55H190" stroke="#a7ebe3" stroke-width="4" stroke-linecap="round"/>`}
    </svg><div class="output-label" style="font:600 12px system-ui;text-align:center;margin-top:5px"></div>`;
    host.querySelector('.act-state, .seg, .value').before(view);
    if (fan) {
      view.spin = view.querySelector('.rotor').animate(
        [{transform:'rotate(0deg)'},{transform:'rotate(360deg)'}],{duration:1000,iterations:Infinity});
      view.spin.pause();
    }
  }
  const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const state = device.config?.state ?? device.state;
  const key = [state,level,reduced].join('/');
  if (view.dataset.key === key) return;
  view.dataset.key = key;
  if (fan) {
    if (!level || reduced) view.spin.pause();
    else { view.spin.playbackRate = 0.12 + level * 0.021; view.spin.play(); }
  } else {
    const glow = view.querySelector('.glow');
    glow.style.transition = reduced ? 'none' : 'opacity .45s ease';
    glow.style.opacity = String((level ?? 0)/100);
  }
  view.querySelector('.output-label').textContent = level === null ? 'Status unavailable' :
    fan ? (!level ? 'Fan stopped' : 'Fan speed · '+level+'%') :
      (state === 'Off' ? 'Light off' : 'Brightness · '+level+'%');
}
