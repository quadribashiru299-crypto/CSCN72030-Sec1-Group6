// SmartShop kiosk — purchase flow connected to the backend shelf stock and checkout sensors.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

const STATION_ID = 1;

const signOut = document.getElementById('signOut');
if (signOut) signOut.addEventListener('click', () => { window.location.href = 'login.html'; });

// Count confirmed purchases on this page, independently of store telemetry.
const purchases = new Map();
function renderPurchases() {
  const list = $('#itemCounts');
  list.replaceChildren();
  let total = 0;
  for (const {name, quantity} of purchases.values()) {
    total += quantity;
    const row = document.createElement('li');
    const count = document.createElement('strong');
    count.textContent = '× ' + quantity;
    row.append(name, count);
    list.append(row);
  }
  $('#itemTotal').textContent = total + (total === 1 ? ' item' : ' items');
}
function recordPurchase(card) {
  const {sku, name} = card.dataset;
  const quantity = (purchases.get(sku)?.quantity ?? 0) + 1;
  purchases.set(sku, {name, quantity});
  renderPurchases();
}
window.addEventListener('pageshow', event => {
  if (event.persisted) window.location.reload();
});

let activityCount = 0;
let lastCheckoutValue = null;

function now() {
  return new Date().toTimeString().slice(0, 8);
}

function tick() {
  const time = now();
  $('#clock').textContent = time;
  $('#clock2').textContent = time;
}
tick();
setInterval(tick, 1000);

function statusFor(stock, warnAt) {
  if (stock <= 0) return { cls: 'crit', label: 'Out of stock' };
  if (stock <= warnAt) return { cls: 'warn', label: 'Warning' };
  return { cls: 'ok', label: 'Normal' };
}

function paintPill(card, status) {
  const pill = $('.pill', card);
  pill.className = `pill ${status.cls}`;
  pill.textContent = status.label;
}

function renderCard(card, stock) {
  const warnAt = Number(card.dataset.warn);
  const status = statusFor(stock, warnAt);

  card.dataset.stock = String(stock);
  $('.stock strong', card).textContent = String(stock);
  paintPill(card, status);
  $('.buy', card).disabled = stock <= 0;
}

async function refreshInventory() {
  const response = await fetch('/api/kiosk/inventory', { cache: 'no-store' });
  if (!response.ok) throw new Error('Inventory request failed.');

  const inventory = await response.json();
  $$('.product').forEach((card) => {
    const sku = card.dataset.sku;
    if (Object.prototype.hasOwnProperty.call(inventory, sku)) {
      renderCard(card, Number(inventory[sku]));
    }
  });
}

async function refreshCheckout() {
  const response = await fetch('/api/devices', { cache: 'no-store' });
  if (!response.ok) throw new Error('Telemetry request failed.');

  const devices = await response.json();
  const checkout = devices.find((device) => device.id === 3);
  if (checkout?.value !== undefined && checkout?.value !== null) {
    activityCount = Number(checkout.value);
    lastCheckoutValue = activityCount;
  }
}

async function loadLiveState() {
  try {
    await Promise.all([refreshInventory(), refreshCheckout()]);
  } catch (error) {
    $('#statusText').textContent = error.message;
  }
}

function paintPurchasePanel(card, before, after, status) {
  const sku = card.dataset.sku;
  const name = card.dataset.name;

  $('#empty').hidden = true;
  $('#confirm').hidden = false;
  $('#confirmText').textContent = `Purchased 1 unit of ${sku} at station ${STATION_ID}.`;

  $('#telemetry').hidden = false;
  $('#shelfFrom').textContent = String(before);
  $('#shelfTo').textContent = String(after);
  $('#shelfState').textContent = status.label;
  $('#actCount').textContent = String(activityCount);
  $('#actTime').textContent = now();
  $('#actPrev').textContent = String(Math.max(activityCount - 1, 0));
  $('#actNow').textContent = String(activityCount);

  const threshold = $('#threshold');
  if (status.cls === 'ok') {
    threshold.hidden = true;
  } else {
    threshold.hidden = false;
    threshold.textContent = `Below warning threshold (${Number(card.dataset.warn) + 1})`;
  }

  $('#sideSub').textContent = 'Latest simulation event';

  const banner = $('#banner');
  banner.hidden = false;
  banner.classList.toggle('is-warn', status.cls !== 'ok');
  banner.textContent = status.cls === 'ok'
    ? 'Stock reduced · Checkout activity published'
    : `Stock reduced · ${name} is now ${status.label.toLowerCase()} · Checkout activity published`;

  $('#statusText').textContent =
    `PurchaseEvent { ItemId: ${sku}, QuantityDelta: -1, StationId: ${STATION_ID} }`;
}

$$('.product').forEach((card) => {
  const button = $('.buy', card);

  button.addEventListener('click', async () => {
    const sku = card.dataset.sku;
    const warnAt = Number(card.dataset.warn);
    const before = Number(card.dataset.stock);

    if (before <= 0) return;
    button.disabled = true;

    let confirmed = false;
    try {
      const response = await fetch('/api/kiosk/purchase', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ itemId: sku, stationId: STATION_ID })
      });

      const result = await response.json();
      if (!response.ok) throw new Error(result.message || 'Purchase was rejected.');

      confirmed = true;
      recordPurchase(card);
      if (result.checkoutTelemetry?.value !== undefined && result.checkoutTelemetry?.value !== null) {
        activityCount = Number(result.checkoutTelemetry.value);
      }

      await refreshInventory();
      await refreshCheckout();

      const after = Number(card.dataset.stock);
      paintPurchasePanel(card, before, after, statusFor(after, warnAt));
    } catch (error) {
      button.disabled = false;
      if (confirmed) {
        $('#banner').hidden = false;
        $('#banner').textContent = 'Purchase confirmed. Waiting for stock to refresh.';
        return;
      }
      $('#banner').hidden = false;
      $('#banner').classList.add('is-warn');
      $('#banner').textContent = error.message;
      $('#statusText').textContent = `Purchase failed: ${error.message}`;
    }
  });
});

loadLiveState();
setInterval(loadLiveState, 1000);

