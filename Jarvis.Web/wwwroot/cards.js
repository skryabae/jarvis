import { $, esc, icon, api, modal, openDialog, closeButton, notify, pronounce } from './ui.js';

export function readCard(word, languages, edit) {
  const pairs = [ { foreign: word.word, translation: [word.translation, ...word.aliases].join(', ') }, word.description ];
  const toggle = (index, style = '') =>
    `<button class="translate ${style}" data-pair="${index}" aria-pressed="false" lang="${word.language}">${esc(pairs[index].foreign || 'No description yet')}</button>`;
  const group = (type, title) => !word[type].length ? '' :
    `<details><summary>${icon(type)}${title}<span>${word[type].length}</span>${icon('down')}</summary>
    <div class="examples">${word[type].map(pair => toggle(pairs.push(pair)-1)).join('')}</div></details>`;
  openDialog('reader', `<div class="modal-head"><span class="eyebrow">${esc(languages[word.language])} · Russian</span>
    <button class="round edit" aria-label="Edit word" title="Edit word">${icon('edit')}</button>${closeButton}</div>
    <div class="headword">${toggle(0,'display')}<button type="button" class="round speak" aria-label="Listen">${icon('sound')}</button></div>
    <div class="phonetic">${esc(word.pronunciation)}</div>
    ${toggle(1, 'definition')}
    ${group('phrases', 'Phrases')}${group('sentences','Sentences')}
    <div class="reader-footer">${icon('flip')} Click a word, definition or example to translate it.</div>
    ${word.review.dueAt ? `<div class="next">Next review · ${esc(new Date(word.review.dueAt).toLocaleString())}</div>` : ''}`);
  $('.reader .edit').onclick = () => edit(word);
  $('.speak').onclick = () => pronounce(word);
  for (const button of modal.querySelectorAll('[data-pair]')) {
    const pair = pairs[button.dataset.pair];
    button.onclick = () => {
      const native = button.getAttribute('aria-pressed') === 'false';
      button.setAttribute('aria-pressed', String(native));
      button.lang = native ? 'ru' : word.language;
      button.textContent = native ? pair.translation || 'Translation missing · edit this card' : pair.foreign || 'No description yet';
    };
  }
}

const field = (name, title, value, required = false) =>
  `<label>${title}<input name="${name}" value="${esc(value)}" ${required ? 'required' : ''}></label>`;
function exampleRow(pair = {}) {
  return `<div class="pair">
    <textarea aria-label="Original text" placeholder="Original" rows="2">${esc(pair.foreign)}</textarea>
    <textarea aria-label="Russian translation" lang="ru" placeholder="Translation" rows="2">${esc(pair.translation)}</textarea>
    <button type="button" class="round remove" aria-label="Remove example">${icon('close')}</button>
  </div>`;
}
export function editCard(word, languages, done) {
  const isNew = !word.revision;
  const examples = (name, title) => `<section class="editor-group" id="${name}">
    <div><h3>${title}s</h3><button type="button" class="text-button append">${icon('plus')}Add ${title.toLowerCase()}</button></div>
    <div class="pairs">${(word[name] || []).map(exampleRow).join('')}</div></section>`;
  openDialog('editor', `<form id="save">
    <div class="modal-head"><h2>${isNew ? 'Add word' : 'Edit word'}</h2>${closeButton}</div>
    <div class="two">
      <label>Learning language<select name="language">${Object.entries(languages).map(([code,name]) =>
        `<option value="${code}" ${code === word.language ? 'selected' : ''}>${esc(name)} (${code})</option>`).join('')}</select></label>
      ${field('pronunciation', 'Pronunciation', word.pronunciation)}
      ${field('word','Word *',word.word,true)}
      ${field('translation','Russian translation *',word.translation,true)}
    </div>
    ${field('aliases','Other Russian translations (separate with a semicolon)',word.aliases?.join('; '))}
    <div class="two">
      <label>Definition<textarea name="foreign" rows="3">${esc(word.description?.foreign)}</textarea></label>
      <label>Definition in Russian<textarea name="native" lang="ru" rows="3">${esc(word.description?.translation)}</textarea></label>
    </div>
    ${examples('phrases','Phrase')}${examples('sentences','Sentence')}
    ${word.sources?.length ? `<p class="sources">From ${word.sources.map(esc).join(', ')}</p>` : ''}
    <footer><div id="problem" role="alert"></div>
      <div class="actions">${isNew ? '' : `<button type="button" class="round danger" title="Delete word" aria-label="Delete word">${icon('bin')}</button>`}
        <button type="button" class="secondary cancel">Cancel</button>
        <button class="primary" type="submit">${icon('check')}Save word</button>
      </div>
    </footer></form>`);
  const form = $('#save');
  form.querySelector('[name="' + (word.word && !word.translation ? 'translation' : 'word') + '"]').focus();
  $('.cancel').onclick = () => modal.close();
  form.addEventListener('click', event => {
    const button = event.target.closest('button');
    if (button?.classList.contains('append')) {
      const pairs = button.closest('section').querySelector('.pairs');
      pairs.insertAdjacentHTML('beforeend', exampleRow());
      pairs.lastElementChild.querySelector('textarea').focus();
    }
    if (button?.classList.contains('remove')) button.closest('.pair').remove();
  });
  const collect = name => [...form.querySelectorAll('#' + name + ' .pair')].map(row => {
    const [foreign, translation] = row.querySelectorAll('textarea');
    return {foreign: foreign.value, translation: translation.value};
  });
  let busy = false;
  async function submit(remove) {
    if (busy) return;
    busy = true;
    const values = Object.fromEntries(new FormData(form));
    try {
      const saved = remove ? await api('words/' + word.id + '/delete', {revision: word.revision})
       : await api('words', { ...word, language: values.language, word: values.word, translation: values.translation,
          pronunciation: values.pronunciation, aliases: values.aliases.split(';'),
          description: {foreign:values.foreign, translation:values.native},
          phrases: collect('phrases'), sentences: collect('sentences') });
      modal.close();
      notify(remove ? 'Word deleted' : 'Word saved');
      await done(saved);
    } catch (error) { if (form.isConnected) $('#problem').textContent = error.message; }
    finally { busy = false; }
  }
  form.onsubmit = event => { event.preventDefault(); submit(false); };
  if (!isNew) $('.danger').onclick = () => {
    if (confirm('Delete “' + word.word + '” and its review history?')) submit(true);
  };
}
