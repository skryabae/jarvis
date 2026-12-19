const paths = {
  library: '<path d="M3 4v16m4-16v16m4-14v14m4-16 5 15"/>',
  cards: '<rect x="6" y="7" width="15" height="13" rx="2"/><path d="m3 15-1-9q0-2 2-2l12-1"/>',
  terminal: '<rect x="2" y="4" width="20" height="16" rx="3"/><path d="m6 9 3 3-3 3m6 0h5"/>',
  search: '<circle cx="10.5" cy="10.5" r="7"/><path d="m16 16 5 5"/>',
  filter: '<path d="M3 7h4m4 0h10M3 17h10m4 0h4"/><circle cx="9" cy="7" r="2.4"/><circle cx="15" cy="17" r="2.4"/>',
  plus: '<path d="M5 12h14M12 5v14"/>',
  arrow: '<path d="M4 12h16m-6-6 6 6-6 6"/>',
  down: '<path d="m6 9 6 6 6-6"/>',
  right: '<path d="m9 6 6 6-6 6"/>',
  up: '<path d="M12 20V4m-6 6 6-6 6 6"/>',
  back: '<path d="M20 12H4m6-6-6 6 6 6"/>',
  edit: '<path d="m4 15 12-12q1.4-1.4 3 0l2 2q1.2 1.2 0 2.5L9 20l-6 1zM14 5l5 5"/>',
  close: '<path d="M5 5l14 14M5 19 19 5"/>',
  book: '<path d="M12 6c-4-3-7-3-10-2v14c4-1 7-1 10 2 3-3 6-3 10-2V4c-3-1-6-1-10 2Zm0 0v14"/>',
  phrases: '<path d="M4 4h16q2 0 2 2v9q0 2-2 2H9l-6 4v-4q-1 0-1-2V6q0-2 2-2Z"/><path d="M7 10h.1m4.9 0h.1m4.9 0h.1"/>',
  sentences: '<path d="M3 6h18M3 12h18M3 18h12"/>',
  flip: '<path d="M20 10a8 8 0 0 0-14-4L3 9m0-6v6h6m-5 5a8 8 0 0 0 14 4l3-3m0 6v-6h-6"/>',
  check: '<path d="m4 13 5 5L20 6"/>',
  sound: '<path d="M3 9h4l5-5v16l-5-5H3zM16 8q4 4 0 8m3-11q7 7 0 14"/>',
  bin: '<path d="M3 6h18M9 5V3h6v2M5 6l1 14q0 1 1 1h10q1 0 1-1l1-14m-9 5v6m4-6v6"/>',
  enter: '<path d="M20 5v10H4m6-6-6 6 6 6"/>',
  globe: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3q-8 9 0 18 8-9 0-18"/>'
};

export const $ = selector => document.querySelector(selector);
export const esc = value => String(value ?? '').replace(/[&<>"']/g, ch =>
  ({'&':'&amp;', '<':'&lt;', '>':'&gt;', '"':'&quot;', "'":'&#39;'})[ch]);
export const icon = name => `<svg aria-hidden="true" viewBox="0 0 24 24" class="icon" stroke="currentColor" fill="none" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round">${paths[name]}</svg>`;
export const flag = code => code === 'en'
  ? '<svg class="flag" aria-hidden="true" viewBox="0 0 32 22"><rect width="32" height="22" fill="#29447b"/><path d="m0 0 32 22M0 22 32 0" stroke="white" stroke-width="5"/><path d="m0 0 32 22M0 22 32 0" stroke="#cf3544" stroke-width="2"/><path d="M0 11h32M16 0v22" stroke="white" stroke-width="8"/><path d="M0 11h32M16 0v22" stroke="#cf3544" stroke-width="4.5"/></svg>'
  : icon('globe');

export async function api(path, data) {
  const response = await fetch('/api/' + path, data === undefined ? {} : {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data)
  });
  if (response.status === 204) return;
  const result = await response.json().catch(() => null);
  if (!response.ok) throw new Error(result?.error || 'Request failed. Check the card and try again.');
  return result;
}

let timer;
export function notify(message) {
  clearTimeout(timer);
  const toast = $('#toast');
  toast.textContent = message;
  toast.hidden = false;
  timer = setTimeout(() => toast.hidden = true, 3400);
}

export const modal = $('#modal');
export const closeButton = '<button class="round close" type="button" aria-label="Close">' + icon('close') + '</button>';
export function openDialog(className, html) {
  modal.className = className;
  modal.innerHTML = html;
  modal.querySelector('.close').onclick = () => modal.close();
  modal.setAttribute('aria-label', modal.querySelector('h2')?.textContent ?? 'Word information');
  if (!modal.open) modal.showModal();
  modal.scrollTop = 0;
}
modal.addEventListener('click', event => {
  if (event.target !== modal || modal.classList.contains('editor')) return;
  const box = modal.getBoundingClientRect();
  if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom)
    modal.close();
});

export function status(word) {
  const review = word.review;
  return !review.reviews ? 'New' : review.intervalDays >= 21 ? 'Mastered' : 'Learning';
}
export const due = word => !word.review.dueAt || Date.parse(word.review.dueAt) <= Date.now();
export const timeLabel = minutes => minutes < 1440 ? minutes + ' min' : (minutes / 1440) + (minutes === 1440 ? ' day' : ' days');
export function pronounce(word) {
  if (!window.speechSynthesis) return notify('Speech is unavailable in this browser.');
  const text = new SpeechSynthesisUtterance(word.word);
  text.lang = word.language;
  text.onerror = event => {
    if (event.error !== 'interrupted' && event.error !== 'canceled') notify('Install a voice for this language to hear the word.');
  };
  speechSynthesis.cancel();
  speechSynthesis.speak(text);
}
