// SmartShop floor plan — mock data matching the dashboard tiles.
// Clicking a marker opens the same detail/controls the device grid would show.

const devices = {
  "01": { name: "StoreTemperatureSensor", kind: "sensor", value: "28.4", unit: "°C", status: "warn", state: "Warning", updated: "Updated 4s ago" },
  "02": { name: "RefrigeratorTemperature", kind: "sensor", value: "3.8", unit: "°C", status: "ok", state: "Normal", updated: "Updated 4s ago" },
  "03": { name: "CheckoutSensor", kind: "sensor", value: "3", unit: "count", status: "ok", state: "Normal", updated: "Updated 4s ago" },
  "04": { name: "ShelfStockSensor", kind: "sensor", value: "12", unit: "count", status: "warn", state: "Warning", updated: "Updated 4s ago" },
  "05": { name: "OccupancySensor", kind: "sensor", value: "41", unit: "people", status: "ok", state: "Normal", updated: "Updated 4s ago" },
  "06": { name: "ShockSensor", kind: "sensor", value: "0.02", unit: "g", status: "ok", state: "Normal", updated: "Updated 4s ago" },
  "07": { name: "SmokeDetector", kind: "sensor", value: "8.0", unit: "%", status: "crit", state: "Critical", updated: "Updated 4s ago" },
  "08": { name: "LightingController", kind: "actuator", state: "On", detail: "80% brightness", since: "Since 14:02 · confirmed", level: 80 },
  "09": { name: "VentilationController", kind: "actuator", state: "On", detail: "62% fan speed", since: "Since 14:31 · confirmed", level: 62 },
  // Live from /api/checkout-station; no state is shown until the first confirmed reading.
  "10": { name: "CheckoutStationController", kind: "actuator", state: null, status: "unavail", available: false, override: false, pending: false, updated: "Waiting for first reading…" },
  "11": { name: "EntranceLockController", kind: "actuator", state: "Unavailable", status: "unavail", segs: ["Locked", "Unlocked"], since: "Waiting for simulator" },
  "12": { name: "AlarmController", kind: "actuator", state: "Inactive", alarm: true, since: "Since 14:33 · confirmed" }
};

const detail = document.getElementById("detail");
const toast = document.getElementById("toast");
const markers = [...document.querySelectorAll(".marker")];
let selected = null;

// Devices whose detail panel is driven by live data from the server.
const liveRenderers = { "10": renderCheckout };

function showToast(message, isError = false) {
  toast.textContent = message;
  toast.classList.toggle("is-error", isError);
  toast.hidden = false;
  clearTimeout(showToast.timer);
  showToast.timer = setTimeout(() => { toast.hidden = true; }, 4500);
}

// marker colour = status
markers.forEach((marker) => {
  const id = marker.dataset.id;
  marker.dataset.status = devices[id].status ?? "ok";
  marker.addEventListener("click", () => select(id));
});

function select(id) {
  selected = id;
  markers.forEach((m) => m.classList.toggle("is-selected", m.dataset.id === id));
  render(id);
}

function statusPill(device) {
  const cls = device.status === "ok" ? "ok" : device.status;
  const label = device.state ?? (device.state = device.status === "ok" ? "Normal" : "Warning");
  return `<span class="pill ${cls}">${label}</span>`;
}

function render(id) {
  const device = devices[id];

  if (liveRenderers[id]) {
    liveRenderers[id](id);
    return;
  }

  if (device.kind === "sensor") {
    detail.innerHTML = `
      <h2>${device.name}</h2>
      <span class="id">ID ${id}</span>
      <div class="value"><strong>${device.value}</strong><span>${device.unit}</span></div>
      ${statusPill(device)}
      <div class="meta"><span>${device.updated}</span><span>Simulation file · device ${id}</span></div>
      <p class="hint">Sensor values are read-only.</p>`;
    return;
  }

  if (device.alarm) {
    detail.innerHTML = `
      <h2>${device.name}</h2>
      <span class="id">ID ${id}</span>
      <div class="value"><strong>${device.state}</strong></div>
      <div class="meta"><span>${device.since}</span></div>
      <div class="controls">
        <div class="row">
          <button class="btn primary" data-alarm="Active">Activate</button>
          <button class="btn ghost" data-alarm="Inactive">Deactivate</button>
        </div>
      </div>`;
    detail.querySelectorAll("[data-alarm]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const state = btn.dataset.alarm;
        device.state = state;
        device.since = "Since 14:36 · confirmed";
        showToast(`Alarm confirmed ${state}. Saved audit entry #42.`);
        render(id);
      });
    });
    return;
  }
  if (device.segs) {
    const seg = device.segs
      .map((s) => `<button class="seg-btn ${s === device.state ? "is-on" : ""}" data-seg="${s}">${s}</button>`)
      .join("");
    detail.innerHTML = `
      <h2>${device.name}</h2>
      <span class="id">ID ${id}</span>
      <div class="seg" role="group">${seg}</div>
      <div class="meta"><span>${device.since}</span></div>`;
    detail.querySelectorAll("[data-seg]").forEach((btn) => {
      btn.addEventListener("click", () => {
        device.state = btn.dataset.seg;
        device.since = "Since 14:36 · confirmed";
        showToast(`${device.name} set to ${device.state}. Saved audit entry #43.`);
        render(id);
      });
    });
    return;
  }

  detail.innerHTML = `
    <h2>${device.name}</h2>
    <span class="id">ID ${id}</span>
    <div class="value"><strong>${device.state}</strong><span>${device.detail}</span></div>
    <input class="slider" type="range" min="0" max="100" value="${device.level}" aria-label="Level" />
    <div class="meta"><span>${device.since}</span></div>
    <div class="row"><button class="btn ghost" id="toggleOnOff" type="button">Turn ${device.state === "On" ? "off" : "on"}</button></div>`;

  const slider = detail.querySelector(".slider");
  slider.style.background = `linear-gradient(to right, var(--accent) ${device.level}%, var(--border) ${device.level}%)`;
  slider.addEventListener("input", () => {
    device.level = Number(slider.value);
    device.detail = `${device.level}% ${device.name === "LightingController" ? "brightness" : "fan speed"}`;
    slider.style.background = `linear-gradient(to right, var(--accent) ${device.level}%, var(--border) ${device.level}%)`;
    detail.querySelector(".value span").textContent = device.detail;
  });

  detail.querySelector("#toggleOnOff").addEventListener("click", () => {
    device.state = device.state === "On" ? "Off" : "On";
    device.since = "Since 14:36 · confirmed";
    showToast(`${device.name} turned ${device.state.toLowerCase()}. Saved audit entry #43.`);
    render(id);
  });
}

select("07");
async function refreshOccupancy() {
  const device = devices["05"];
  try {
    const response = await fetch("/api/occupancy", { cache: "no-store" });
    if (!response.ok) throw new Error("Occupancy request failed");

    const reading = await response.json();
    if (!reading.isDataAvailable || !Number.isInteger(reading.value)) {
      throw new Error("Occupancy reading unavailable");
    }

    device.value = String(reading.value);
    device.state = ["Normal", "Warning", "Critical"][reading.status] ?? "Unknown";
    device.status = ["ok", "warn", "crit"][reading.status] ?? "unavail";
    device.updated = "Simulator · " + new Date(reading.timestamp).toLocaleTimeString();
  } catch {
    device.value = "—";
    device.state = "Unavailable";
    device.status = "unavail";
    device.updated = "No current reading";
  }

  const marker = markers.find((m) => m.dataset.id === "05");
  if (marker) marker.dataset.status = device.status;
  if (selected === "05") render("05");
  setTimeout(refreshOccupancy, 1000);
}

refreshOccupancy();
async function refreshEntranceLock() {
  const device = devices["11"];
  const previousState = device.state;
  const previousStatus = device.status;
  const previousSince = device.since;

  try {
    const response = await fetch("/api/entrance-lock", { cache: "no-store" });
    if (!response.ok) throw new Error("Lock reading request failed");

    const reading = await response.json();
    if (reading.isDataAvailable !== true || ![0, 1].includes(reading.value)) {
      throw new Error("Lock reading unavailable");
    }

    device.state = reading.value === 1 ? "Locked" : "Unlocked";
    device.status = ["ok", "warn", "crit"][reading.status] ?? "unavail";

    if (device.state !== previousState || previousStatus === "unavail") {
      device.since = "Observed at " + new Date(reading.timestamp).toLocaleTimeString();
    }
  } catch {
    device.state = "Unavailable";
    device.status = "unavail";
    device.since = "No current reading";
  }

  const marker = markers.find((m) => m.dataset.id === "11");
  if (marker) marker.dataset.status = device.status;

  if (selected === "11" &&
      (device.state !== previousState ||
       device.status !== previousStatus ||
       device.since !== previousSince)) {
    render("11");
  }

  setTimeout(refreshEntranceLock, 1000);
}

refreshEntranceLock();

// --- Checkout station (ID 10) detail panel ---------------------------------
// REQ-CTL-005: an administrator opens or closes the lane from the panel.
// REQ-CTL-007: the panel only shows a new state after the controller confirms it.

// TODO(T23 login): use the signed-in administrator's ID once role login is merged.
const ADMIN_USER_ID = "admin-01";
const CHECKOUT_ID = "10";
let checkoutVersion = 0; // bumped by commands so an older poll never overwrites a confirmed result

function renderCheckout(id) {
  detail.innerHTML = `
    <h2>Checkout Station</h2>
    <span class="id">ID ${id} · CheckoutStationController</span>
    <div class="value"><strong data-field="state"></strong><span data-field="lane"></span></div>
    <span class="pill" data-field="pill"></span>
    <div class="controls">
      <div class="seg" role="group" aria-label="Set checkout lane">
        <button class="seg-btn" type="button" data-seg="Open">Open</button>
        <button class="seg-btn" type="button" data-seg="Closed">Closed</button>
      </div>
      <p class="hint" data-field="source"></p>
      <div class="row" data-field="resume-row">
        <button class="btn ghost" type="button" data-action="resume">Resume simulation</button>
      </div>
    </div>
    <div class="meta"><span data-field="updated"></span><span>Simulation file · device ${id}</span></div>`;

  detail.querySelectorAll("[data-seg]").forEach((btn) => {
    btn.addEventListener("click", () => sendCheckoutCommand(btn.dataset.seg));
  });
  detail.querySelector('[data-action="resume"]').addEventListener("click", resumeCheckoutSimulation);
  updateCheckoutPanel();
}

// Only text that actually changed is touched, so polling does not steal focus
// or make the aria-live panel re-announce every second.
function setText(el, text) {
  if (el && el.textContent !== text) el.textContent = text;
}

function updateCheckoutPanel() {
  if (selected !== CHECKOUT_ID) return;
  const field = (name) => detail.querySelector(`[data-field="${name}"]`);
  if (!field("state")) return;

  const d = devices[CHECKOUT_ID];
  setText(field("state"), d.state ?? "—");
  setText(field("lane"),
    d.state === "Open" ? "lane accepting customers" :
    d.state === "Closed" ? "lane closed" : "no reading yet");

  const pill = field("pill");
  const pillClass = d.pending ? "warn" : d.available ? "ok" : "unavail";
  setText(pill, d.pending ? "Waiting for confirmation…" : d.available ? "Normal" : d.state ? "Unavailable · last known state" : "Unavailable");
  pill.className = `pill ${pillClass}`;

  detail.querySelectorAll("[data-seg]").forEach((btn) => {
    const isCurrent = btn.dataset.seg === d.state;
    btn.classList.toggle("is-on", isCurrent);
    btn.setAttribute("aria-pressed", String(isCurrent));
    btn.disabled = d.pending || isCurrent;
  });

  setText(field("source"), d.override
    ? "Manual override: the simulation file is paused for this lane."
    : "Following the simulation file. Choosing a state takes manual control.");

  const resumeRow = field("resume-row");
  resumeRow.style.display = d.override ? "" : "none";
  resumeRow.querySelector("button").disabled = d.pending;

  setText(field("updated"), d.updated);
}

function applyCheckoutView(view) {
  const d = devices[CHECKOUT_ID];
  const telemetry = view.telemetry ?? {};
  d.state = view.state ?? d.state;
  d.available = telemetry.isDataAvailable === true;
  d.override = view.isManualOverride === true;
  d.status = d.available ? "ok" : "unavail";
  const time = telemetry.timestamp ? new Date(telemetry.timestamp).toLocaleTimeString() : "unknown time";
  d.updated = `${d.override ? "Admin override" : "Simulator"} · ${time}`;
}

function paintCheckout() {
  const marker = markers.find((m) => m.dataset.id === CHECKOUT_ID);
  if (marker) marker.dataset.status = devices[CHECKOUT_ID].status;
  updateCheckoutPanel();
}

async function refreshCheckout() {
  const d = devices[CHECKOUT_ID];
  const version = checkoutVersion;

  if (!d.pending) {
    try {
      const response = await fetch("/api/checkout-station", { cache: "no-store" });
      if (!response.ok) throw new Error("Checkout station request failed");
      const view = await response.json();
      if (version === checkoutVersion) applyCheckoutView(view);
    } catch {
      if (version === checkoutVersion) {
        d.available = false;
        d.status = "unavail";
        d.updated = "No current reading";
      }
    }
    paintCheckout();
  }

  setTimeout(refreshCheckout, 1000);
}

async function postCheckout(path, body) {
  const response = await fetch(path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const data = await response.json().catch(() => null);
  return { ok: response.ok, data };
}

async function sendCheckoutCommand(requestedState) {
  const d = devices[CHECKOUT_ID];
  if (d.pending || requestedState === d.state) return;

  d.pending = true;
  checkoutVersion++;
  paintCheckout();

  try {
    const { ok, data } = await postCheckout("/api/checkout-station/command",
      { requestedState, adminUserId: ADMIN_USER_ID });
    if (data?.station) applyCheckoutView(data.station);

    if (ok && data?.isSuccess) {
      showToast(`Checkout Station confirmed ${data.confirmedState}.`);
    } else {
      showToast(data?.errorMessage ?? data?.error ?? "The checkout station did not confirm the change. The lane state is unchanged.", true);
    }
  } catch {
    showToast("Could not reach the checkout station. The lane state is unchanged.", true);
  } finally {
    d.pending = false;
    checkoutVersion++;
    paintCheckout();
  }
}

async function resumeCheckoutSimulation() {
  const d = devices[CHECKOUT_ID];
  if (d.pending) return;

  d.pending = true;
  checkoutVersion++;
  paintCheckout();

  try {
    const { ok, data } = await postCheckout("/api/checkout-station/resume");
    if (!ok || !data) throw new Error("Resume failed");
    applyCheckoutView(data);
    showToast("Checkout Station is following the simulation file again.");
  } catch {
    showToast("Could not resume the simulation. The lane stays on manual override.", true);
  } finally {
    d.pending = false;
    checkoutVersion++;
    paintCheckout();
  }
}

refreshCheckout();
