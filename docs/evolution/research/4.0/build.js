// Writes the mock-ups' HTML and renders them: node build.js [name…]. Needs Playwright and, on Linux, Inter and Noto Sans SC.
const fs = require('fs'), path = require('path')
const icons = JSON.parse(fs.readFileSync(path.join(__dirname, 'icons.json'), 'utf8'))   // Lucide, ISC licence
const i = (name, cls = '') => `<svg class="i ${cls}" viewBox="0 0 24 24" aria-hidden="true">${icons[name]}</svg>`
const logo = name => fs.readFileSync(path.join(__dirname, 'logos', name + '.svg'), 'utf8').replace(/<\?xml.*?\?>\s*/, '').trim()

// The logo's own marks: three amber bars for the voice, the crimson caret for what's written.
const voice = (h = 14) => `<svg class="mark" height="${h}" viewBox="0 0 42 52" aria-hidden="true"><g fill="var(--voice-fill)"><rect x="0" y="13" width="10" height="26" rx="5"/><rect x="16" y="1" width="10" height="50" rx="5"/><rect x="32" y="9" width="10" height="34" rx="5"/></g></svg>`
const caret = (h = 16) => `<svg class="mark" height="${h}" viewBox="0 0 8 52" aria-hidden="true"><rect width="8" height="52" rx="4" fill="var(--caret)"/></svg>`
const tile = (s = 20) => `<svg class="mark" width="${s}" height="${s}" viewBox="0 0 1024 1024" aria-hidden="true"><rect width="1024" height="1024" rx="230" fill="#1E1D20"/><g fill="#FFA000"><rect x="198" y="379" width="106" height="266" rx="53"/><rect x="351" y="256" width="106" height="512" rx="53"/><rect x="505" y="338" width="106" height="348" rx="53"/></g><rect x="689" y="195" width="106" height="635" rx="53" fill="#E8173F"/></svg>`

const key = k => `<span class="key">${k}</span>`
const keys = (list, plus = '') => `<span class="keys">${list.map(key).join(plus ? `<span class="p">${plus}</span>` : '')}</span>`
const sw = on => `<span class="sw ${on ? 'on' : ''}"></span>`
const menu = t => `<span class="btn">${t}${i('down', 's')}</span>`
const link = t => `<span class="link">${t}${i('right', 's')}</span>`
const row = (title, control, small = '') => `<div class="row"><div class="t">${title}${small ? `<small>${small}</small>` : ''}</div>${control}</div>`

const sidebar = on => `<nav class="side">
  <div class="lights"><i style="background:#FF5F57"></i><i style="background:#FEBC2E"></i><i style="background:#28C840"></i></div>
  <div class="search">${i('search', 's')}<span>搜索</span>⌘K</div>
  ${[['home', 'house', '主页'], ['history', 'history', '历史记录'], ['modes', 'modes', '模式'], ['words', 'words', '词汇'], ['apps', 'apps', '应用'], ['settings', 'settings', '设置']]
    .map(([id, icon, name]) => `<div class="nav ${id === on ? 'on' : ''}">${i(icon)}${name}</div>`).join('\n  ')}
  <div class="foot">${tile(20)}<span class="grow">就绪 · Fn</span><span class="num">4.0.0</span></div>
</nav>`

const page = (on, body, css = '') => `<!doctype html>
<html lang="zh-Hans"><head><meta charset="utf-8"><title>OpenTypeless 4.0.0</title><link rel="stylesheet" href="mock.css">${css ? `<style>${css}</style>` : ''}
<script>if (location.hash === '#dark') document.documentElement.dataset.theme = 'dark'</script></head>
<body><div class="window">
${sidebar(on)}
${body}
</div></body></html>
`

const modeList = on => {
  const m = (id, icon, name, line, k) => `<div class="mode ${id === on ? 'on' : ''}">${i(icon)}<div class="grow"><b class="cut">${name}</b><small class="cut">${line}</small></div><span class="k">${k}</span></div>`
  return `<section class="list">
  <h1>模式</h1>
  ${m('dictate', 'mic', '听写', '整理：标准', 'Fn')}
  ${m('ask', 'ask', '提问', '答案显示在胶囊上方', '右 ⌥')}
  ${m('edit', 'edit', '编辑选中文字', '说出怎么改', 'Fn ⌃')}
  ${m('translate', 'translate', '翻译', '→ 英语', 'Fn ⇧')}
  <div class="label">你的模式<span class="num">3 / 6</span></div>
  ${m('mail', 'mail', '回复邮件', '称呼、简短段落、落款', 'Fn 1')}
  ${m('notes', 'notes', '会议纪要', '决定、讨论、待办', 'Fn 2')}
  ${m('formal', 'formal', '更正式', '更礼貌，适合客户或上级', '关')}
  <div class="mode short">${i('plus')}<div class="grow sec">新建模式</div></div>
  <div class="mode short last">${i('keys')}<div class="grow">按键</div></div>
</section>`
}

const cap = (mark, text, rule) => `<div class="cap">${mark}${text}${rule ? '<span class="rule"></span>' : ''}</div>`

const pages = {
  '01-modes': page('modes', modeList('mail') + `
<main class="detail">
  <div class="head"><h2>回复邮件</h2><span class="grow"></span>${sw(true)}<span class="btn icon">${i('more')}</span></div>
  <div class="sub">按住 Fn 说话时按 1，这一段就写成邮件。</div>
  <div class="panel stage io">
    <div>${cap(voice(), '你说', true)}<div class="said">呃跟小晴说谢谢初稿，我周五之前给意见，然后那个，周一的会能不能改到周二下午</div></div>
    <div>${cap(caret(), '得到')}<div class="got"><p>小晴，你好：</p><p>谢谢你的初稿，我会在周五前给你意见。</p><p>周一的会可以改到周二下午吗？</p><p>祝好<br>小林</p></div></div>
    <div class="bar"><span class="btn ink">试一下</span>改几个字，或按住 Fn 说</div>
    <div class="bar"><span class="grow num">gemini-3.1-flash-lite · 1.2 秒 · $0.0004</span><span>用作示例</span><span>复制</span></div>
  </div>
  <div class="sect"><div class="label"><span class="grow">指令</span>${link('示例 · 1')}<span style="width:16px"></span>${link('关于我：小林')}</div>
    <div class="panel text">把我说的话写成一封回复邮件：称呼、简短的段落和落款。保留我的要点和顺序，语气友好而专业。名字、日期和数字照我说的写。我提了问题，就单独成段，放在最后。</div></div>
  <div class="sect"><div class="label">怎么运行</div>
    <div class="panel runs">
      <div class="two">${row('按键', keys(['⌃', '⌥', '1']))}${row('说话时', keys(['Fn', '1'], '+') + sw(true))}</div>
      <div class="two">${row('上下文', menu('选中的文字'))}${row('模型', menu('与整理相同'))}</div>
      ${row('运行于', `<span class="chip">邮件${i('x', 's')}</span><span class="chip">Outlook${i('x', 's')}</span>${menu('添加应用')}`)}
    </div></div>
</main>`),

  '02-ask': page('modes', modeList('ask') + `
<main class="detail">
  <div class="head"><h2>提问</h2><span class="grow"></span><span class="btn icon">${i('more')}</span></div>
  <div class="sub">按住右 ⌥ 说出问题，答案显示在胶囊上方。先选中一段文字，就是问这一段。</div>
  <div class="panel stage io">
    <div>${cap(voice(), '你问', true)}<div class="said">鸡蛋煮几分钟是溏心的？</div></div>
    <div>${cap(caret(), '回答')}<div class="got">水开后煮六分钟左右，捞出来马上过冷水。</div></div>
    <div class="turn said">刚从冰箱里拿出来的呢？</div>
    <div class="turn got">多煮一分钟，七分钟左右。</div>
    <div class="bar"><span class="btn ink">试一下</span>接着问，或换个问题</div>
    <div class="bar"><span class="grow num">gemini-3.1-flash-lite · 0.8 秒 · $0.0002</span><span>复制</span></div>
  </div>
  <div class="sect"><div class="label"><span class="grow">最近问过</span>${link('历史记录')}</div>
    <div class="panel asked">
      ${[['这段合同里，提前解约要赔多少？', '两个月的租金，要提前三十天书面通知。', '17:20'], ['“截至”和“截止”有什么区别？', '“截至”后面要跟时间，“截止”放在时间后面，或者不带时间。', '14:50'], ['Swift 里怎么把数组按两个字段排序？', '用元组比较：先比第一个字段，相同再比第二个。', '昨天'], ['这封信的语气会不会太硬？', '有一点。把“必须”改成“希望”，会缓和一些。', '昨天']]
        .map(([q, a, t]) => `<div class="row"><div class="t"><div class="cut">${q}</div><small class="cut">${a}</small></div><small class="num">${t}</small></div>`).join('')}
    </div></div>
  <div class="sect"><div class="label">怎么运行</div>
    <div class="panel runs"><div class="two">${row('按键', `<span class="btn" style="padding:0 8px 0 2px">${key('右 ⌥')}${i('down', 's')}</span>`)}${row('模型', menu('与整理相同'))}</div>
      <div class="two">${row('关于我', link('小林 · 产品设计'))}${row('选中的文字', '<span class="link">有选中就一起问</span>')}</div></div></div>
</main>`, `.asked { padding: 2px 20px; } .asked .row { min-height: 52px; } .asked .t div { font-size: 14px; } .asked small.num { align-self: flex-start; margin-top: 11px; }`),
}

module.exports = { page, i, logo, voice, caret, tile, key, keys, sw, menu, link, row, cap, pages }

if (require.main === module) (async () => {
  try { require('./pages.js')(module.exports) } catch (e) { if (e.code !== 'MODULE_NOT_FOUND') throw e }
  const { chromium } = require('playwright')
  const browser = await chromium.launch()
  const only = process.argv.slice(2)
  for (const [name, html] of Object.entries(pages)) {
    if (only.length && !only.includes(name)) continue
    const file = path.join(__dirname, name + '.html')
    fs.writeFileSync(file, html)
    for (const theme of ['light', 'dark']) {
      if (theme === 'dark' && !['01-modes', '03-home'].includes(name) && !process.env.ALL) continue
      const p = await browser.newPage({ viewport: { width: 1180, height: 760 }, deviceScaleFactor: 2 })
      await p.goto('file://' + file + (theme === 'dark' ? '#dark' : ''))
      await p.evaluate(() => document.fonts.ready)
      const faults = await p.evaluate(check)
      if (faults.length) console.log(name, theme, faults.join('\n   '))
      await p.screenshot({ path: path.join(process.env.OUT || __dirname, name + (theme === 'dark' ? '-dark' : '') + '.png'), omitBackground: true })
      await p.close()
    }
  }
  await browser.close()
})()

// What a picture may not have: text cut or past its box, text under 4.5:1.
function check() {
  const out = [], rgb = s => (s.match(/[\d.]+/g) || []).map(Number)
  const lum = c => { const f = v => (v /= 255) <= .03928 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4; return .2126 * f(c[0]) + .7152 * f(c[1]) + .0722 * f(c[2]) }
  const ground = el => { const stack = []; for (let e = el; e; e = e.parentElement) { const c = rgb(getComputedStyle(e).backgroundColor); if (c.length && c[3] !== 0) { stack.push(c); if (c[3] === undefined || c[3] === 1) break } }
    let g = stack.length ? stack.pop().slice(0, 3) : [255, 255, 255]; while (stack.length) { const c = stack.pop(); g = g.map((v, k) => v * (1 - c[3]) + c[k] * c[3]) }
    if (el.closest('.stage')) g = g.map((v, k) => v * .9 + [255, 160, 0][k] * .1); return g }
  const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
  while (walk.nextNode()) {
    const n = walk.currentNode; if (!n.textContent.trim() || n.parentElement.closest('script,style')) continue
    const el = n.parentElement, r = document.createRange(); r.selectNodeContents(n); const b = r.getBoundingClientRect(), t = n.textContent.trim().slice(0, 24)
    if (b.right > 1168 || b.bottom > 752 || b.left < 0) out.push(`outside: ${t} ${Math.round(b.right)},${Math.round(b.bottom)}`)
    const a = lum(rgb(getComputedStyle(el).color)), g = lum(ground(el)), c = (Math.max(a, g) + .05) / (Math.min(a, g) + .05)
    if (c < 4.5) out.push(`contrast ${c.toFixed(2)}: ${t}`)
    for (let e = el; e && e !== document.body; e = e.parentElement) { const q = e.getBoundingClientRect(), s = getComputedStyle(e); if (s.overflow === 'hidden' && !e.classList.contains('window') && (b.right > q.right + 1)) { out.push(`cut: ${t}`); break }
      if (e.classList.contains('panel') && (b.right > q.right - 8 || b.bottom > q.bottom - 4)) out.push(`past its panel: ${t}`) }
  }
  return out
}
