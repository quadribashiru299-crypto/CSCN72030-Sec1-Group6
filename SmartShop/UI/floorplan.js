// SmartShop floor plan — mock data matching the dashboard tiles.
// Clicking a marker opens the same detail/controls the device grid would show.

const devices = {
  "01": { name: "StoreTemperatureSensor", kind: "sensor", value: "28.4", unit: "°C", status: "warn", state: "Warning", updated: "No live data yet · sample value" },
  "02": { name: "RefrigeratorTemperature", kind: "sensor", value: "3.8", unit: "°C", status: "ok", state: "Normal", updated: "No live data yet · sample value" },
  "03": { name: "CheckoutSensor", kind: "sensor", value: "3", unit: "count", status: "ok", state: "Normal", updated: "No live data yet · sample value" },
  "04": { name: "ShelfStockSensor", kind: "sensor", value: "12", unit: "count", status: "warn", state: "Warning", updated: "No live data yet · sample value" },
  "05": { name: "OccupancySensor", kind: "sensor", value: "41", unit: "people", status: "ok", state: "Normal", updated: "No live data yet · sample value" },
  "06": { name: "ShockSensor", kind: "sensor", value: "0.02", unit: "g", status: "ok", state: "Normal", updated: "No live data yet · sample value" },
  "07": { name: "SmokeDetector", kind: "sensor", value: "8.0", unit: "%", status: "crit", state: "Critical", updated: "No live data yet · sample value" },
  "08": { name: "LightingController", kind: "actuator", state: "On", detail: "80% brightness", since: "No live data yet · sample state", level: 80 },
  // Live from /api/ventilation (mode + fan speed); nothing shown until the first reading.
  "09": { name: "VentilationController", kind: "actuator", state: null, value: null, status: "unavail", available: false, override: false, pending: false, updated: "Waiting for first reading…" },
  // Live from /api/checkout-station; no state is shown until the first confirmed reading.
  "10": { name: "CheckoutStationController", kind: "actuator", state: null, status: "unavail", available: false, override: false, pending: false, updated: "Waiting for first reading…" },
  "11": { name: "EntranceLockController", kind: "actuator", state: "Unavailable", status: "unavail", segs: ["Locked", "Unlocked"], since: "Waiting for simulator" },
  // Live from /api/alarm; no state is shown until the first confirmed reading.
  "12": { name: "AlarmController", kind: "actuator", state: null, status: "unavail", available: false, override: false, pending: false, updated: "Waiting for first reading…" }
};

const detail = document.getElementById("detail");
const toast = document.getElementById("toast");
const markers = [...document.querySelectorAll(".marker")];
let selected = null;

// Devices whose detail panel is driven by live data from the server
// (renderLiveController and LIVE_CONTROLLERS are defined further down).
const liveRenderers = { "09": renderLiveController, "10": renderLiveController, "12": renderLiveController };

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
        device.since = `Changed on screen at ${new Date().toLocaleTimeString()} · not sent to the device`;
        showToast(`${device.name} changed on screen only. It is not connected to the device yet.`);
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
    device.since = `Changed on screen at ${new Date().toLocaleTimeString()} · not sent to the device`;
    showToast(`${device.name} changed on screen only. It is not connected to the device yet.`);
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

// --- Live controller detail panels (ventilation 09, checkout 10, alarm 12) --
// REQ-CTL-005/006: an administrator changes the state from the panel.
// REQ-CTL-007: the panel only shows a new state after the controller confirms it.
// To add a controller: give it an entry here, an entry in liveRenderers, and
// a LiveController in SmartShop.Web/Program.cs.

// TODO(T23 login): use the signed-in administrator's ID once role login is merged.
const ADMIN_USER_ID = "admin-01";

const LIVE_CONTROLLERS = {
  "09": {
    title: "Ventilation",
    api: "/api/ventilation",
    states: ["Off", "Auto", "Cool", "Boost", "Heat"],
    groupLabel: "Set ventilation mode",
    // No simulation file yet: the controller holds whatever an admin last set.
    simulated: false,
    slider: { label: "Fan speed", unit: "%" },
    describe: (s, d) => (s ? (s === "Off" ? `fan stopped · set to ${d.value ?? 0}%` : `fan ${d.value ?? 0}%`) : "no reading yet"),
    look: (s) => (s === "Off" ? { status: "ok", label: "Stopped" } : { status: "ok", label: "Running" })
  },
  "10": {
    title: "Checkout Station",
    api: "/api/checkout-station",
    states: ["Open", "Closed"],
    groupLabel: "Set checkout lane",
    describe: (s) => (s === "Open" ? "lane accepting customers" : s === "Closed" ? "lane closed" : "no reading yet"),
    look: () => ({ status: "ok", label: "Normal" })
  },
  "12": {
    title: "Alarm",
    api: "/api/alarm",
    states: ["Active", "Inactive"],
    buttonLabels: { Active: "Activate", Inactive: "Deactivate" },
    groupLabel: "Set alarm",
    describe: (s) => (s === "Active" ? "alarm sounding" : s === "Inactive" ? "alarm silent" : "no reading yet"),
    look: (s) => (s === "Active" ? { status: "crit", label: "Alarm active" } : { status: "ok", label: "Normal" })
  }
};

// Bumped by commands so an older poll never overwrites a confirmed result.
const liveVersion = Object.fromEntries(Object.keys(LIVE_CONTROLLERS).map((id) => [id, 0]));

function renderLiveController(id) {
  const cfg = LIVE_CONTROLLERS[id];
  const buttons = cfg.states
    .map((s) => `<button class="seg-btn" type="button" data-seg="${s}">${cfg.buttonLabels?.[s] ?? s}</button>`)
    .join("");

  detail.innerHTML = `
    <h2>${cfg.title}</h2>
    <span class="id">ID ${id} · ${devices[id].name}</span>
    <div class="value"><strong data-field="state"></strong><span data-field="describe"></span></div>
    <span class="pill" data-field="pill"></span>
    <div class="controls">
      <div class="seg" role="group" aria-label="${cfg.groupLabel}">${buttons}</div>
      ${cfg.slider ? `
      <label class="hint" for="live-slider">${cfg.slider.label}: <strong data-field="slider-out"></strong></label>
      <input class="slider" id="live-slider" type="range" min="0" max="100" step="1" data-field="slider" />` : ""}
      <p class="hint" data-field="source"></p>
      <div class="row" data-field="resume-row">
        <button class="btn ghost" type="button" data-action="resume">Resume simulation</button>
      </div>
    </div>
    <div class="meta"><span data-field="updated"></span><span>${cfg.simulated === false ? "Admin-set" : "Simulation file"} · device ${id}</span></div>`;

  detail.querySelectorAll("[data-seg]").forEach((btn) => {
    btn.addEventListener("click", () => sendLiveCommand(id, btn.dataset.seg));
  });
  detail.querySelector('[data-action="resume"]').addEventListener("click", () => resumeLiveController(id));

  const slider = detail.querySelector('[data-field="slider"]');
  if (slider) {
    // While dragging, only the label follows the thumb; the command is sent on release.
    slider.addEventListener("input", () => {
      devices[id].dragging = true;
      setText(detail.querySelector('[data-field="slider-out"]'), `${slider.value}${cfg.slider.unit}`);
    });
    slider.addEventListener("change", () => {
      devices[id].dragging = false;
      sendLiveCommand(id, slider.value);
    });
  }
  updateLivePanel(id);
}

// Only text that actually changed is touched, so polling does not steal focus
// or make the aria-live panel re-announce every second.
function setText(el, text) {
  if (el && el.textContent !== text) el.textContent = text;
}

function updateLivePanel(id) {
  if (selected !== id) return;
  const field = (name) => detail.querySelector(`[data-field="${name}"]`);
  if (!field("state")) return;

  const cfg = LIVE_CONTROLLERS[id];
  const d = devices[id];
  setText(field("state"), d.state ?? "—");
  setText(field("describe"), cfg.describe(d.state, d));

  const pill = field("pill");
  const look = cfg.look(d.state);
  const pillClass = d.pending ? "warn" : d.available ? look.status : "unavail";
  setText(pill, d.pending ? "Waiting for confirmation…" : d.available ? look.label : d.state ? "Unavailable · last known state" : "Unavailable");
  pill.className = `pill ${pillClass}`;

  detail.querySelectorAll("[data-seg]").forEach((btn) => {
    const isCurrent = btn.dataset.seg === d.state;
    btn.classList.toggle("is-on", isCurrent);
    btn.setAttribute("aria-pressed", String(isCurrent));
    btn.disabled = d.pending || isCurrent;
  });

  const slider = field("slider");
  if (slider) {
    slider.disabled = d.pending;
    if (!d.dragging && !d.pending) {
      const confirmed = String(d.value ?? 0);
      if (slider.value !== confirmed) slider.value = confirmed;
      setText(field("slider-out"), `${confirmed}${cfg.slider.unit}`);
    }
  }

  setText(field("source"), cfg.simulated === false
    ? "No simulation file for this device yet: it keeps the last state an administrator set."
    : d.override
    ? "Manual override: the simulation file is paused for this device."
    : "Following the simulation file. Choosing a state takes manual control.");

  const resumeRow = field("resume-row");
  resumeRow.style.display = d.override ? "" : "none";
  resumeRow.querySelector("button").disabled = d.pending;

  setText(field("updated"), d.updated);
}

function applyLiveView(id, view) {
  const d = devices[id];
  const telemetry = view.telemetry ?? {};
  const cfg = LIVE_CONTROLLERS[id];
  d.state = view.state ?? d.state;
  d.value = view.configValue ?? d.value;
  d.available = telemetry.isDataAvailable === true;
  d.override = view.isManualOverride === true;
  d.status = d.available ? LIVE_CONTROLLERS[id].look(d.state).status : "unavail";
  const time = telemetry.timestamp && !telemetry.timestamp.startsWith("0001")
    ? new Date(telemetry.timestamp).toLocaleTimeString()
    : "no reading yet";
  if (cfg.simulated === false) {
    const changed = view.lastChanged && !view.lastChanged.startsWith("0001")
      ? new Date(view.lastChanged).toLocaleTimeString()
      : "unknown time";
    d.updated = `Last change · ${changed}`;
  } else {
    d.updated = `${d.override ? "Admin override" : "Simulator"} · ${time}`;
  }
}

function paintLive(id) {
  const marker = markers.find((m) => m.dataset.id === id);
  if (marker) marker.dataset.status = devices[id].status;
  updateLivePanel(id);
}

async function refreshLiveController(id) {
  const d = devices[id];
  const version = liveVersion[id];

  if (!d.pending) {
    try {
      const response = await fetch(LIVE_CONTROLLERS[id].api, { cache: "no-store" });
      if (!response.ok) throw new Error(`${id} request failed`);
      const view = await response.json();
      if (version === liveVersion[id]) applyLiveView(id, view);
    } catch {
      if (version === liveVersion[id]) {
        d.available = false;
        d.status = "unavail";
        d.updated = "No current reading";
      }
    }
    paintLive(id);
  }

  setTimeout(() => refreshLiveController(id), 1000);
}

async function postJson(path, body) {
  const response = await fetch(path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const data = await response.json().catch(() => null);
  return { ok: response.ok, data };
}

async function withPending(id, work) {
  const d = devices[id];
  if (d.pending) return;
  d.pending = true;
  liveVersion[id]++;
  paintLive(id);
  try {
    await work();
  } finally {
    d.pending = false;
    liveVersion[id]++;
    paintLive(id);
  }
}

function sendLiveCommand(id, requestedState) {
  const cfg = LIVE_CONTROLLERS[id];
  if (requestedState === devices[id].state || requestedState === String(devices[id].value)) {
    paintLive(id); // snap a released slider back to the confirmed value
    return;
  }

  return withPending(id, async () => {
    try {
      const { ok, data } = await postJson(`${cfg.api}/command`, { requestedState, adminUserId: ADMIN_USER_ID });
      if (data?.device) applyLiveView(id, data.device);

      if (ok && data?.isSuccess) {
        const isLevel = cfg.slider && /^\d+$/.test(requestedState);
        showToast(isLevel
          ? `${cfg.title} confirmed ${cfg.slider.label.toLowerCase()} ${data.device?.configValue ?? requestedState}${cfg.slider.unit}.`
          : `${cfg.title} confirmed ${data.confirmedState}.`);
      } else {
        showToast(data?.errorMessage ?? data?.error ?? `${cfg.title} did not confirm the change. The state is unchanged.`, true);
      }
    } catch {
      showToast(`Could not reach the ${cfg.title.toLowerCase()}. The state is unchanged.`, true);
    }
  });
}

function resumeLiveController(id) {
  const cfg = LIVE_CONTROLLERS[id];
  return withPending(id, async () => {
    try {
      const { ok, data } = await postJson(`${cfg.api}/resume`);
      if (!ok || !data) throw new Error("Resume failed");
      applyLiveView(id, data);
      showToast(`${cfg.title} is following the simulation file again.`);
    } catch {
      showToast(`Could not resume the simulation. ${cfg.title} stays on manual override.`, true);
    }
  });
}

Object.keys(LIVE_CONTROLLERS).forEach(refreshLiveController);
