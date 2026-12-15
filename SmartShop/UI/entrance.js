// Simulated door position follows the confirmed lock, not a click.
function showEntrance(host, state) {
  let view = host.querySelector('.shop-door');
  if (!view) {
    view = document.createElement('div');
    view.className = 'shop-door';
    view.innerHTML = `<svg viewBox="0 0 300 125" width="100%" aria-hidden="true" style="display:block;border-radius:10px">
      <defs>
        <linearGradient id="sky" x2="0" y2="1"><stop stop-color="#7bcde1"/><stop offset="1" stop-color="#fff6ce"/></linearGradient>
        <linearGradient id="tint" x2="1" y2="1"><stop stop-color="#23546c"/><stop offset="1" stop-color="#5596a4"/></linearGradient>
        <g id="pane"><rect width="67" height="87" y="20" fill="url(#tint)" stroke="#132f42" stroke-width="4"/>
          <path d="M4 79L45 23H59L4 97M6 52L27 23H33L6 61" fill="#fff" opacity=".14"/>
          <path d="M2 70H65" stroke="#b8eee6" stroke-width="4"/><path d="M58 53V77" stroke="#e1f4fa" stroke-width="4" stroke-linecap="round"/></g>
      </defs>
      <rect width="300" height="125" fill="#173749"/>
      <path fill="url(#sky)" d="M0 19H300V108H0z"/>
      <circle cx="173" cy="40" r="12" fill="#fff3b0"/>
      <path fill="#6596a5" d="M0 90V39H107V62H123V48H139V74H175V56H195V37H300V90Z"/>
      <path fill="#32776d" d="M0 92V71Q70 46 132 81Q153 70 181 77Q218 48 300 67V92Z"/>
      <path fill="#e1e8e4" d="M0 87H300V110H0Z"/><path fill="#b1c6cc" d="M88 110L134 87H166L212 110Z"/>
      <g class="left-leaf"><use href="#pane" x="83"/></g>
      <g class="right-leaf"><use href="#pane" transform="translate(217 0) scale(-1 1)"/></g>
      <path fill="#25465a" d="M0 18H82V109H0ZM218 18H300V109H218Z"/>
      <path fill="#34627a" d="M9 24H74V101H9ZM226 24H291V101H226Z"/>
      <path stroke="#98bac6" stroke-width="4" d="M80 108V19H220V108"/>
      <path fill="#a7bcc4" d="M0 109H300V125H0Z"/><path fill="#234152" d="M94 112H206L219 123H81Z"/>
      <text x="150" y="13" fill="white" text-anchor="middle" font-size="10" font-weight="600" letter-spacing="2">ENTRANCE</text>
      <circle class="lamp" cx="205" cy="10" r="4"/>
    </svg><div role="status" style="text-align:center;font:600 13px system-ui;margin:6px 0"></div>`;
    host.querySelector('.seg').before(view);
  }
  if (view.dataset.state === state) return;
  view.dataset.state = state;
  const known = state === 'Unlocked' || state === 'Locked';
  const open = state === 'Unlocked';
  const svg = view.querySelector('svg');
  svg.style.visibility = known ? 'visible' : 'hidden';
  const animate = !matchMedia('(prefers-reduced-motion: reduce)').matches;
  for (const side of ['left','right']) {
    const leaf = view.querySelector('.'+side+'-leaf');
    leaf.style.transition = animate ? 'transform 850ms cubic-bezier(.45,0,.2,1)' : 'none';
    leaf.style.transform = 'translateX(' + (open ? (side === 'left' ? -65 : 65) : 0) + 'px)';
  }
  view.querySelector('.lamp').setAttribute('fill',open ? '#65ffc0' : '#ffbb63');
  view.querySelector('[role=status]').textContent = !known ? 'Entrance status unavailable' :
    open ? 'Unlocked · Door open' : 'Locked · Door closed';
}
