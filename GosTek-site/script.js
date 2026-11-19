/**
 * GosTek — Официальный сайт
 * ==============================================================================
 * НАСТРОЙКИ ССЫЛОК НА СКАЧИВАНИЕ (EdgeOne / GitHub Releases / pomf.lain.la)
 * Поменяйте эти ссылки в одной строке при переносе файлов на внешний хостинг или CDN:
 * ==============================================================================
 */

const DOWNLOAD_CONFIG = {
  // Прямая ссылка на ZIP-архив для Windows (x64)
  windows: 'https://github.com/Vladislav-Perov/GosTek/releases/download/v0.45/GosTek-Windows-x64.zip',

  // Прямая ссылка на APK-файл для Android
  android: 'https://github.com/Vladislav-Perov/GosTek/releases/download/v0.45/GosTek.apk',

  // Контрольные суммы SHA-256 для проверки подлинности
  sha256: {
    windows: 'D22A41E5CB32A3A9AF03A6DB304CA78262AFC8218A5CE21B1B14268DC8F81446',
    android: '5B74D3892DC9F31AD33D18FB7CD5829C65821D74C2B9A51A97C95516550207DE'
  }
};

/* Инициализация логики после загрузки DOM */
document.addEventListener('DOMContentLoaded', () => {
  applyDownloadLinks();
  initOsDetection();
  initMobileMenu();
  initFaqAccordion();
  initCopyChecksums();
});

/**
 * 1. Применяет ссылки на скачивание и хеши из конфигурации ко всем кнопкам на странице
 */
function applyDownloadLinks() {
  const heroWinBtn = document.getElementById('btn-hero-windows');
  const heroApkBtn = document.getElementById('btn-hero-android');
  const dlWinBtn = document.getElementById('btn-dl-windows');
  const dlApkBtn = document.getElementById('btn-dl-android');

  if (heroWinBtn) heroWinBtn.href = DOWNLOAD_CONFIG.windows;
  if (dlWinBtn) dlWinBtn.href = DOWNLOAD_CONFIG.windows;

  if (heroApkBtn) heroApkBtn.href = DOWNLOAD_CONFIG.android;
  if (dlApkBtn) dlApkBtn.href = DOWNLOAD_CONFIG.android;

  const shaWinVal = document.getElementById('sha-win-val');
  const shaApkVal = document.getElementById('sha-apk-val');

  if (shaWinVal) shaWinVal.textContent = DOWNLOAD_CONFIG.sha256.windows;
  if (shaApkVal) shaApkVal.textContent = DOWNLOAD_CONFIG.sha256.android;
}

/**
 * 2. Автоопределение устройства пользователя (Windows / Android)
 */
function initOsDetection() {
  const userAgent = navigator.userAgent || navigator.vendor || window.opera || '';
  const isAndroid = /android/i.test(userAgent);

  const heroWinBtn = document.getElementById('btn-hero-windows');
  const heroApkBtn = document.getElementById('btn-hero-android');
  const cardWin = document.getElementById('card-windows');
  const cardAndroid = document.getElementById('card-android');

  if (isAndroid) {
    // Выделяем Android как основной вариант
    if (heroApkBtn) {
      heroApkBtn.classList.remove('btn-secondary');
      heroApkBtn.classList.add('btn-primary');
    }
    if (heroWinBtn) {
      heroWinBtn.classList.remove('btn-primary');
      heroWinBtn.classList.add('btn-secondary');
    }
    if (cardAndroid) cardAndroid.classList.add('highlight');
    if (cardWin) cardWin.classList.remove('highlight');
  } else {
    // Windows по умолчанию
    if (cardWin) cardWin.classList.add('highlight');
    if (cardAndroid) cardAndroid.classList.remove('highlight');
  }
}

/**
 * 3. Мобильное меню
 */
function initMobileMenu() {
  const toggle = document.querySelector('.mobile-toggle');
  const menu = document.querySelector('.nav-menu');
  if (!toggle || !menu) return;

  toggle.addEventListener('click', () => {
    menu.classList.toggle('open');
    toggle.textContent = menu.classList.contains('open') ? '✕' : '☰';
  });

  menu.querySelectorAll('.nav-link').forEach(link => {
    link.addEventListener('click', () => {
      menu.classList.remove('open');
      toggle.textContent = '☰';
    });
  });
}

/**
 * 4. FAQ Аккордеон
 */
function initFaqAccordion() {
  const items = document.querySelectorAll('.faq-item');
  items.forEach(item => {
    const question = item.querySelector('.faq-question');
    if (!question) return;

    question.addEventListener('click', () => {
      const isActive = item.classList.contains('active');
      items.forEach(i => i.classList.remove('active'));
      if (!isActive) {
        item.classList.add('active');
      }
    });
  });
}

/**
 * 5. Копирование контрольных сумм SHA-256
 */
function initCopyChecksums() {
  bindCopyBtn('copy-win-btn', DOWNLOAD_CONFIG.sha256.windows, 'Хеш SHA-256 для Windows скопирован!');
  bindCopyBtn('copy-apk-btn', DOWNLOAD_CONFIG.sha256.android, 'Хеш SHA-256 для Android скопирован!');
}

function bindCopyBtn(btnId, textToCopy, toastText) {
  const btn = document.getElementById(btnId);
  if (!btn) return;

  btn.addEventListener('click', () => {
    navigator.clipboard.writeText(textToCopy).then(() => {
      showToast(toastText);
      const original = btn.textContent;
      btn.textContent = 'Скопировано ✓';
      setTimeout(() => { btn.textContent = original; }, 2000);
    }).catch(() => {
      showToast('Не удалось скопировать хеш');
    });
  });
}

/**
 * Всплывающее уведомление
 */
function showToast(message) {
  let toast = document.querySelector('.toast-msg');
  if (!toast) {
    toast = document.createElement('div');
    toast.className = 'toast-msg';
    document.body.appendChild(toast);
  }

  toast.textContent = message;
  toast.classList.add('show');

  setTimeout(() => {
    toast.classList.remove('show');
  }, 2500);
}
