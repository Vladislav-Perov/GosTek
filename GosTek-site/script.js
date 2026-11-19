/**
 * GosTek — Официальный сайт
 * ==============================================================================
 * НАСТРОЙКИ ССЫЛОК НА СКАЧИВАНИЕ (MediaFire / EdgeOne / GitHub Releases / pomf)
 * Поменяйте эти ссылки в одной строке при переносе файлов на внешний хостинг или CDN:
 * ==============================================================================
 */

const DOWNLOAD_CONFIG = {
  // Ссылка на установщик для Windows (MSI, x64)
  windows: 'https://www.mediafire.com/file/8vnutwtf5bp2mxa/GosTek-0.45.3-Windows-x64-e368f21.msi/file',

  // Ссылка на APK-файл для Android
  android: 'https://www.mediafire.com/file/awthx9pcfh8l5dw/GosTek.apk/file'
};

/* Инициализация логики после загрузки страницы */
document.addEventListener('DOMContentLoaded', () => {
  applyDownloadLinks();
  initOsDetection();
  initMobileMenu();
  initFaqAccordion();
});

/**
 * 1. Применяет ссылки на скачивание из конфигурации ко всем кнопкам на странице
 */
function applyDownloadLinks() {
  const heroWinBtn = document.getElementById('btn-hero-windows');
  const heroApkBtn = document.getElementById('btn-hero-android');
  const dlWinBtn = document.getElementById('btn-dl-windows');
  const dlApkBtn = document.getElementById('btn-dl-android');

  if (heroWinBtn) {
    heroWinBtn.href = DOWNLOAD_CONFIG.windows;
    heroWinBtn.target = '_blank';
    heroWinBtn.rel = 'noopener';
  }
  if (dlWinBtn) {
    dlWinBtn.href = DOWNLOAD_CONFIG.windows;
    dlWinBtn.target = '_blank';
    dlWinBtn.rel = 'noopener';
  }

  if (heroApkBtn) {
    heroApkBtn.href = DOWNLOAD_CONFIG.android;
    heroApkBtn.target = '_blank';
    heroApkBtn.rel = 'noopener';
  }
  if (dlApkBtn) {
    dlApkBtn.href = DOWNLOAD_CONFIG.android;
    dlApkBtn.target = '_blank';
    dlApkBtn.rel = 'noopener';
  }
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
