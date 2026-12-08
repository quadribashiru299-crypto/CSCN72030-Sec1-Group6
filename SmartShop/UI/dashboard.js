// SmartShop HMI dashboard — presentation-only behaviour for the UI mock.
// No device, database or network access: every action is simulated locally.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

const toast = $('#toast');
let toastTimer;

function showToast(message, isError = false) {
  toast.textContent = message;
  toast.classList.toggle('is-error', isError);
  toast.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { toast.hidden = true; }, 5000);
}

// --- device search -------------------------------------------------------
// Matches on the device name or its ID chip; ⌘K / Ctrl+K focuses the box,
// Esc clears it. Purely a client-side filter over the rendered tiles.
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
// Opens from the "?" button, closes on Got it / backdrop / Esc. Loading the
// page with #help opens it straight away, which is handy for a walkthrough.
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

// --- sliders -------------------------------------------------------------
$$('.slider').forEach((slider) => {
  const paint = () => {
    const pct = Number(slider.value);
    slider.style.background =
      `linear-gradient(to right, var(--accent) ${pct}%, var(--border) ${pct}%)`;
  };
  paint();
  slider.addEventListener('input', () => {
    paint();
    const tile = slider.closest('.tile');
    const value = $('.act-state strong', tile);
    if (value) value.textContent = `${slider.value}%`;
  });
});

// --- segmented controls (checkout lane, entrance lock) --------------------
$$('.seg').forEach((group) => {
  $$('.seg-btn', group).forEach((btn) => {
    btn.addEventListener('click', () => {
      $$('.seg-btn', group).forEach((b) => b.classList.toggle('is-on', b === btn));
      const tile = group.closest('.tile');
      const foot = $('.tile-foot .muted', tile);
      if (foot) foot.textContent = `Changed on screen at ${clock()} · not sent to the device`;
      showToast(`${$('.name', tile).textContent} changed on screen only. It is not connected to the device yet.`);
    });
  });
});

// --- on/off buttons (lighting, ventilation) ------------------------------
$$('[data-toggle]').forEach((btn) => {
  btn.addEventListener('click', () => {
    const [on, off] = btn.dataset.toggle.split('|');
    const tile = btn.closest('.tile');
    const pill = $('.act-state .pill', tile);
    const turningOff = pill.textContent.trim() === on;

    pill.textContent = turningOff ? off : on;
    pill.className = `pill ${turningOff ? 'unavail' : 'ok'}`;
    btn.textContent = turningOff ? `Turn on` : `Turn off`;
    const foot = $('.tile-foot .muted', tile);
    if (foot) foot.textContent = `Changed on screen at ${clock()} · not sent to the device`;
    showToast(`${$('.name', tile).textContent} changed on screen only. It is not connected to the device yet.`);
  });
});

// --- alarm (REQ-ALM-002, REQ-CTL-006) ------------------------------------
$$('[data-alarm]').forEach((btn) => {
  btn.addEventListener('click', () => {
    const state = btn.dataset.alarm;
    const tile = btn.closest('.tile');
    const pill = $('.alarm-banner .pill', tile);

    pill.textContent = state;
    pill.className = `pill ${state === 'Active' ? 'crit' : 'unavail'}`;
    pill.classList.add(state === 'Active' ? 'crit' : 'unavail');

    const foot = $('.tile-foot .muted', tile);
    if (foot) foot.textContent = `Changed on screen at ${clock()} · not sent to the device`;
    showToast(`Alarm changed on screen only. It is not connected to the device yet.`);
  });
});

function clock() {
  const now = new Date();
  return now.toTimeString().slice(0, 5);
}