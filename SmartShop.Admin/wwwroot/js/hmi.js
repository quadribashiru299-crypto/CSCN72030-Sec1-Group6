const cards = new Map(
  Array.from(document.querySelectorAll("[data-device]"), card => [Number(card.dataset.device), card])
);
const connectionStatus = document.getElementById("connection-status");

function timeLabel(timestamp) {
  return timestamp ? new Date(timestamp).toISOString() : "No confirmed reading";
}

function updateCards(tiles) {
  for (const tile of tiles) {
    const card = cards.get(tile.id);
    if (!card) {
      continue;
    }
    const value = tile.value === null
      ? "No reading"
      : `${tile.lastKnown ? "Last known: " : ""}${tile.value}${tile.unit ? " " + tile.unit : ""}`;
    const fields = {
      value,
      condition: tile.condition,
      quality: tile.quality,
      time: timeLabel(tile.observedAtUtc),
      outcome: tile.commandOutcome ?? "None"
    };
    for (const [key, text] of Object.entries(fields)) {
      const field = card.querySelector(`[data-field="${key}"]`);
      if (field) {
        field.textContent = text;
      }
    }
    card.dataset.condition = tile.condition.toLowerCase();
  }
}

function updateTable(id, rows, columnCount, emptyMessage) {
  const table = document.getElementById(id);
  if (!table) {
    return;
  }

  const body = document.createDocumentFragment();
  for (const values of rows) {
    const row = body.appendChild(document.createElement("tr"));
    for (const value of values) {
      row.appendChild(document.createElement("td")).textContent = value;
    }
  }
  if (rows.length === 0) {
    const row = body.appendChild(document.createElement("tr"));
    const cell = row.appendChild(document.createElement("td"));
    cell.colSpan = columnCount;
    cell.textContent = emptyMessage;
  }
  table.replaceChildren(body);
}

async function refreshDashboard() {
  try {
    const response = await fetch("?handler=Snapshot", { cache: "no-store" });
    if (!response.ok) {
      throw new Error("Snapshot request failed");
    }

    const { snapshot, events, commands, logError } = await response.json();
    document.getElementById("updated").textContent = timeLabel(snapshot.generatedAtUtc);
    updateCards([...snapshot.sensors, ...snapshot.actuators]);
    for (const counter of document.querySelectorAll("[data-count]")) {
      counter.textContent = snapshot.sensors.filter(sensor => sensor.condition === counter.dataset.count).length;
    }

    const emptyMessage = logError || "No records yet.";
    updateTable("sensor-events", (events ?? []).map(event => [
      event.id, timeLabel(event.timestamp), event.value === null ? "—" : `${event.value} ${event.unit}`,
      event.status, event.message
    ]), 5, emptyMessage);
    updateTable("command-audit", (commands ?? []).map(command => [
      command.id, command.deviceId, command.actor, command.requestedState,
      command.confirmedState ?? "—",
      command.success === null ? "Pending" : command.success ? "Confirmed" : command.error
    ]), 6, emptyMessage);
    connectionStatus.hidden = true;
  } catch {
    connectionStatus.textContent = "Dashboard connection lost. Displayed values may be out of date.";
    connectionStatus.hidden = false;
  } finally {
    window.setTimeout(refreshDashboard, 1000);
  }
}

refreshDashboard();
