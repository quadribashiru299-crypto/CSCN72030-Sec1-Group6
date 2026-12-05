// SmartShop kiosk screen — presentation-only simulation.
// Mirrors KioskPurchaseSimulator behaviour (REQ-KSK-001/002) without touching
// the device objects or SQLite: the stock counter, the checkout activity and
// the telemetry cards are all local state.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

const STATION_ID = 1;
let activityCount = 0;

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

$$('.product').forEach((card) => {
  const button = $('.buy', card);

  button.addEventListener('click', () => {
    const sku = card.dataset.sku;
    const name = card.dataset.name;
    const warnAt = Number(card.dataset.warn);
    const before = Number(card.dataset.stock);

    if (before <= 0) return;

    const after = before - 1;
    card.dataset.stock = String(after);
    $('.stock strong', card).textContent = String(after);

    const status = statusFor(after, warnAt);
    paintPill(card, status);
    button.disabled = after === 0;

    activityCount += 1;

    // --- Last purchase panel ---
    $('#empty').hidden = true;
    $('#confirm').hidden = false;
    $('#confirmText').textContent = `Purchased 1 unit of ${sku} at station ${STATION_ID}.`;

    $('#telemetry').hidden = false;
    $('#shelfFrom').textContent = String(before);
    $('#shelfTo').textContent = String(after);
    $('#shelfState').textContent = status.label;
    $('#actCount').textContent = String(activityCount);
    $('#actTime').textContent = now();
    $('#actPrev').textContent = String(activityCount - 1);
    $('#actNow').textContent = String(activityCount);

    const threshold = $('#threshold');
    if (status.cls === 'normal' || status.cls === 'ok') {
      threshold.hidden = true;
    } else {
      threshold.hidden = false;
      threshold.textContent = `Below warning threshold (${warnAt + 1})`;
    }

    $('#sideSub').textContent = 'Latest simulation event';

    // --- banner under the grid ---
    const banner = $('#banner');
    banner.hidden = false;
    banner.classList.toggle('is-warn', status.cls !== 'ok');
    banner.textContent = status.cls === 'ok'
      ? 'Stock reduced · Checkout activity published'
      : `Stock reduced · ${name} is now ${status.label.toLowerCase()} · Checkout activity published`;

    // --- status bar mirrors the published PurchaseEvent ---
    $('#statusText').textContent =
      `PurchaseEvent { ItemId: ${sku}, QuantityDelta: -1, StationId: ${STATION_ID} }`;
  });
});