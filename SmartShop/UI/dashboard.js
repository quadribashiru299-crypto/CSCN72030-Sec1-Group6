// SmartShop HMI dashboard — live binding to the ASP.NET Core device hub.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

const toast = $('#toast');
let toastTimer;
let devicesById = new Map();
let restockAlerts = [];
let devicesReady = false;
let stockReady = false;

// Only count device samples, never the separate inventory refresh.
let previousWarnings = new Set();
let activeDevices = [];
let lastNoticeKey = '';

function updateDeviceAlerts(devices) {
  const warnings = new Set();
  const active = [];
  for (const device of devices) {
    if (!device.available || ![1, 2].includes(device.status)) continue;
    const urgent = device.status === 2;
    warnings.add(device.id);
    if (!urgent && !previousWarnings.has(device.id)) continue;
    const name = device.name.replace(/([a-z])([A-Z])/g, '$1 $2');
    active.push({ urgent, label: name + ' · Reading out of range', deviceId: device.id });
  }
  previousWarnings = warnings;
  activeDevices = active;
}

function paintNotifications() {
  const rows = activeDevices.slice();
  for (const item of restockAlerts) {
    if (!['Critical', 'Warning'].includes(item.level)) continue;
    rows.push({ urgent: item.level === 'Critical', label: 'Restock ' + item.name, restock: true });
  }
  rows.sort((a,b) => Number(b.urgent) - Number(a.urgent) || a.label.localeCompare(b.label));
  const key = JSON.stringify([devicesReady, stockReady, rows]);
  if (key === lastNoticeKey) return;
  const bell = $('button[popovertarget="liveAlerts"]');
  const badge = $('.badge', bell);
  const count = rows.length;
  badge.hidden = count === 0;
  badge.textContent = String(count);
  bell.setAttribute('aria-label', 'Notifications (' + count + ')');
  $('#noticeState').textContent = !devicesReady || !stockReady
    ? 'Waiting for live data. Alerts may be incomplete or outdated.'
    : count ? count + (count === 1 ? ' active alert' : ' active alerts') : 'No active alerts';
  const list = $('#noticeList');
  const lines = rows.map(row => {
    const li = document.createElement('li');
    if (row.urgent) li.className = 'urgent';
    // Each alert is a button that jumps to what it is about.
    const button = document.createElement('button');
    button.type = 'button';
    button.textContent = (row.urgent ? 'Critical · ' : 'Warning · ') + row.label;
    button.title = row.restock ? 'Open Inventory Management' : 'Show this device';
    button.addEventListener('click', () => goToAlert(row));
    li.append(button);
    return li;
  });
  list.replaceChildren(...lines);
  lastNoticeKey = key;
}

// Clicking an alert closes the panel, scrolls to the device tile (or opens
// Inventory Management for a restock alert) and highlights it briefly.
function goToAlert(row) {
  const panel = $('#liveAlerts');
  if (panel && panel.hidePopover) panel.hidePopover();

  let target;
  if (row.restock) {
    target = $('#stockPanel');
    if (target) target.open = true;
  } else {
    target = tileFor(row.deviceId);
  }
  if (!target) return;

  // Clear a search filter that might be hiding the tile.
  const searchBox = $('#deviceSearch');
  if (searchBox && searchBox.value) {
    searchBox.value = '';
    searchBox.dispatchEvent(new Event('input'));
  }

  target.scrollIntoView({ behavior: 'smooth', block: 'center' });
  target.classList.remove('alert-focus');
  void target.offsetWidth; // restart the highlight if clicked twice
  target.classList.add('alert-focus');
  setTimeout(() => target.classList.remove('alert-focus'), 2200);
  if (!target.hasAttribute('tabindex')) target.setAttribute('tabindex', '-1');
  target.focus({ preventScroll: true });
}

let baseWarnings = 0;
let baseCritical = 0;
let lastAlertKey = '';
// 当前控制模式：Manual 手动 或 Automatic 自动，默认手动
let controlMode = 'Manual';

// 自动模式下锁定的设备编号：8 灯光，11 门锁，12 警报
const LOCKED_IN_AUTOMATIC = [8, 11, 12];

// 判断这个设备是否被锁住
function isDeviceLocked(deviceId) {
  // 手动模式：谁都不锁
  if (controlMode !== 'Automatic') {
    return false;
  }
  // 自动模式：逐个核对名单
  for (let i = 0; i < LOCKED_IN_AUTOMATIC.length; i++) {
    if (LOCKED_IN_AUTOMATIC[i] === deviceId) {
      return true;
    }
  }
  return false;
}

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

  if (device.id === 8 || device.id === 9) showEquipment(tile, device);
  if (device.id === 11) showEntrance(tile, device.available ? state : 'Unknown');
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
  updateDeviceAlerts(devices);
  devicesReady = true;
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
  paintNotifications();
  const kpis = $$('.kpi');
  const warnings = baseWarnings + restockAlerts.filter((alert) => alert.level === 'Warning').length;
  const critical = baseCritical + restockAlerts.filter((alert) => alert.level === 'Critical').length;
  if (kpis[1]) $('strong', kpis[1]).textContent = String(warnings);
  if (kpis[2]) $('strong', kpis[2]).textContent = String(critical);
}

// --- manual / automatic control mode --------------------------------------
function paintLocking(devices) {
  for (let i = 0; i < devices.length; i++) {
    const device = devices[i];
    const tile = tileFor(device.id);
    if (!tile) continue;

    const locked = isDeviceLocked(device.id) || !!device.manualLocked;
    tile.classList.toggle('is-locked', locked);

    const controls = tile.querySelectorAll('.slider, .seg-btn, [data-toggle], [data-alarm], .btn');
    for (let j = 0; j < controls.length; j++) {
      controls[j].disabled = locked;
    }

    let note = tile.querySelector('.locked-note');
    const foot = tile.querySelector('.tile-foot');
    if (locked) {
      if (!note) {
        note = document.createElement('span');
        note.className = 'locked-note muted small';
        if (foot) foot.appendChild(note);
      }
      note.textContent = 'Automatic · manual locked';
    } else if (note) {
      note.remove();
    }
  }
}

async function refreshControlMode() {
  try {
    const response = await fetch('/api/control-mode', { cache: 'no-store' });
    if (!response.ok) throw new Error('HTTP ' + response.status);
    const data = await response.json();
    controlMode = data.mode || 'Manual';
  } catch (error) {
    // 后端还没提供该端点时，用默认 Manual 兜底，页面照常能跑
    controlMode = 'Manual';
  }

  const buttons = document.querySelectorAll('.mode-btn');
  for (let k = 0; k < buttons.length; k++) {
    buttons[k].classList.toggle('is-on', buttons[k].dataset.mode === controlMode);
  }
}

const modeButtons = document.querySelectorAll('.mode-btn');
for (let m = 0; m < modeButtons.length; m++) {
  modeButtons[m].addEventListener('click', async function () {
    const mode = this.dataset.mode;
    if (mode === controlMode) return;

    // 先在前端本地切换，保证没有后端接口时也能演示锁定/解锁
    controlMode = mode;
    const allButtons = document.querySelectorAll('.mode-btn');
    for (let n = 0; n < allButtons.length; n++) {
      allButtons[n].classList.toggle('is-on', allButtons[n].dataset.mode === controlMode);
    }
    showToast('Control mode: ' + controlMode + '.');

    // 再尝试同步到后端；后端没接口就忽略，不影响本地状态
    try {
      await fetch('/api/control-mode', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ mode: mode })
      });
    } catch (err) {
      // 后端不可用，保留本地模式
    }

    await refreshDevices();
  });
}

async function refreshDevices() {
  try {
    const response = await fetch('/api/devices', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    applySnapshot(await response.json());
  } catch (error) {
    for (const id of [8,9]) {
      const host = tileFor(id);
      if (host) showEquipment(host, {id, available:false});
    }
    const entrance = tileFor(11);
    if (entrance) showEntrance(entrance, 'Unknown');
    previousWarnings.clear();
    devicesReady = false;
    paintNotifications();
    showToast(`Cannot reach device hub: ${error.message}`, true);
  }
}

refreshControlMode();
refreshDevices();
setInterval(refreshDevices, 1000);

// --- event log ------------------------------------------------------------
// Real events from /api/events (newest first). Restock items stay on top.
let logFailures = 0;

function eventItem(entry) {
  const li = document.createElement('li');
  li.className = `event ${entry.level}`;
  const time = new Date(entry.timestamp).toLocaleTimeString();
  li.innerHTML = `
    <span class="ico"></span>
    <div>
      <strong>${escapeHtml(entry.title)}</strong>
      <em>${escapeHtml(entry.detail)}</em>
    </div>
    <time>${time}</time>`;
  return li;
}

function fillLogPanel(name, entries) {
  const panel = $(`.events[data-panel="${name}"]`);
  if (!panel) return;
  panel.querySelectorAll('.event:not(.restock-event)').forEach((el) => el.remove());
  const fragment = document.createDocumentFragment();
  entries.forEach((entry) => fragment.append(eventItem(entry)));
  panel.append(fragment);
}

function setLogStatus(online) {
  const pill = $('#logStatus');
  if (!pill) return;
  pill.className = `pill ${online ? 'ok' : 'unavail'} live`;
  pill.innerHTML = `<i class="dot"></i>${online ? 'Streaming' : 'Offline'}`;
}

async function refreshEvents() {
  try {
    const response = await fetch('/api/events?limit=50', { cache: 'no-store' });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    const entries = await response.json();

    fillLogPanel('all', entries);
    fillLogPanel('alerts', entries.filter((e) => e.kind === 'alert'));
    fillLogPanel('commands', entries.filter((e) => e.kind === 'command'));

    const count = entries.length + restockAlerts.length;
    $('#logCount').textContent = `Showing ${count} recent event${count === 1 ? '' : 's'}`;
    $('#eventsEmpty').hidden = count > 0;
    $('#eventsEmpty').textContent = 'No events yet. Changes and commands will appear here.';
    setLogStatus(true);
    logFailures = 0;
  } catch (error) {
    setLogStatus(false);
    // One toast when the log goes offline, not one per second.
    if (++logFailures === 1) showToast(`Cannot load event log: ${error.message}`, true);
  }
}

refreshEvents();
setInterval(refreshEvents, 1000);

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
    stockReady = true;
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
    stockReady = false;
    paintNotifications();
    showToast(`Cannot load restock alerts: ${error.message}`, true);
  }
}

refreshAlerts();
setInterval(refreshAlerts, 1000);

// --- actuator commands ----------------------------------------------------
async function sendCommand(deviceId, requestedState) {
  const device = devicesById.get(deviceId);
  const tile = tileFor(deviceId);

  let name;
  if (device && device.className) {
    name = device.className;
  } else if (tile && tile.querySelector('.name')) {
    name = tile.querySelector('.name').textContent;
  } else {
    name = 'Device ' + deviceId;
  }

  if (isDeviceLocked(deviceId) || (device && device.manualLocked)) {
    showToast(name + ' is locked in Automatic mode. Switch to Manual to override.', true);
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


// Restock the same inventory used by the customer kiosk.
const products = {'MILK-1L':'Milk 1 L', BREAD:'Bread', 'EGGS-12':'Eggs (12)',
  'COFFEE-BEAN':'Coffee Beans', 'WATER-1L':'Water 1 L', APPLE:'Apple'};
const stockPanel = $('#stockPanel');
const stockMessage = $('#stockMessage');
let stockVersion = 0;

function createStockRow(id) {
  const row = document.createElement('form');
  const name = products[id] || id;
  row.innerHTML = '<strong></strong><span></span><label>Add <input type="number" min="1" max="100" required value="1"></label><button>Restock</button>';
  $('strong', row).textContent = name;
  const input = $('input', row);
  const button = $('button', row);
  input.setAttribute('aria-label', 'Units to add for ' + name);
  row.addEventListener('submit', async event => {
    event.preventDefault();
    if (button.disabled) return;
    const quantity = input.valueAsNumber;
    button.disabled = input.disabled = true;
    try {
      const response = await fetch('/api/restock', {
        method: 'POST', headers: {'Content-Type':'application/json'},
        body: JSON.stringify({itemId:id, quantity})
      });
      const result = await response.json();
      if (!response.ok) {
        stockMessage.textContent = result.message || 'Check the quantity.';
        return;
      }
      stockMessage.textContent = name + ' · Added ' + quantity + ' · ' + result.stock + ' in stock';
      input.value = '1';
      refreshStock();
      refreshAlerts();
      refreshDevices();
    } catch {
      stockMessage.textContent = 'Check the current stock before trying again.';
    } finally {
      button.disabled = input.disabled = false;
    }
  });
  $('#stockRows').append(row);
  return row;
}

const stockRows = new Map();
async function refreshStock() {
  if (!stockPanel.open) return;
  const version = ++stockVersion;
  try {
    const response = await fetch('/api/kiosk/inventory', {cache:'no-store'});
    if (!response.ok) throw new Error();
    const inventory = await response.json();
    if (version !== stockVersion) return;
    let total = 0;
    for (const [id, count] of Object.entries(inventory)) {
      if (!stockRows.has(id)) stockRows.set(id, createStockRow(id));
      $('span', stockRows.get(id)).textContent = count + ' in stock';
      total += count;
    }
    $('#room').textContent = total + ' / 100 units';
  } catch {
    if (version === stockVersion) $('#room').textContent = 'Inventory unavailable';
  }
}
stockPanel.addEventListener('toggle', refreshStock);
setInterval(refreshStock, 1000);
