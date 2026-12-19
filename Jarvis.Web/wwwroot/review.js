import { $, esc, icon, api, timeLabel, due, pronounce } from './ui.js';

const batchSize = 10;
const sections = [
  ['description', 'Definition', 'book'],
  ['phrases', 'Phrases', 'phrases'],
  ['sentences', 'Sentences', 'sentences']
];

function shuffle(array) {
  for (let i = array.length - 1; i > 0; i--) {
    const j = Math.floor(Math.random() * (i + 1));
    [array[i], array[j]] = [array[j], array[i]];
  }
  return array;
}

export function reviewView(words, data, restart) {
  const root = $('#review');
  const ready = words.filter(due);
  const practice = !ready.length;
  const scheduled = ready.filter(w => w.review.reviews).sort((a,b) => Date.parse(a.review.dueAt) - Date.parse(b.review.dueAt));
  const fresh = shuffle(ready.filter(w => !w.review.reviews));
  const queue = (practice ? shuffle([...words]) : scheduled.concat(fresh)).slice(0, batchSize);
  let index = 0, native = false, busy = false, revealed = new Set();
  const back = `<a class="back" href="#library">${icon('back')}Library</a>`;

  function paint() {
    const word = queue[index];
    if (!word) {
      root.innerHTML = `<div class="finished panel">
        <img src="/study.svg" width="350" alt="">
        <h1>${index ? 'Session complete!' : 'No words yet'}</h1>
        <p>${index ? 'You practiced ' + index + (index === 1 ? ' word.' : ' words.') : 'Add a word to your library to begin.'}</p>
        <div class="actions">${back}${index ? '<button class="primary" id="again">Another round' + icon('arrow') + '</button>' : ''}</div>
      </div>`;
      if (index) $('#again').onclick = restart;
      return;
    }
    const items = sections.map(([key, label, symbol]) => {
      const content = key === 'description' ? (word.description.foreign || word.description.translation ? [word.description] : []) : word[key];
      if (!content.length) return '';
      const open = revealed.has(key);
      return `<details data-section="${key}" ${open ? 'open' : ''}><summary>${icon(symbol)}${label}${icon('down')}</summary>
        <div class="examples">${content.map(pair =>
          `<p>${esc((native ? pair.translation : pair.foreign) || (native ? 'Translation missing' : 'Definition missing'))}</p>`
        ).join('')}</div></details>`;
    }).join('');
    const intervals = data.intervals[word.review.intervalDays];
    root.innerHTML = `<div class="review-bar">${back}<span>${practice ? 'Free practice' : 'Review'} · ${index + 1} of ${queue.length}</span>
        <progress max="${queue.length}" value="${index+1}"></progress></div>
      <article class="panel ${native ? 'native' : ''}">
        <div class="eyebrow">${native ? 'Russian' : esc(data.languages[word.language])}</div>
        <div class="headword">
          <h1 lang="${native ? 'ru' : word.language}">${esc(native ? word.translation : word.word)}</h1>
          ${native ? '' : '<button class="round speak" aria-label="Listen">' + icon('sound') + '</button>'}
        </div>
        ${native && word.aliases.length ? `<p class="synonyms">${word.aliases.map(esc).join(' · ')}</p>` : ''}
        <div class="review-details" lang="${native ? 'ru' : word.language}">${items}</div>
        <button class="${native ? 'secondary' : 'primary'}" id="flip">${icon('flip')}${native ? 'Flip back' : 'Flip card'} <kbd>Space</kbd></button>
      </article>
      <div class="grading">${!native ? '' : practice ?
        `<button class="primary" id="next">Next card ${icon('arrow')}</button><p>Free practice keeps your review dates unchanged.</p>` :
        `<p>How well did you remember?</p><div class="ratings">${Object.entries(intervals).map(([label,minutes], i) =>
          `<button class="${label}" data-rating="${label}" title="Press ${i+1}">${label}<small>${timeLabel(minutes)}</small></button>`
        ).join('')}</div>`}</div><div id="review-error" role="alert"></div>`;
    if (!native) $('.speak').onclick = () => pronounce(word);
    $('#flip').onclick = () => {
      if (busy) return;
      revealed = new Set([...root.querySelectorAll('details[open]')].map(d => d.dataset.section));
      native = !native;
      paint();
      if (root.getBoundingClientRect().top < 0) root.scrollIntoView({block:'start'});
    };
    if (native && practice) $('#next').onclick = () => advance();
    for (const button of root.querySelectorAll('[data-rating]')) {
      button.onclick = () => advance(button.dataset.rating);
    }
  }

  async function advance(rating) {
    if (busy) return;
    busy = true;
    const word = queue[index];
    const errorBox = $('#review-error');
    try {
      if (rating) await api('words/' + word.id + '/review', {revision:word.revision, rating});
      if (!errorBox.isConnected) return;
      index++;
      native = false;
      revealed.clear();
      paint();
      window.scrollTo(0,0);
    } catch (error) {
      errorBox.textContent = error.message + ' ';
      const retry = document.createElement('button');
      retry.textContent = 'Reload session';
      retry.onclick = restart;
      errorBox.append(retry);
    } finally { busy = false; }
  }
  paint();
  return {
    handleKey(event) {
      if (event.repeat || !queue[index] || busy) return;
      if (event.code === 'Space' && !event.target.closest('summary, button:not(#flip)')) {
        event.preventDefault();
        $('#flip').click();
      } else if (native && /^[1-4]$/.test(event.key)) {
        root.querySelectorAll('[data-rating]')[Number(event.key) - 1]?.click();
      }
    }
  };
}
