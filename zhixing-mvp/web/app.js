// 前端只做三件事：拿 JSON、改数字、换 class
const LV = { normal: '正常', attention: '关注', warning: '预警', severe: '严重' };
const LBL = { normal: '正常', inner: '内圈', outer: '外圈', ball: '滚动体' };
const POS = ['1L', '1R', '2L', '2R'];

let cases = [];
let cur = null;
let scenario = null;
let requestId = 0;

const $ = (id) => document.getElementById(id);

async function getJSON(url, opt) {
  const r = await fetch(url, opt);
  if (!r.ok) throw new Error(url + ' ' + r.status);
  return r.json();
}

function renderTabs() {
  const box = $('tabs');
  box.innerHTML = '';
  cases.forEach(({position, case_id: id}) => {
    const b = document.createElement('button');
    b.className = 'tab' + (cur && cur.case_id === id ? ' on' : '');
    b.textContent = position;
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

  POS.forEach((p) => {
    const el = $('ax-' + p);
    el.setAttribute('class', 'axbox' + (p === d.position ? ' sel lv-' + d.level : ''));
  });

  $('d-case').textContent = d.case_id;
  $('d-true').textContent = LBL[d.label_true] || d.label_true;
  $('d-source').textContent = scenario.evidence.find(item => item.case_id === d.case_id)?.source || d.case_id;
  $('d-pred').textContent = LBL[d.label_pred] || d.label_pred;
  $('d-pred').className = 'big c-' + d.level;
  $('d-conf').textContent = (d.confidence * 100).toFixed(0) + '%';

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
  renderTabs();
}

async function loadCase(id) {
  const token = ++requestId;
  $('reveal').open = false;
  $('run').disabled = true;
  $('run').textContent = '运行诊断';
  $('hint').textContent = '加载中…';
  try {
    const data = await getJSON('/api/case/' + id);
    if (token === requestId) render(data);
  } catch (e) {
    if (token === requestId) $('hint').textContent = '加载失败：' + e.message;
  } finally {
    if (token === requestId) $('run').disabled = !cur;
  }
}

async function diagnose() {
  if (!cur) return;
  const token = ++requestId;
  const btn = $('run');
  btn.disabled = true;
  btn.textContent = '诊断中…';
  $('hint').textContent = '模型推理中，约 1 秒';
  try {
    const data = await getJSON('/api/diagnose/' + cur.case_id, { method: 'POST' });
    if (token === requestId) render(data);
  } catch (e) {
    if (token === requestId) $('hint').textContent = '诊断失败：' + e.message;
  } finally {
    if (token === requestId) {
      btn.disabled = false;
      btn.textContent = '运行诊断';
    }
  }
}

function bind() {
  $('run').onclick = diagnose;
  POS.forEach((p) => {
    $('ax-' + p).onclick = () => {
      const binding = cases.find(item => item.position === p);
      if (binding) loadCase(binding.case_id);
    };
  });
  document.addEventListener('keydown', (e) => {
    const i = parseInt(e.key, 10);
    if (i >= 1 && i <= cases.length) loadCase(cases[i - 1].case_id);
  });
}

(async function init() {
  bind();
  try {
    scenario = (await getJSON('/scenario.json')).scenario;
    cases = scenario.bindings;
    for (const binding of cases) {
      const item = document.createElement('li');
      item.textContent = binding.script;
      $('scenario-script').appendChild(item);
    }
    $('scenario-debrief').textContent = scenario.debrief;
    renderTabs();
    if (cases.length) await loadCase(cases[0].case_id);
  } catch (e) {
    $('hint').textContent = '请确认服务已启动：python server.py';
  }
})();
