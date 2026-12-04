const dashboard = document.getElementById("dashboard");
const connectionStatus = document.getElementById("connection-status");

async function refreshDashboard() {
  try {
    const response = await fetch("?handler=Dashboard");
    if (!response.ok) {
      throw new Error("Dashboard request failed");
    }

    const html = await response.text();
    // Leave the kiosk input or device button alone while someone is using it.
    if (!dashboard.contains(document.activeElement)) {
      dashboard.innerHTML = html;
    }
    connectionStatus.hidden = true;
  } catch {
    connectionStatus.textContent = "Dashboard connection lost. Displayed values may be out of date.";
    connectionStatus.hidden = false;
  } finally {
    window.setTimeout(refreshDashboard, 1000);
  }
}

refreshDashboard();
