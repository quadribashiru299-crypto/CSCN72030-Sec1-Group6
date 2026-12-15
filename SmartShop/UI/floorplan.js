// SmartShop floor plan — live marker status and detail panel from the device hub.

const detail = document.getElementById('detail');
const toast = document.getElementById('toast');

const signOut = document.getElementById('signOut');
if (signOut) signOut.addEventListener('click', () => { window.location.href = 'login.html'; });
const markers = [...document.querySelectorAll('.marker')];
let selected = '07';
let devicesById = new Map();

// TODO(T23 login): use the signed-in administrator's ID once login is server-side.
const ADMIN_USER_ID = 'admin-01';

// Bumped by every command. A refresh that started before a command is dropped,
// so a slow poll can't show the old state after the device confirmed a new one.
let commandVersion = 0;
let pending = false;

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
    const options = isCheckout ? ['Open', 'Closed'] : ['Locked', 'Unlocked'];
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

  const slider = detail.querySelector('.slider');
  slider.style.background = `linear-gradient(to right, var(--accent) ${percent}%, var(--border) ${percent}%)`;
  slider.addEventListener('change', () => sendCommand(device.id, slider.value));
  detail.querySelector('#toggleOnOff').addEventListener('click', () => {
    sendCommand(device.id, state === 'On' ? 'Off' : 'On');
  });
}

// Runs one admin action: blocks double clicks, shows "Waiting for confirmation…",
// then reloads so the panel shows the state the device actually confirmed.
async function runAdminAction(path, body, successMessage) {
  if (pending) return;
  pending = true;
  commandVersion++;
  render(selected);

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

async function refreshDevices() {
  const version = commandVersion;
  try {
    const response = await fetch('/api/devices', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);

    const devices = await response.json();
    // A command ran while this request was in flight: its answer may be stale.
    if (version !== commandVersion || pending) return;
    devicesById = new Map(devices.map((device) => [device.id, device]));
    paintMarkers();
    render(selected);
  } catch {
    if (version !== commandVersion || pending) return;
    devicesById = new Map();
    paintMarkers();
  }
}

refreshDevices();
setInterval(refreshDevices, 1000);
