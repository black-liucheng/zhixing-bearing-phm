// 前端只做三件事：拿 JSON、改数字、换 class
const LV = { normal: '正常', attention: '关注', warning: '预警', severe: '严重' };
const LBL = { normal: '正常', inner: '内圈', outer: '外圈', ball: '滚动体' };
const POS = ['1L', '1R', '2L', '2R'];

let cases = [];
let cur = null;
let scenario = null;
let selectedCase = null;
let selectionVersion = 0;

const $ = (id) => document.getElementById(id);

async function getJSON(url, opt) {
  const r = await fetch(url, opt);
  if (!r.ok) throw new Error(url + ' ' + r.status);
  return r.json();
}

function renderTabs() {
  const box = $('tabs');
  box.innerHTML = '';
  let reserve = 0;
  cases.forEach((id) => {
    const b = document.createElement('button');
    b.className = 'tab' + (cur && cur.case_id === id ? ' on' : '');
    const binding = scenario?.bindings.find(b => b.case_id === id);
    b.textContent = scenario ? (binding?.position || '备用 ' + (++reserve)) : id.replace('_', ' ');
    b.onclick = () => loadCase(id);
    box.appendChild(b);
  });
}

function setFigs(d) {
  ['wave', 'cwt', 'envelope'].forEach((k) => {
    const img = $('img-' + k);
    img.onerror = () => { img.style.visibility = 'hidden'; };
    img.onload = () => { img.style.visibility = 'visible'; };
    img.src = d.images[k] + '?t=' + Date.now();
  });
}

function render(d) {
  cur = d;
  renderTabs();

  POS.forEach((p) => {
    const el = $('ax-' + p);
    el.setAttribute('class', 'axbox' + (p === d.position ? ' sel lv-' + d.level : ''));
  });

  $('d-case').textContent = d.position;
  $('d-source').textContent = d.provenance
    ? (d.provenance.synthetic ? '基于 CWRU 的加噪演示样本' : 'CWRU 原始记录窗口')
    : '来源未记录';
  const predicted = LBL[d.label_pred] || d.label_pred;
  $('d-pred').textContent = d.level === 'attention' && d.label_pred !== 'normal' ? '疑似' + predicted : predicted;
  $('d-pred').className = 'big c-' + d.level;
  $('d-conf').textContent = (d.confidence * 100).toFixed(2) + '%';

  const probs = $('d-probs');
  probs.innerHTML = '';
  Object.keys(LBL).forEach((k) => {
    const v = d.probs[k] || 0;
    const row = document.createElement('div');
    row.className = 'prow';
    row.innerHTML = '<span>' + LBL[k] + '</span>' +
      '<div class="pbar"><i style="width:' + (v * 100).toFixed(0) + '%"></i></div>' +
      '<b>' + v.toFixed(2) + '</b>';
    probs.appendChild(row);
  });

  const pill = $('l-pill');
  pill.textContent = LV[d.level];
  pill.className = 'pill lv-' + d.level;
  $('l-reason').textContent = d.reason;

  $('o-id').textContent = d.workorder.id;
  $('o-pos').textContent = d.workorder.position;
  $('o-action').textContent = d.workorder.action;
  $('o-due').textContent = d.workorder.deadline || '—';
  $('o-status').textContent = d.workorder.status === 'open' ? '待处理' : '已关闭';
  $('o-status').className = 'st-' + d.workorder.status;

  setFigs(d);
  $('hint').textContent = '';
  $('tip').textContent = '点击轴箱查看状态';
}

async function loadCase(id) {
  const version = ++selectionVersion;
  selectedCase = id;
  $('hint').textContent = '加载中…';
  try {
    const d = await getJSON('/api/case/' + encodeURIComponent(id) + (scenario ? '?demo=1' : ''));
    if (version === selectionVersion) render(d);
  } catch (e) {
    if (version === selectionVersion) $('hint').textContent = '加载失败：' + e.message;
  }
}

async function diagnose() {
  if (!cur || cur.case_id !== selectedCase) return;
  const version = selectionVersion;
  const id = cur.case_id;
  const btn = $('run');
  btn.disabled = true;
  btn.textContent = '诊断中…';
  $('hint').textContent = '模型推理中，约 1 秒';
  try {
    const d = await getJSON('/api/diagnose/' + encodeURIComponent(id) + (scenario ? '?demo=1' : ''),
      { method: 'POST' });
    if (version === selectionVersion) render(d);
  } catch (e) {
    if (version === selectionVersion) $('hint').textContent = '诊断失败：' + e.message;
  } finally {
    btn.disabled = false;
    btn.textContent = '运行诊断';
  }
}

function bind() {
  $('run').onclick = diagnose;
  POS.forEach((p) => {
    $('ax-' + p).onclick = () => {
      const binding = scenario?.bindings.find(b => b.position === p);
      if (binding) { loadCase(binding.case_id); return; }
      if (cur && cur.position === p) { loadCase(cur.case_id); return; }
      $('tip').textContent = '轴箱 ' + p + '：当前案例未接入数据（演示版只覆盖一个轴箱）';
    };
  });
  document.addEventListener('keydown', (e) => {
    const i = parseInt(e.key, 10);
    const id = scenario ? scenario.bindings[i - 1]?.case_id : cases[i - 1];
    if (id) loadCase(id);
  });
}

(async function init() {
  bind();
  try {
    const payload = await getJSON('/api/cases');
    scenario = payload.scenario;
    const mainIds = scenario?.bindings.map(b => b.case_id) || [];
    cases = [...mainIds, ...payload.cases.filter(id => !mainIds.includes(id))];
    renderTabs();
    const mainCase = scenario?.bindings.find(b => b.position === '1L');
    if (mainCase || cases.length) await loadCase(mainCase?.case_id || cases[0]);
  } catch (e) {
    $('hint').textContent = '请确认服务已启动：python server.py';
  }
})();
