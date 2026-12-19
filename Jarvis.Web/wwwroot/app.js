import { $, esc, icon, flag, api, notify, modal, openDialog, closeButton, status, due } from './ui.js';
import { readCard, editCard } from './cards.js';
import { reviewView } from './review.js';

document.querySelectorAll('[data-icon]').forEach(el => el.outerHTML = icon(el.dataset.icon));
let data, language = localStorage.getItem('jarvis.language') || 'en';
let reviewing = false;
const search = $('#search'), filter = $('#status'), source = $('#source'), sort = $('#sort');
const entries = () => data.words.filter(word => word.language === language);
const find = id => data.words.find(w => w.id === id);
const key = value => value.toLowerCase().replaceAll('ё', 'е').replaceAll('’', "'").replace(/\s+/g, ' ').trim();

function hideMenus() {
  for (const button of document.querySelectorAll('[aria-controls]')) {
    button.setAttribute('aria-expanded', 'false');
    document.getElementById(button.getAttribute('aria-controls')).hidden = true;
  }
}
for (const button of document.querySelectorAll('[aria-controls]')) {
  button.onclick = () => {
    const menu = document.getElementById(button.getAttribute('aria-controls'));
    const open = menu.hidden;
    hideMenus();
    menu.hidden = !open;
    button.setAttribute('aria-expanded', String(open));
  };
}
document.addEventListener('click', event => {
  if (!event.target.closest('.dropdown')) hideMenus();
});
function languagePicker() {
  const known = [...new Set(['en', ...data.words.map(w => w.language), language])];
  $('#language').innerHTML = flag(language) + '<span>' + esc(data.languages[language]) + '</span>' + icon('down');
  $('#languages').innerHTML = `<h3>Learning language</h3>${known.map(code =>
    `<button data-lang="${code}">${flag(code)}${esc(data.languages[code])}${code === language ? icon('check') : ''}</button>`
  ).join('')}<label>Other languages<select id="other"><option value="">Select language…</option>${
    Object.entries(data.languages).filter(([code]) => !known.includes(code))
      .map(([code, name]) => `<option value="${code}">${esc(name)} (${code})</option>`).join('')}</select></label>`;
  $('#other').onchange = event => { if (event.target.value) chooseLanguage(event.target.value); };
  $('#languages').onclick = event => {
    const button = event.target.closest('[data-lang]');
    if (button) chooseLanguage(button.dataset.lang);
  };
}
function chooseLanguage(code) {
  language = code;
  localStorage.setItem('jarvis.language', code);
  hideMenus();
  search.value = '';
  resetFilters();
  if (location.hash === '#review') location.hash = 'library';
  else render();
}

function library() {
  const words = entries();
  const ready = words.filter(due).length;
  $('#greeting').textContent = !words.length ? 'A fresh start' : ready ? 'Ready for a review?' : 'All caught up!';
  $('#summary').innerHTML = !words.length ? 'Add your first word to start practicing.' :
    ready ? `You have <strong>${ready} ${ready === 1 ? 'word' : 'words'}</strong> ready to practice.` :
      'No words are due. You can still practice for fun.';
  $('#start').hidden = !words.length;
  $('#start span').textContent = ready ? 'Start review' : 'Practice again';
  const sources = [...new Set(words.flatMap(w => w.sources))].sort();
  const selected = source.value;
  source.innerHTML = '<option value="">All sources</option><option value="_manual">Added manually</option>' +
    sources.map(s => `<option value="${esc(s)}">${esc(s.replace(/\.md$/i,''))}</option>`).join('');
  source.value = sources.includes(selected) || selected === '_manual' ? selected : '';
  renderRows();
}
function renderRows() {
  const query = key(search.value);
  const selected = source.value;
  const words = entries().filter(w => {
    if (query && ![w.word, w.translation, ...w.aliases].some(t => key(t).includes(query))) return false;
    if (selected && (selected === '_manual' ? w.sources.length : !w.sources.includes(selected))) return false;
    return !filter.value || (filter.value === 'Due now' ? due(w) : status(w) === filter.value);
  });
  const collator = new Intl.Collator(language, { sensitivity: 'base' });
  words.sort((a,b) => {
    if (sort.value === 'recent') return Date.parse(b.createdAt) - Date.parse(a.createdAt);
    if (sort.value === 'due') return (Date.parse(a.review.dueAt) || 0) - (Date.parse(b.review.dueAt) || 0);
    return collator.compare(a.word, b.word) * (sort.value === 'za' ? -1 : 1);
  });
  $('#by-word').classList.toggle('reverse', sort.value === 'za');
  $('#by-word').classList.toggle('unsorted', !['az','za'].includes(sort.value));
  $('#filter').classList.toggle('changed', !!(filter.value || selected || sort.value !== 'az'));
  $('#count').textContent = words.length;
  $('#rows').innerHTML = words.map(word => {
    const label = status(word);
    const next = word.review.dueAt ? 'Next review: ' + new Date(word.review.dueAt).toLocaleString() : 'Ready for a first review';
    return `<tr data-id="${word.id}">
      <td><button class="word" lang="${language}">${esc(word.word)}</button> <span class="ipa">${esc(word.pronunciation)}</span></td>
      <td lang="ru">${esc(word.translation)}</td>
      <td class="counts">${word.phrases.length}</td>
      <td class="counts">${word.sentences.length}</td>
      <td><span class="status ${label}" title="${esc(next)}">${label}</span></td>
      <td><button class="round change" title="Edit word" aria-label="Edit ${esc(word.word)}">${icon('edit')}</button>${icon('right')}</td>
    </tr>`;
  }).join('');
  $('#empty').hidden = words.length > 0;
  $('#empty').textContent = entries().length ? 'No matches. Try another spelling or clear your filters.' : 'Your library is empty.';
}

function resetFilters() {
  filter.value = source.value = '';
  sort.value = 'az';
  renderRows();
}
search.oninput = renderRows;
for (const control of [source, filter, sort]) control.onchange = renderRows;
$('#clear').onclick = resetFilters;
$('#by-word').onclick = () => { sort.value = sort.value === 'az' ? 'za' : 'az'; renderRows(); };

function edit(word) {
  editCard(word, data.languages, async saved => {
    await refresh();
    if (!saved) return;
    chooseLanguage(saved.language);
    read(saved);
  });
}
function read(word) { readCard(word, data.languages, edit); }
$('#rows').onclick = event => {
  const row = event.target.closest('tr');
  if (row) (event.target.closest('.change') ? edit : read)(find(row.dataset.id));
};
$('#add').onclick = () => edit({ language });

function command() {
  if (!data || modal.open) return;
  hideMenus();
  openDialog('palette', `<div class="modal-head"><h2>Quick command</h2>${closeButton}</div>
    <form id="run"><label class="search">${icon('terminal')}<input required autofocus aria-label="Command" placeholder="e r собака" autocomplete="off"><button class="round" aria-label="Run command">${icon('enter')}</button></label></form>
    <div id="result"></div>
    <div class="suggestions">
    ${[['e r ', 'Read a word'],['e w ', 'Add or edit a word'],['library','Word library'],['review','Start review']].map(([cmd,title]) =>
      `<button data-cmd="${cmd}"><code>${cmd}${cmd.endsWith(' ') ? '&lt;word&gt;' : ''}</code>${title}</button>`).join('')}
    </div>`);
  const input = $('#run input');
  input.focus();
  $('.suggestions').onclick = event => {
    const cmd = event.target.closest('button')?.dataset.cmd;
    if (cmd) { input.value = cmd; input.focus(); if (!cmd.endsWith(' ')) $('#run').requestSubmit(); }
  };
  $('#run').onsubmit = async event => {
    event.preventDefault();
    const box = $('#result');
    try {
      const result = await api('commands', {input: input.value});
      if (!box.isConnected) return;
      switch (result.type) {
        case 'open': modal.close(); location.hash = result.path.includes('review') ? 'review' : 'library'; break;
        case 'edit': edit(result.entry); break;
        case 'read': read(result.entry); break;
        case 'choose':
          box.innerHTML = result.matches.map((w,i) => `<button data-index="${i}">${esc(w.word)} · ${esc(w.translation)}</button>`).join('');
          box.onclick = event => {
            const index = event.target.closest('button')?.dataset.index;
            if (index != null) (result.edit ? edit : read)(result.matches[index]);
          };
          break;
        case 'exit': modal.close(); break;
        default: box.textContent = result.message;
      }
    } catch (error) { box.textContent = error.message; }
  };
}
$('#command').onclick = command;

let session;
function render() {
  languagePicker();
  reviewing = location.hash === '#review';
  document.title = reviewing ? 'Jarvis · Review' : 'Jarvis · Word library';
  for (const page of ['library', 'review']) {
    const active = (page === 'review') === reviewing;
    $('#' + page).hidden = !active;
    $('#' + page + '-link').setAttribute('aria-current', active ? 'page' : 'false');
  }
  if (reviewing) session = reviewView(entries(), data, refresh);
  else library();
}

let generation = 0;
async function refresh() {
  const current = ++generation;
  try {
    const result = await api('library');
    if (current !== generation) return;
    data = result;
    if (!Object.hasOwn(data.languages, language)) language = 'en';
    $('#loading').hidden = true;
    render();
  } catch (error) {
    $('#loading').textContent = 'Unable to open your library. ' + error.message;
    $('#loading').hidden = false;
  }
}
window.addEventListener('hashchange', () => {
  modal.close();
  hideMenus();
  window.scrollTo(0,0);
  refresh();
});
window.addEventListener('focus', () => { if (!reviewing && !modal.open) refresh(); });
document.addEventListener('keydown', event => {
  if (event.key === 'Escape') hideMenus();
  if (modal.open || !data) return;
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault();
    command();
  } else if (!event.target.closest('input, textarea, select')) {
    if (!reviewing && event.key === '/') { event.preventDefault(); search.focus(); }
    if (reviewing) session?.handleKey(event);
  }
});
refresh();
