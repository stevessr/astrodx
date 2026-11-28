'use strict';

const majdata = 'https://majdata.net';
const chartId = /^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/;
const categoryLabels = { original: '原创曲', community: '社区谱面' };
const knownIncompatible = new Map([
  ['96ade0a1-d785-4669-b9e0-721aa4288abd', '月下繚乱 ~2022 Re:Master~ 的 EXPERT 谱面'],
  ['557ea0c8-4e5e-4681-8bcc-a4bca080b2d2', '勇气之火的 MASTER 谱面'],
]);

const catalog = document.querySelector('#catalog');
const template = document.querySelector('#chart-card');
const search = document.querySelector('#search');
const count = document.querySelector('#catalog-count');
const empty = document.querySelector('#empty');
const buttons = [...document.querySelectorAll('[data-category]')];
const pasteForm = document.querySelector('#paste-form');
const pasteInput = document.querySelector('#song-url');
const pasteError = document.querySelector('#paste-error');
const feedback = document.querySelector('#import-feedback');
const status = document.querySelector('#import-status');
const setup = document.querySelector('#setup');
const importMode = document.querySelector('#import-mode');
const picoFallback = encodeURIComponent(document.querySelector('#pico-release').href);
const requestedMode = new URLSearchParams(window.location.search).get('platform');
const isAndroid = /\bAndroid\b/i.test(navigator.userAgent);
if (requestedMode === 'pico' || (requestedMode !== 'linux' && isAndroid)) {
  importMode.value = 'pico';
}

let activeCategory = 'all';
let previousAction;

function importHref(id) {
  if (importMode.value === 'pico') {
    return `intent://majdata/${id}#Intent;scheme=astrodx-import;package=com.astrodx.pico;S.browser_fallback_url=${picoFallback};end`;
  }
  return 'astrodx-import://majdata/' + id;
}

function normalize(text) {
  return text.normalize('NFKC').toLowerCase();
}

function chartFromUrl(value) {
  const link = value.trim();
  if (!/^https:\/\/majdata\.net\/song\?/i.test(link)) return null;
  let url;
  try {
    url = new URL(link);
  } catch {
    return null;
  }
  if (url.origin !== majdata || url.username || url.password || url.pathname !== '/song') {
    return null;
  }
  const ids = url.searchParams.getAll('id');
  const id = ids.length === 1 ? ids[0].toLowerCase() : '';
  return chartId.test(id) ? id : null;
}

function showImportStatus(label, action) {
  previousAction = action;
  feedback.hidden = false;
  const guidance = importMode.value === 'pico'
    ? '请允许浏览器打开 AstroDX，下载完成后在游戏曲库查看结果。'
    : '请允许浏览器打开 AstroDX 或导入助手，再到游戏曲库查看结果。';
  status.textContent = label + '：' + guidance;
}

function createCard(chart) {
  const card = template.content.firstElementChild.cloneNode(true);
  const sourceUrl = majdata + '/song?id=' + chart.id;
  const category = categoryLabels[chart.category];

  card.querySelector('.category').textContent = category;
  card.querySelector('.chart-title').textContent = chart.title;
  card.querySelector('.artist').textContent = chart.artist;
  card.querySelector('.designer').textContent = '谱师 · ' + chart.designer;

  const cover = card.querySelector('img');
  cover.addEventListener('error', () => { cover.hidden = true; }, { once: true });
  cover.src = majdata + '/api3/api/maichart/' + chart.id + '/image';

  const difficulties = card.querySelector('.difficulties');
  for (const [tier, level] of chart.levels) {
    const item = document.createElement('li');
    item.className = 'difficulty';
    item.dataset.tier = tier;
    item.textContent = tier + ' ' + level;
    difficulties.append(item);
  }

  const importLink = card.querySelector('.import');
  importLink.setAttribute('aria-label', '导入 AstroDX：' + chart.title);
  importLink.addEventListener('click', () => showImportStatus(chart.title, importLink));

  const sourceLink = card.querySelector('.source');
  sourceLink.href = sourceUrl;
  sourceLink.setAttribute('aria-label', '查看原谱：' + chart.title);
  return card;
}

const cards = charts.map((chart) => ({
  id: chart.id,
  category: chart.category,
  content: createCard(chart),
  keywords: normalize([
    chart.title, chart.artist, chart.designer, chart.id, categoryLabels[chart.category],
    ...chart.levels.map(([tier, level]) => tier + ' ' + level),
  ].join(' ')),
}));

function updateImportLinks() {
  for (const card of cards) {
    card.content.querySelector('.import').href = importHref(card.id);
  }
}

function filterCharts() {
  const terms = normalize(search.value).trim().split(/\s+/);
  let visible = 0;
  for (const card of cards) {
    const matchesCategory = activeCategory === 'all' || card.category === activeCategory;
    const matchesSearch = terms.every((term) => card.keywords.includes(term));
    card.content.hidden = !matchesCategory || !matchesSearch;
    if (!card.content.hidden) visible += 1;
  }
  count.textContent = visible + ' / ' + cards.length + ' 个谱包';
  empty.hidden = visible !== 0;
}

catalog.append(...cards.map((card) => card.content));
updateImportLinks();
importMode.addEventListener('change', updateImportLinks);
window.addEventListener('pageshow', updateImportLinks);
search.addEventListener('input', filterCharts);
for (const button of buttons) {
  button.addEventListener('click', () => {
    activeCategory = button.dataset.category;
    for (const filter of buttons) filter.setAttribute('aria-pressed', String(filter === button));
    filterCharts();
  });
}

document.querySelector('#toolbar').hidden = false;
importMode.closest('label').hidden = false;
pasteForm.closest('details').hidden = false;
filterCharts();

pasteInput.addEventListener('input', () => {
  pasteError.textContent = '';
  pasteInput.removeAttribute('aria-invalid');
});
pasteForm.addEventListener('submit', (event) => {
  event.preventDefault();
  const id = chartFromUrl(pasteInput.value);
  let error = '';
  if (!id) error = '请输入 Majdata.Net 的曲目链接，例如 https://majdata.net/song?id=…';
  if (knownIncompatible.has(id)) {
    error = '当前 AstroDX 无法解析' + knownIncompatible.get(id) + '，因此无法导入整个谱包。';
  }
  if (error) {
    pasteError.textContent = error;
    pasteInput.setAttribute('aria-invalid', 'true');
    pasteInput.focus();
    return;
  }
  const chart = charts.find((candidate) => candidate.id === id);
  showImportStatus(chart?.title ?? '曲目导入', event.submitter || pasteInput);
  window.location.href = importHref(id);
});

document.querySelector('#dismiss-status').addEventListener('click', () => {
  feedback.hidden = true;
  if (previousAction && previousAction.getClientRects().length) previousAction.focus();
});

function openSetupFromHash() {
  if (window.location.hash === '#setup') setup.open = true;
}

for (const link of document.querySelectorAll('a[href="#setup"]')) {
  link.addEventListener('click', () => { setup.open = true; });
}
window.addEventListener('hashchange', openSetupFromHash);
openSetupFromHash();
