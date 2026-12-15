// SmartShop floor plan — live marker status and detail panel from the device hub.

const detail = document.getElementById('detail');
const toast = document.getElementById('toast');

const signOut = document.getElementById('signOut');
if (signOut) signOut.addEventListener('click', () => { window.location.href = 'login.html'; });
const markers = [...document.querySelectorAll('.marker')];
let selected = '08';
let pending = false;
let commandVersion = 0;
let devicesById = new Map();

const STATUS_CLASSES = ['ok', 'warn', 'crit'];

// Fallback marker statuses used only when the backend hub is unreachable,
// so the plan still shows recognizable colours in a static preview.
const FALLBACK_STATUS = { 1: 'warn', 4: 'warn', 7: 'crit' };

function statusClass(device) {
  if (!device.available) return 'unavail';
  return STATUS_CLASSES[device.status] ?? 'ok';
}

function formatValue(value) {
  if (value === null || value === undefined) return '—';
  const number = Number(value);
  return Number.isInteger(number) ? String(number) : number.toFixed(1);
}

function showToast(message) {
  toast.textContent = message;
  toast.hidden = false;
  clearTimeout(showToast.timer);
  showToast.timer = setTimeout(() => { toast.hidden = true; }, 4500);
}

markers.forEach((marker) => {
  marker.addEventListener('click', () => select(marker.dataset.id));
});

function select(id) {
  selected = id;
  markers.forEach((marker) => marker.classList.toggle('is-selected', marker.dataset.id === id));
  render(id);
}

function paintMarkers() {
  markers.forEach((marker) => {
    const device = devicesById.get(Number(marker.dataset.id));
    marker.dataset.status = device
      ? statusClass(device)
      : (FALLBACK_STATUS[Number(marker.dataset.id)] ?? 'ok');
  });
}

function statusPill(device) {
  const cls = statusClass(device);
  const label = device.available ? device.statusLabel : 'Unavailable';
  return `<span class="pill ${cls}">${label}</span>`;
}

function render(id) {
  const device = devicesById.get(Number(id));
  if (!device) {
    detail.innerHTML = `<p class="muted">Device ${id} is not reporting yet.</p>`;
    return;
  }

  const config = device.config ?? { state: device.state, value: device.value };
  const state = config.state ?? device.state ?? 'Unknown';
  const percent = config.value ?? device.value ?? 0;

  if (device.kind === 'sensor') {
    detail.innerHTML = `
      <h2>${device.className}</h2>
      <span class="id">ID ${id}</span>
      <div class="value"><strong>${formatValue(device.value)}</strong><span>${device.unit}</span></div>
      ${statusPill(device)}
      <div class="meta"><span>${device.available ? `Updated ${new Date(device.timestamp).toLocaleTimeString()}` : 'Last reading unavailable'}</span><span>Simulation file · device ${id}</span></div>
      <p class="hint">Sensor values are read-only.</p>`;
    return;
  }

  if (device.className === 'AlarmController') {
    detail.innerHTML = `
      <h2>${device.className}</h2>
      <span class="id">ID ${id}</span>
      <div class="value"><strong>${state}</strong></div>
      <div class="meta"><span>Since ${new Date(device.timestamp).toLocaleTimeString()}</span></div>
      <div class="controls">
        <div class="row">
          <button class="btn primary" data-alarm="Active">Activate</button>
          <button class="btn ghost" data-alarm="Inactive">Deactivate</button>
        </div>
      </div>`;
    detail.querySelectorAll('[data-alarm]').forEach((btn) => {
      btn.addEventListener('click', () => sendCommand(device.id, btn.dataset.alarm));
    });
    return;
  }

  if (device.className === 'CheckoutStationController' || device.className === 'EntranceLockController') {
    const isCheckout = device.className === 'CheckoutStationController';
    if (!isCheckout && detail.querySelector('.shop-door')) {
      showEntrance(detail, device.available ? state : 'Unknown');
      detail.querySelectorAll('[data-seg]').forEach(btn => {
        const active = btn.dataset.seg === state;
        btn.classList.toggle('is-on', active);
        btn.setAttribute('aria-pressed', String(active));
        btn.disabled = pending || active || !device.available;
      });
      detail.querySelector('.meta span').textContent = pending ? 'Waiting for confirmation…' :
        'For manual control, select Manual on the dashboard.';
      return;
    }
    const options = device.className === 'CheckoutStationController' ? ['Open', 'Closed'] : ['Locked', 'Unlocked'];
    const buttons = options
      .map((option) => `<button class="seg-btn ${option === state ? 'is-on' : ''}" data-seg="${option}"
        aria-pressed="${option === state}" ${pending || option === state ? 'disabled' : ''}>${option}</button>`)
      .join('');

    // Checkout lane: say whether it follows the simulation file or an admin override.
    const source = !isCheckout ? '' : device.manualOverride
      ? `<p class="hint">Manual override: the simulation file is paused for this lane.</p>
         <div class="row"><button class="btn ghost" type="button" data-action="resume" ${pending ? 'disabled' : ''}>Resume simulation</button></div>`
      : '<p class="hint">Following the simulation file. Choosing a state takes manual control.</p>';

    detail.innerHTML = `
      <h2>${device.className}</h2>
      <span class="id">ID ${id}</span>
      <div class="seg" role="group" aria-label="${isCheckout ? 'Set checkout lane' : 'Entrance lock'}">${buttons}</div>
      ${source}
      <div class="meta"><span>${pending ? 'Waiting for confirmation…' : `Since ${new Date(device.timestamp).toLocaleTimeString()} · confirmed`}</span></div>`;
    detail.querySelectorAll('[data-seg]').forEach((btn) => {
      btn.addEventListener('click', () => sendCommand(device.id, btn.dataset.seg));
    });
    const resume = detail.querySelector('[data-action="resume"]');
    if (resume) resume.addEventListener('click', resumeCheckout);
    if (!isCheckout) showEntrance(detail, device.available ? state : "Unknown");
    return;
  }

  // Retain the rotor and controls between polls to avoid restarting animation.
  if ((device.id === 8 || device.id === 9) &&
      detail.querySelector('.equipment-view')?.dataset.device === String(device.id)) {
    showEquipment(detail, device);
    detail.querySelector('.value strong').textContent = state;
    detail.querySelector('.value span').textContent = percent + (device.id === 9 ? '% fan speed' : '% brightness');
    const control = detail.querySelector('.slider');
    if (!control.matches(':active')) {
      control.value = percent;
      control.style.background = 'linear-gradient(to right, var(--accent) '+percent+'%, var(--border) '+percent+'%)';
    }
    detail.querySelectorAll('[data-seg]').forEach(btn => btn.classList.toggle('is-on', btn.dataset.seg === state));
    const toggle = detail.querySelector('#toggleOnOff');
    if (toggle) toggle.textContent = state === 'On' ? 'Turn off' : 'Turn on';
    detail.querySelector('.meta span').textContent = pending ? 'Waiting for confirmation…' :
      'Since '+new Date(device.timestamp).toLocaleTimeString()+' · confirmed';
    return;
  }

  if (device.className === 'VentilationController') {
    const modes = ['Off', 'Auto', 'Cool', 'Boost', 'Heat'];
    const buttons = modes
      .map((mode) => `<button class="seg-btn ${mode === state ? 'is-on' : ''}" data-seg="${mode}">${mode}</button>`)
      .join('');

    detail.innerHTML = `
      <h2>${device.className}</h2>
      <span class="id">ID ${id}</span>
      <div class="seg seg-wrap" role="group">${buttons}</div>
      <div class="value"><strong>${state}</strong><span>${percent}% fan speed</span></div>
      <input class="slider" type="range" min="0" max="100" value="${percent}" aria-label="Fan speed" />
      <div class="meta"><span>Since ${new Date(device.timestamp).toLocaleTimeString()} · confirmed</span></div>`;

    showEquipment(detail, device);
    const ventSlider = detail.querySelector('.slider');
    ventSlider.style.background = `linear-gradient(to right, var(--accent) ${percent}%, var(--border) ${percent}%)`;
    ventSlider.addEventListener('change', () => sendCommand(device.id, ventSlider.value));
    detail.querySelectorAll('[data-seg]').forEach((btn) => {
      btn.addEventListener('click', () => sendCommand(device.id, btn.dataset.seg));
    });
    return;
  }

  detail.innerHTML = `
    <h2>${device.className}</h2>
    <span class="id">ID ${id}</span>
    <div class="value"><strong>${state}</strong><span>${percent}% brightness</span></div>
    <input class="slider" type="range" min="0" max="100" value="${percent}" aria-label="Brightness" />
    <div class="meta"><span>Since ${new Date(device.timestamp).toLocaleTimeString()} · confirmed</span></div>
    <div class="row"><button class="btn ghost" id="toggleOnOff" type="button">Turn ${state === 'On' ? 'off' : 'on'}</button></div>`;

  if (device.id === 8) showEquipment(detail, device);
  const slider = detail.querySelector('.slider');
  slider.style.background = `linear-gradient(to right, var(--accent) ${percent}%, var(--border) ${percent}%)`;
  slider.addEventListener('change', () => sendCommand(device.id, slider.value));
  detail.querySelector('#toggleOnOff').addEventListener('click', () => {
    const current = devicesById.get(device.id);
    sendCommand(device.id, (current?.config?.state ?? current?.state) === 'On' ? 'Off' : 'On');
  });
}

// TODO(T23 login): use the signed-in administrator's ID once login is server-side.
const ADMIN_USER_ID = 'admin-01';

function sendCommand(deviceId, requestedState) {
  return runAdminAction('/api/command',
    { deviceId, requestedState, adminUserId: ADMIN_USER_ID },
    (result) => `Device ${deviceId} set to ${result.confirmedState}.`);
}

function resumeCheckout() {
  return runAdminAction('/api/checkout-station/resume',
    { adminUserId: ADMIN_USER_ID },
    (result) => `Checkout lane follows the simulation again (${result.confirmedState}).`);
}

// One admin action at a time; the panel shows "Waiting for confirmation…" and
// reloads afterwards so it shows the state the device actually confirmed.
async function runAdminAction(path, body, successMessage) {
  if (pending) return;
  pending = true;
  commandVersion++;
  if (selected === '10') render(selected);
  try {
    const response = await fetch(path, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body)
    });

    const result = await response.json();
    if (!response.ok) throw new Error(result.errorMessage || 'Command was rejected. The state is unchanged.');

    showToast(successMessage(result));
  } catch (error) {
    showToast(error.message);
  } finally {
    pending = false;
    commandVersion++;
    await refreshDevices();
  }
}

async function refreshDevices() {
  const version = commandVersion;
  try {
    const response = await fetch('/api/devices', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);

    const devices = await response.json();
    // A command ran while this request was in flight: its answer may be stale.
    if (version !== commandVersion || pending) return;
    devicesById = new Map(devices.map((device) => [device.id, device]));
    paintStore(devicesById);
    paintMarkers();
    render(selected);
  } catch {
    if (version !== commandVersion || pending) return;
    devicesById = new Map();
    paintStore(devicesById);
    paintMarkers();
    if ([8,9,11].includes(Number(selected))) render(selected);
  }
}

document.querySelector('#mapLight').onclick = () => {
  const light = devicesById.get(8);
  if (!light || pending) return;
  select('08');
  sendCommand(8, (light.config?.state ?? light.state)==='On'?'Off':'On');
};
document.querySelector('#mapDoor').onclick = () => {
  const door = devicesById.get(11);
  if (!door || pending) return;
  select('11');
  sendCommand(11, (door.config?.state ?? door.state)==='Locked'?'Unlocked':'Locked');
};
select('08');
refreshDevices();
setInterval(refreshDevices, 1000);
