// SmartShop login — local role mock. No network call; routing is front-end only.

const routes = {
  admin: 'dashboard.html',
  customer: 'kiosk.html'
};

// Demo accounts accepted by the simulation build.
const demoAccounts = {
  admin: ['admin', 'admin123'],
  customer: ['customer', 'shop123']
};

const cards = document.querySelectorAll('.role-card');
const form = document.getElementById('loginForm');
const error = document.getElementById('loginError');
const username = document.getElementById('username');
const password = document.getElementById('password');

let selectedRole = null;

cards.forEach((card) => {
  card.addEventListener('click', () => {
    cards.forEach((other) => {
      other.classList.remove('is-active');
      other.setAttribute('aria-pressed', 'false');
    });
    card.classList.add('is-active');
    card.setAttribute('aria-pressed', 'true');
    selectedRole = card.dataset.role;
    hideError();
  });
});

function showError(message) {
  error.textContent = message;
  error.hidden = false;
}

function hideError() {
  error.textContent = '';
  error.hidden = true;
}

form.addEventListener('submit', (event) => {
  event.preventDefault();

  if (!selectedRole) {
    showError('Select Administrator or Customer first.');
    return;
  }

  const user = username.value.trim();
  const pass = password.value;

  if (!user || !pass) {
    showError('Enter username and password.');
    return;
  }

  const [demoUser, demoPass] = demoAccounts[selectedRole];
  if (user !== demoUser || pass !== demoPass) {
    showError('Invalid demo credentials for this role.');
    return;
  }

  window.location.href = routes[selectedRole];
});
