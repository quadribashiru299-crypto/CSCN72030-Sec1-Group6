// SmartShop HMI dashboard — live binding to the ASP.NET Core device hub.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

const toast = $('#toast');
let toastTimer;
let devicesById = new Map();
let restockAlerts = [];
let baseWarnings = 0;
let baseCritical = 0;
let lastAlertKey = '';
let controlMode = 'Manual';

function escapeHtml(text) {
  return String(text).replace(/[&<>"']/g, (char) => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
  }[char]));
}

function showToast(message, isError = false) {
  toast.textContent = message;
  toast.classList.toggle('is-error', isError);
  toast.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { toast.hidden = true; }, 5000);
}

const statusClass = (device) => {
  if (!device.available) return 'unavail';
  return ['ok', 'warn', 'crit'][device.status] ?? 'ok';
};

const formatValue = (value) => {
  if (value === null || value === undefined) return '—';
  const number = Number(value);
  return Number.isInteger(number) ? String(number) : number.toFixed(1);
};

const tileFor = (deviceId) =>
  $$('.tile').find((tile) => Number($('.id', tile).textContent.replace('ID', '').trim()) === deviceId);

// --- device search -------------------------------------------------------
const search = $('#deviceSearch');
const tiles = $$('.tile');
const emptyNote = $('#searchEmpty');

function applyFilter() {
  const term = search.value.trim().toLowerCase();
  let shown = 0;

  tiles.forEach((tile) => {
    const name = $('.name', tile).textContent.toLowerCase();
    const id = $('.id', tile).textContent.toLowerCase();
    const hit = term === '' || name.includes(term) || id.includes(term);
    tile.classList.toggle('is-hidden', !hit);
    if (hit) shown += 1;
  });

  emptyNote.hidden = shown > 0;
  emptyNote.textContent =
    shown > 0 ? '' : `No device matches "${search.value.trim()}".`;
}

search.addEventListener('input', applyFilter);

document.addEventListener('keydown', (event) => {
  if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault();
    search.focus();
    search.select();
  }
  if (event.key === 'Escape' && document.activeElement === search) {
    search.value = '';
    applyFilter();
    search.blur();
  }
});

applyFilter();

// --- how-to guide --------------------------------------------------------
const guide = $('#guide');

function openGuide() {
  guide.hidden = false;
  $('#guideOk').focus();
}
function closeGuide() {
  guide.hidden = true;
  if (location.hash === '#help') history.replaceState(null, '', location.pathname);
}

$('#helpToggle').addEventListener('click', openGuide);
$('#guideClose').addEventListener('click', closeGuide);
$('#guideOk').addEventListener('click', closeGuide);
guide.addEventListener('click', (event) => {
  if (event.target === guide) closeGuide();
});
document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && !guide.hidden) closeGuide();
});

if (location.hash === '#help') openGuide();

// --- sign out ------------------------------------------------------------
$('#signOut').addEventListener('click', () => {
  window.location.href = 'login.html';
});

// --- light / dark ---------------------------------------------------------
$('#themeToggle').addEventListener('click', () => {
  const root = document.documentElement;
  root.dataset.theme = root.dataset.theme === 'dark' ? 'light' : 'dark';
});

// --- log tabs ------------------------------------------------------------
$$('.tab').forEach((tab) => {
  tab.addEventListener('click', () => {
    $$('.tab').forEach((t) => t.classList.toggle('is-active', t === tab));
    $$('[data-panel]').forEach((panel) => {
      panel.classList.toggle('is-hidden', panel.dataset.panel !== tab.dataset.tab);
    });
  });
});

// --- live telemetry -------------------------------------------------------
function paintSensor(tile, device) {
  const cls = statusClass(device);
  $('.tile-value strong', tile).textContent = formatValue(device.value);
  $('.unit', tile).textContent = device.unit;

  const pill = $('.tile-value .pill', tile);
  pill.className = `pill ${cls}`;
  pill.textContent = device.available ? device.statusLabel : 'Unavailable';

  tile.classList.remove('s-ok', 's-warn', 's-crit');
  tile.classList.add(`s-${cls}`);

  const foot = $('.tile-foot .muted', tile);
  if (foot) foot.textContent = device.available
    ? `Updated ${new Date(device.timestamp).toLocaleTimeString()}`
    : 'Last reading unavailable';
}

function paintActuator(tile, device) {
  const cls = statusClass(device);
  const config = device.config ?? { state: device.state, value: device.value };
  const state = config.state ?? device.state ?? 'Unknown';
  const percent = config.value ?? device.value ?? 0;

  if ($('.act-state', tile)) {
    const pill = $('.act-state .pill', tile);
    const strong = $('.act-state strong', tile);
    pill.textContent = state;
    pill.className = `pill ${device.kind === 'actuator' && state === 'Off' ? 'unavail' : cls}`;
    strong.textContent = Number.isInteger(percent) ? `${percent}%` : `${formatValue(percent)}%`;
  }

  const slider = $('.slider', tile);
  if (slider && document.activeElement !== slider) {
    slider.value = percent;
    slider.style.background =
      `linear-gradient(to right, var(--accent) ${percent}%, var(--border) ${percent}%)`;
  }

  $$('.seg-btn', tile).forEach((btn) => {
    btn.classList.toggle('is-on', btn.textContent.trim() === state);
  });

  const toggle = $('[data-toggle]', tile);
  if (toggle) {
    toggle.textContent = state === 'On' ? 'Turn off' : 'Turn on';
  }

  const alarmPill = $('.alarm-banner .pill', tile);
  if (alarmPill) {
    alarmPill.textContent = state;
    alarmPill.className = `pill ${state === 'Active' ? 'crit' : 'unavail'}`;
  }

  const foot = $('.tile-foot .muted', tile);
  if (foot) foot.textContent = `Since ${new Date(device.timestamp).toLocaleTimeString()} · confirmed`;
}

function applySnapshot(devices) {
  devicesById = new Map(devices.map((device) => [device.id, device]));

  devices.forEach((device) => {
    const tile = tileFor(device.id);
    if (!tile) return;

    if (device.kind === 'sensor') paintSensor(tile, device);
    else paintActuator(tile, device);
  });

  paintLocking(devices);

  const sensorDevices = devices.filter((device) => device.kind === 'sensor');
  const reporting = sensorDevices.filter((device) => device.available).length;
  baseWarnings = devices.filter((device) => device.available && device.status === 1).length;
  baseCritical = devices.filter((device) => device.available && device.status === 2).length;

  const kpis = $$('.kpi');
  if (kpis[0]) {
    $('strong', kpis[0]).textContent = `${reporting}/${sensorDevices.length}`;
    $('p', kpis[0]).textContent = reporting === sensorDevices.length
      ? 'All sensors reporting'
      : 'Some sensors are unavailable';
  }
  paintKpis();
}

function paintKpis() {
  const kpis = $$('.kpi');
  const warnings = baseWarnings + restockAlerts.filter((alert) => alert.level === 'Warning').length;
  const critical = baseCritical + restockAlerts.filter((alert) => alert.level === 'Critical').length;
  if (kpis[1]) $('strong', kpis[1]).textContent = String(warnings);
  if (kpis[2]) $('strong', kpis[2]).textContent = String(critical);
}

// --- manual / automatic control mode --------------------------------------
function paintLocking(devices) {
  devices.forEach((device) => {
    const tile = tileFor(device.id);
    if (!tile) return;

    const locked = !!device.manualLocked;
    tile.classList.toggle('is-locked', locked);

    $$('.slider, .seg-btn, [data-toggle], [data-alarm], .btn', tile).forEach((el) => {
      el.disabled = locked;
    });

    let note = $('.locked-note', tile);
    if (locked) {
      if (!note) {
        note = document.createElement('span');
        note.className = 'locked-note muted small';
        $('.tile-foot', tile)?.append(note);
      }
      note.textContent = 'Automatic · manual locked';
    } else if (note) {
      note.remove();
    }
  });
}

async function refreshControlMode() {
  try {
    const response = await fetch('/api/control-mode', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    const data = await response.json();
    controlMode = data.mode;
    $$('.mode-btn').forEach((btn) => btn.classList.toggle('is-on', btn.dataset.mode === controlMode));
  } catch (error) {
    showToast(`Cannot reach control mode: ${error.message}`, true);
  }
}

$$('.mode-btn').forEach((btn) => {
  btn.addEventListener('click', async () => {
    const mode = btn.dataset.mode;
    if (mode === controlMode) return;

    try {
      const response = await fetch('/api/control-mode', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ mode })
      });
      if (!response.ok) throw new Error('Could not set control mode.');
      const data = await response.json();
      controlMode = data.mode;
      $$('.mode-btn').forEach((b) => b.classList.toggle('is-on', b.dataset.mode === controlMode));
      showToast(`Control mode: ${controlMode}.`);
      await refreshDevices();
    } catch (error) {
      showToast(error.message, true);
    }
  });
});

async function refreshDevices() {
  try {
    const response = await fetch('/api/devices', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    applySnapshot(await response.json());
  } catch (error) {
    showToast(`Cannot reach device hub: ${error.message}`, true);
  }
}

refreshControlMode();
refreshDevices();
setInterval(refreshDevices, 1000);

// --- restock alarms -------------------------------------------------------
function restockEventItem(alert) {
  const li = document.createElement('li');
  li.className = `event ${alert.level === 'Critical' ? 'crit' : 'warn'} restock-event`;
  const time = new Date().toLocaleTimeString();
  li.innerHTML = `
    <span class="ico"></span>
    <div>
      <strong>Restock required: ${escapeHtml(alert.name)}</strong>
      <em>${escapeHtml(alert.level)} · ID 04 · ${alert.stock} left · ${escapeHtml(alert.itemId)}</em>
    </div>
    <time>${time}</time>`;
  return li;
}

function fillRestockPanel(panel) {
  if (!panel) return;
  panel.querySelectorAll('.restock-event').forEach((el) => el.remove());
  const fragment = document.createDocumentFragment();
  restockAlerts.forEach((alert) => fragment.append(restockEventItem(alert)));
  panel.prepend(fragment);
}

function renderRestockEvents() {
  fillRestockPanel($('.events[data-panel="all"]'));
  fillRestockPanel($('.events[data-panel="alerts"]'));
}

function renderRestockBanner() {
  const banner = $('#restockBanner');
  if (restockAlerts.length === 0) {
    banner.hidden = true;
    return;
  }

  const criticalCount = restockAlerts.filter((alert) => alert.level === 'Critical').length;
  const names = restockAlerts.map((alert) => alert.name).join(', ');
  banner.hidden = false;
  banner.classList.toggle('crit', criticalCount > 0);
  $('#restockBannerText').textContent =
    `${restockAlerts.length} item(s) low${criticalCount ? ` · ${criticalCount} out of stock` : ''}: ${names}`;
}

function paintRestockTile() {
  const tile = tileFor(4);
  if (!tile) return;

  if (restockAlerts.length === 0) return;

  const critical = restockAlerts.some((alert) => alert.level === 'Critical');
  tile.classList.remove('s-ok', 's-warn', 's-crit');
  tile.classList.add(critical ? 's-crit' : 's-warn');

  const pill = $('.tile-value .pill', tile);
  if (pill) {
    pill.className = `pill ${critical ? 'crit' : 'warn'}`;
    pill.textContent = critical ? 'Critical' : 'Warning';
  }

  const foot = $('.tile-foot .muted', tile);
  if (foot) foot.textContent = `Restock: ${restockAlerts.length} item(s) · administrator follow-up`;
}

async function refreshAlerts() {
  try {
    const response = await fetch('/api/restock-alerts', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);

    restockAlerts = await response.json();
    renderRestockEvents();
    renderRestockBanner();
    paintRestockTile();
    paintKpis();

    const key = restockAlerts.map((alert) => `${alert.itemId}:${alert.stock}`).join('|');
    if (restockAlerts.length > 0 && key !== lastAlertKey) {
      const critical = restockAlerts.filter((alert) => alert.level === 'Critical');
      const message = critical.length > 0
        ? `Out of stock: ${critical.map((alert) => alert.name).join(', ')}. Restock immediately.`
        : `Restock needed: ${restockAlerts.map((alert) => alert.name).join(', ')}.`;
      showToast(message, critical.length > 0);
    }
    lastAlertKey = key;
  } catch (error) {
    showToast(`Cannot load restock alerts: ${error.message}`, true);
  }
}

refreshAlerts();
setInterval(refreshAlerts, 1000);

// --- actuator commands ----------------------------------------------------
async function sendCommand(deviceId, requestedState) {
  const device = devicesById.get(deviceId);
  const tile = tileFor(deviceId);
  const name = device?.className ?? tile?.querySelector('.name')?.textContent ?? `Device ${deviceId}`;

  if (device?.manualLocked) {
    showToast(`${name} is locked in Automatic mode. Switch to Manual to override.`, true);
    return;
  }

  try {
    const response = await fetch('/api/command', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ deviceId, requestedState, adminUserId: 'admin-01' })
    });

    const result = await response.json();
    if (!response.ok) throw new Error(result.errorMessage || 'Command was rejected.');

    showToast(`${name} set to ${result.confirmedState}.`);
    await refreshDevices();
  } catch (error) {
    showToast(error.message, true);
  }
}

document.addEventListener('click', (event) => {
  const toggle = event.target.closest('[data-toggle]');
  if (toggle) {
    const tile = toggle.closest('.tile');
    const deviceId = Number($('.id', tile).textContent.replace('ID', '').trim());
    const current = devicesById.get(deviceId);
    const requestedState = current?.className === 'VentilationController'
      ? (current?.config?.state === 'Off' ? 'Auto' : 'Off')
      : (current?.config?.state === 'On' ? 'Off' : 'On');
    sendCommand(deviceId, requestedState);
    return;
  }

  const seg = event.target.closest('.seg-btn');
  if (seg) {
    const tile = seg.closest('.tile');
    const deviceId = Number($('.id', tile).textContent.replace('ID', '').trim());
    sendCommand(deviceId, seg.textContent.trim());
    return;
  }

  const alarm = event.target.closest('[data-alarm]');
  if (alarm) {
    const tile = alarm.closest('.tile');
    const deviceId = Number($('.id', tile).textContent.replace('ID', '').trim());
    sendCommand(deviceId, alarm.dataset.alarm);
  }
});

document.addEventListener('change', (event) => {
  const slider = event.target.closest('.slider');
  if (!slider) return;

  const tile = slider.closest('.tile');
  const deviceId = Number($('.id', tile).textContent.replace('ID', '').trim());
  sendCommand(deviceId, slider.value);
});
