const $ = id => document.getElementById(id);
const motion = matchMedia('(prefers-reduced-motion: reduce)');
const menu = $('menu');
function setMenu(open) {
  menu.setAttribute('aria-expanded', String(open));
  $('nav').classList.toggle('open', open);
}
menu.onclick = () => setMenu(menu.getAttribute('aria-expanded') !== 'true');
document.addEventListener('click', e => { if (!menu.contains(e.target)) setMenu(false); });
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && $('nav').classList.contains('open')) {
    setMenu(false);
    menu.focus();
  }
});
const steps = document.querySelectorAll('.list button');
steps.forEach(button => {

  const imagePath = 'assets/' + button.dataset.image + '.webp';
  button.onclick = () => {
    if (button.getAttribute('aria-expanded') === 'true') return;
    steps.forEach(item => {
      item.setAttribute('aria-expanded', String(item === button));
      $(item.getAttribute('aria-controls')).hidden = item !== button;
    });
    $('preview').src = imagePath;
    $('preview').alt = button.textContent.slice(2) + ' в GosTek';
    if (!motion.matches) $('preview').animate([{opacity:.45, transform:'translateY(5px)'},{opacity:1,transform:'none'}],{duration:280});
  };
});
const video = document.querySelector('video');
const player = $('player');
const seek = $('seek');
const volume = $('volume');
const center = player.querySelector('.center');
let visible = false;
let manualPause = false;
let started = false;
let resume = false;
function icon(id, name, label) {
  $(id).querySelector('use').setAttribute('href','#' + name);
  $(id).setAttribute('aria-label', label);
  $(id).title = label;
}
function time(s) {
  return Math.floor(s / 60) + ':' + String(Math.floor(s % 60)).padStart(2,'0');
}
function paint(input) {
  input.style.setProperty('--pos', 100 * input.value / input.max + '%');
}
function updateTime() {
  if (Number.isFinite(video.duration)) seek.max = video.duration;
  seek.value = video.currentTime;
  $('now').textContent = time(video.currentTime);
  $('duration').textContent = time(+seek.max);
  seek.setAttribute('aria-valuetext',time(video.currentTime));
  paint(seek);
}
function updateSound() {
  const quiet = video.muted || video.volume === 0;
  icon('audio',quiet ? 'mute' : 'sound',quiet ? 'Включить звук' : 'Выключить звук');
  volume.value = quiet ? 0 : video.volume;
  paint(volume);
  $('listen').hidden = !quiet || document.fullscreenElement === player;
}
function updatePlaying() {
  const playing = !video.paused && !video.ended;
  player.classList.toggle('playing',playing);
  icon('toggle',playing ? 'pause' : 'play',playing ? 'Пауза' : 'Воспроизвести');
}
async function play() {
  manualPause = false;
  resume = false;
  $('notice').textContent = '';
  try {
    await video.play();
    started = true;
  } catch (e) {
    if (e.name !== 'AbortError' && e.name !== 'NotAllowedError') {
      $('notice').textContent = 'Видео не загрузилось. Проверьте подключение и попробуйте ещё раз.';
    }
    updatePlaying();
  }
}
function toggle() {
  if (video.paused) play();
  else {
    manualPause = true;
    resume = false;
    video.pause();
  }
}
function soundOn() {
  video.muted = false;
  if (!video.volume) video.volume = .8;
}
$('toggle').onclick = center.onclick = video.onclick = toggle;
$('reset').onclick = () => {video.currentTime = 0; play();};
$('listen').onclick = () => {soundOn(); video.currentTime = 0; play();};
$('audio').onclick = () => {
  if (video.muted || !video.volume) soundOn();
  else video.muted = true;
};
volume.oninput = () => {
  video.volume = +volume.value;
  video.muted = !video.volume;
};
let localCopy;
let targetTime;
async function seekTo(seconds) {
  targetTime = seconds;
  // Some networks ignore byte ranges. Seek within a cached local copy in that case.
  if (location.protocol.startsWith('http') && !video.src.startsWith('blob:') && (localCopy || !video.seekable.length ||
      video.seekable.end(video.seekable.length - 1) < seconds)) {
    if (localCopy) return;
    const keepPlaying = !video.paused;
    video.pause();
    $('notice').textContent = 'Подготавливаем перемотку…';
    try {
      localCopy = fetch(video.currentSrc || video.src).then(response => {
        if (!response.ok) throw Error('Video unavailable');
        return response.blob();
      });
      const url = URL.createObjectURL(await localCopy);
      video.addEventListener('loadedmetadata', () => {
        video.currentTime = targetTime;
        localCopy = null;
        $('notice').textContent = '';
        if (keepPlaying && visible && !document.hidden && !manualPause) play();
      }, {once:true});
      video.src = url;
    } catch {
      localCopy = null;
      $('notice').textContent = 'Не удалось загрузить видео для перемотки.';
      if (keepPlaying && visible) play();
    }
    return;
  }
  video.currentTime = seconds;
  updateTime();
}
seek.oninput = () => seekTo(+seek.value);
$('expand').onclick = async () => {
  try {
    if (document.fullscreenElement) await document.exitFullscreen();
    else if (player.requestFullscreen) await player.requestFullscreen();
    else video.webkitEnterFullscreen();
  } catch {
    $('notice').textContent = 'В этом браузере полноэкранный режим недоступен.';
  }
};
document.addEventListener('fullscreenchange', () => {
  icon('expand','full',document.fullscreenElement ? 'Выйти из полноэкранного режима' : 'На весь экран');
  updateSound();
});
for (const event of ['loadedmetadata','timeupdate','durationchange']) video.addEventListener(event,updateTime);
for (const event of ['play','pause','ended']) video.addEventListener(event,updatePlaying);
video.onvolumechange = updateSound;
video.onended = () => { manualPause = true; resume = false; };
function sync() {
  if (document.hidden || (!visible && !document.fullscreenElement && !video.webkitDisplayingFullscreen)) {
    if (!video.paused) {resume = true; video.pause();}
  } else if (!manualPause && (resume || (!started && !motion.matches && !navigator.connection?.saveData))) play();
}
document.addEventListener('visibilitychange',sync);
new IntersectionObserver(([entry]) => {
  if (entry.intersectionRatio >= .5) visible = true;
  else if (entry.intersectionRatio < .1) visible = false;
  sync();
},{threshold:[0,.1,.5]}).observe(player.querySelector('.screen'));
video.controls = false;
player.classList.add('ready');
updatePlaying(); updateTime(); updateSound();
function openTech() {
  $('tech').open = true;
}
document.querySelector('a[href="#tech"]').addEventListener('click',openTech);
if (location.hash === '#tech') openTech();
player.addEventListener('keydown',event => {
  if (event.target.matches('input,button')) return;
  if (event.key === ' ') {event.preventDefault();toggle();}
});
player.tabIndex = 0;


