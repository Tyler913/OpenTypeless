// Home, Settings and Words. The Modes pages are in build.js.
module.exports = ({ page, i, logo, voice, caret, key, keys, sw, menu, link, row, cap, pages }) => {
  // ---- Home
  const bars = [0, 25, 47, 73, 20, 0, 6, 65, 63, 67, 17, 0, 0, 10, 0, 0, 47, 39, 0, 0, 53, 46, 11, 21, 54, 0, 9, 17, 17, 13]
  const chart = `<svg width="484" height="92" viewBox="0 0 484 92" aria-hidden="true">${bars.map((v, n) => {
    const h = v ? v * 1.14 : 1.5, last = n === bars.length - 1
    return `<rect x="${(n * 16.2).toFixed(1)}" y="${(90 - h).toFixed(1)}" width="13" height="${h.toFixed(1)}" rx="${v ? 2 : .7}" fill="var(${last ? '--voice-fill' : v ? '--heat2' : '--heat0'})"/>`
  }).join('')}<path d="M0 54.5H484" stroke="var(--secondary)" stroke-opacity=".45" stroke-dasharray="3 3"/></svg>`
  // Sixteen weeks, Monday to Sunday, as strong as each day's dictation; the week in progress ends today, a Wednesday.
  const seed = '1233120 2124211 3441220 1232310 2442110 0123211 2331420 1244310 3423120 2134220 1420331 2341210 3224410 1034220 1213420 211'.split(' ')
  const heat = seed.map((w, x) => [...w].map((v, y) => {
    const today = x === seed.length - 1 && y === w.length - 1
    return `<rect x="${24 + x * 17.4}" y="${20 + y * 17.4}" width="14" height="14" rx="3.5" fill="var(${v === '4' ? '--voice-fill' : '--heat' + v})"${today ? ' stroke="var(--primary)" stroke-width="1.5"' : ''}/>`
  }).join('')).join('')
  const months = [[0, '9月'], [4, '10月'], [8, '11月'], [13, '12月']].map(([x, t]) => `<text x="${24 + x * 17.4}" y="11">${t}</text>`).join('') +
    [[0, '一'], [2, '三'], [4, '五'], [6, '日']].map(([y, t]) => `<text x="0" y="${31 + y * 17.4}">${t}</text>`).join('')
  const figure = (t, line, v, unit = '') => `<div class="row"><div class="t">${t}<small class="num">${line}</small></div><div class="fig num">${v}<span>${unit}</span></div></div>`
  const recent = [
    ['把发布评审改到周五下午三点，请设计组的人也来。', '20:30', '12 秒', 1],
    ['我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。', '19:42', '14 秒'],
    ['小晴，你好：谢谢你的初稿，我会在周五前给你意见。周一的会可以改到周二下午吗？', '18:48', '回复邮件'],
    ['这周的进展：引导流程做完了，账单迁移按计划进行，搜索重写还需要一周。下周先把帮助文档补齐，再安排第二轮试用。', '昨天 18:54', '1:35'],
    ['这个函数先别拆，等测试补上再说。', '昨天 16:24', '23 秒'],
    ['会议纪要：周五发布已经定了；试用的人数讨论过，还没有定。', '昨天 11:54', '会议纪要'],
  ]
  pages['03-home'] = page('home', `<main class="home">
  <div class="panel stage hero">
    <div class="left"><div class="hold">按住 ${'<span class="key big">Fn</span>'} 说话</div>
      <small>节省的时间</small><div class="hours">9<span>小时</span>7<span>分钟</span></div></div>
    <div class="right"><span class="link pad">${i('pad')}打开草稿本</span>${chart}<small>最近 30 天</small></div>
  </div>
  <div class="cols">
    <section class="panel recent"><div class="top"><b class="grow">最近</b>${link('历史记录')}</div>
      ${recent.map(([t, at, note, first]) => `<div class="row">${first ? `<span class="now">${caret(16)}</span>` : ''}<div class="t two-lines">${t}</div><small class="num">${at}<br>${note}</small></div>`).join('\n      ')}
    </section>
    <section class="panel side-panel"><div class="top"><b class="grow">活跃度</b><small>连续 4 天 · 最长 12 天</small></div>
      <svg class="heat" width="300" height="142" viewBox="0 0 300 142" role="img" aria-label="活跃度，最近 16 周">${months}${heat}</svg>
      ${figure('总字数', '本月 18,781', '173,274')}
      ${figure('说话速度', '是打字的 1.5 倍', '146', '字/分钟')}
      ${figure('听写次数', '今天 6', '2,110')}
      ${figure(`花费<span class="link when">本月${i('down', 's')}</span>`, '转写 $0.23 · 整理 $0.13', '$0.36')}
    </section>
  </div>
  <div class="panel strip">${[['mic', '听写', ['Fn']], ['ask', '提问', ['右 ⌥']], ['edit', '编辑选中', ['Fn', '⌃']], ['translate', '翻译', ['Fn', '⇧']], ['mail', '回复邮件', ['Fn', '1']], ['notes', '会议纪要', ['Fn', '2']]]
    .map(([icon, name, k]) => `<div>${i(icon)}<span>${name}<small>${k.join(' ')}</small></span></div>`).join('')}</div>
</main>`, `
.home { flex: 1; padding: 28px 32px; display: flex; flex-direction: column; gap: 16px; }
.hero { height: 172px; padding: 20px; display: flex; justify-content: space-between; }
.hold { font-size: 20px; font-weight: 600; display: flex; align-items: center; gap: 10px; height: 38px; margin-bottom: 14px; }
.hours { font-size: 56px; line-height: 60px; font-weight: 600; letter-spacing: -1px; white-space: nowrap; }
.hours span { font-size: 20px; font-weight: 400; letter-spacing: 0; color: var(--secondary); margin: 0 12px 0 6px; }
.right { display: flex; flex-direction: column; align-items: flex-end; }
.right small { margin-top: 4px; } .right > svg { margin-top: auto; }
.pad { gap: 7px; font-size: 13px; } .pad svg { width: 16px; height: 16px; }
.cols { flex: 1; min-height: 0; display: grid; grid-template-columns: 1fr 340px; gap: 16px; }
.cols .panel { padding: 6px 20px 8px; display: flex; flex-direction: column; }
.top { height: 40px; display: flex; align-items: center; } .top b { font-weight: 600; }
.now { position: absolute; margin-left: -12px; }
.recent .row { flex: 1; min-height: 0; border-top: 1px solid var(--hairline); gap: 12px; }
.recent .row small { text-align: right; width: 72px; flex: none; }
.two-lines { display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden; line-height: 21px; }
.heat { margin: 4px 0 8px; } .heat text { font-size: 11px; fill: var(--secondary); }
.side-panel .row { flex: 1; min-height: 0; border-top: 1px solid var(--hairline); }
.when { margin-left: 8px; vertical-align: 1px; }
.fig { font-size: 20px; font-weight: 600; } .fig span { font-size: 12px; font-weight: 400; color: var(--secondary); margin-left: 4px; } .fig span:empty { display: none; }
.strip { display: grid; grid-template-columns: repeat(6, 1fr); height: 64px; align-items: center; }
.strip > div { display: flex; align-items: center; gap: 12px; padding-left: 20px; height: 36px; } .strip > div + div { border-left: 1px solid var(--hairline); }
.strip svg { color: var(--secondary); } .strip span { line-height: 19px; white-space: nowrap; }
`)

  // ---- Settings, on AI providers
  const mark = l => `<span class="logo">${l}</span>`
  const step = (l, model, line) => `<div class="step"><div class="model">${mark(logo(l))}<div class="grow"><b>${model}</b><small class="num">${line}</small></div><span class="btn">更换</span></div></div>`
  pages['04-settings'] = page('settings', `<main class="sheet">
  <div class="head"><h1 class="grow">设置</h1><div class="seg"><span>通用</span><span>录音与文字</span><span class="on">AI 服务商</span></div></div>
  <div class="panel stage flow">
    <div class="end">${voice(26)}<small>你的声音</small></div><i></i>
    ${step('microsoft', 'mai-transcribe-2', '语音转文字 · OpenRouter')}<i></i>
    ${step('gemini', 'gemini-3.1-flash-lite', '文字整理 · OpenRouter')}<i></i>
    <div class="end">${caret(26)}<small>光标处</small></div>
  </div>
  <div class="pair">
    <section><div class="label">语音转文字</div><div class="panel runs">
      ${row('在哪里转写', menu('在线服务商'))}${row('说话语言', menu('自动检测'))}${row('更多选项', i('right', 's'), '无备用 · 离线时用设备端识别')}</div></section>
    <section><div class="label">文字整理</div><div class="panel runs">
      ${row('整理强度', `<span class="btn">标准${i('right', 's')}</span>`)}${row('太慢或失败时用备用', menu('deepseek-v4.1-flash'))}${row('更多选项', i('right', 's'), '自动选择托管方 · 输入 $0.25，输出 $1.50 / 百万 token')}</div></section>
    <section><div class="label">服务商</div><div class="panel runs provs">
      <div class="row">${mark(logo('openrouter'))}<div class="t">OpenRouter<small>用于语音转文字和文字整理</small></div><span class="link">${i('check', 's lead')}Key …3f9a</span>${i('right', 's')}</div>
      <div class="row">${mark(i('laptop'))}<div class="t">设备端<small>免费、离线；准确率不如云端模型</small></div>${i('right', 's')}</div>
      <div class="row">${mark(i('plus'))}<div class="t">添加服务商<small>Ollama · OpenAI · Groq · …</small></div>${i('right', 's')}</div></div></section>
    <section><div class="label">花费</div><div class="panel runs provs">
      <div class="row"><div class="t">本月<small class="num">转写 $0.23 · 整理 $0.13</small></div><span class="fig num">$0.36</span></div>
      <div class="row"><div class="t">每月花费上限<small>到了会提醒，不会停下</small></div><span class="btn num">5 <span class="sec">美元/月</span></span>${sw(true)}</div>
      <div class="row"><div class="t">价格<small>OpenRouter 的价格实时更新，其他服务商的自己填</small></div>${i('right', 's')}</div></div></section>
  </div>
</main>`, `
.sheet { flex: 1; padding: 28px 32px; }
.flow { margin-top: 20px; height: 124px; padding: 0 24px; display: flex; align-items: center; }
.flow > i { flex: 1; height: 1px; background: var(--pane); margin: 0 14px; }
.end { width: 56px; display: flex; flex-direction: column; align-items: center; gap: 10px; text-align: center; } .end small { white-space: nowrap; }
.model { width: 292px; height: 64px; border-radius: 10px; background: var(--panel); box-shadow: 0 1px 4px rgba(0,0,0,.08), 0 0 0 1px var(--hairline); display: flex; align-items: center; gap: 12px; padding: 0 14px; }
.model b { font-weight: 500; font-size: 14px; white-space: nowrap; }
.logo { width: 28px; height: 28px; border-radius: 7px; background: var(--fill); display: grid; place-items: center; flex: none; } .logo svg { width: 16px; height: 16px; }
.pair { display: grid; grid-template-columns: 1fr 1fr; column-gap: 24px; row-gap: 24px; margin-top: 24px; }
.pair .label { margin-bottom: 8px; } .pair .row { min-height: 48px; } .provs .row { min-height: 54px; }
.fig { font-size: 20px; font-weight: 600; }
.row > svg.i.s { color: var(--secondary); margin-right: -2px; }
`)

  // ---- Words, and You
  const word = (t, line, star) => `<div class="row word"><svg class="i star ${star ? 'on' : ''}" viewBox="0 0 24 24">${require('./icons.json').star}</svg><div class="t cut">${t}</div><small>${line}</small></div>`
  const field = (t, cls = '') => `<div class="field ${cls}">${t}</div>`
  const w = t => `<mark>${t}</mark>`
  pages['05-words'] = page('words', `<main class="sheet words">
  <div class="head"><h1>词汇</h1></div>
  <div class="panel stage io short">
    <div>${cap(voice(), '听到', true)}<div class="said">把克劳德写的草稿放进 type list，发给欧阳晓晴</div></div>
    <div>${cap(caret(), '写成')}<div class="got">把 ${w('Claude')} 写的草稿放进 ${w('Typeless')}，发给${w('欧阳小晴')}。</div></div>
  </div>
  <div class="halves">
    <section>
      <div class="label"><span class="grow">词汇表</span><span class="link">导入${i('down', 's')}</span><span style="width:16px"></span><span class="link">导出${i('down', 's')}</span></div>
      <div class="panel runs">
        <div class="find">${field(i('plus', 's') + '添加或查找词…', 'add')}<div class="seg"><span class="on">全部 61</span><span>学到的 15</span><span>替换 2</span></div></div>
        ${word('Kubernetes', '总要写对', 1)}${word('欧阳小晴', '12 月 23 日学到 · 听成 欧阳晓晴', 1)}${word('Claude', '替换 克劳德')}${word('Typeless', '替换 type list')}${word('SwiftUI', '')}${word('OpenRouter', '')}${word('小红书', '12 月 21 日学到 · 听成 小红叔')}
        <div class="row learn"><div>从我的修改中学习</div>${sw(true)}<span class="grow"></span><div>参考光标附近的文字</div>${sw(false)}</div>
      </div>
      <div class="label next"><span class="grow">快捷短语</span><span class="link">${i('plus', 's lead')}添加快捷短语</span></div>
      <div class="panel runs">
        <div class="row snip"><span class="chip">我的邮箱</span><div class="t cut sec">name@example.com</div></div>
        <div class="row snip"><span class="chip">会议开头</span><div class="t cut sec">今天是 <code>{date}</code>，我们先过一遍上周的待办。</div></div>
      </div>
    </section>
    <section>
      <div class="label">你</div>
      <div class="panel you">
        <div class="row"><div class="t">关于我</div></div>
        <div class="f"><span>名字</span>${field('小林')}</div>
        <div class="f"><span>工作</span>${field('产品设计')}</div>
        <div class="f"><span>落款</span>${field('祝好<br>小林')}</div>
        <small>你的模式和「提问」会用到这些，整理不会。</small>
        <hr>
        <div class="row"><div class="t">学习我的写作风格</div>${sw(true)}</div>
        <div class="note">中文里的英文词前后留空格。<br>聊天的句尾不加句号，少用感叹号。</div>
        <small class="acts"><span class="grow">12 月 20 日学到</span><span>立即学习</span><span>清除</span></small>
        <hr>
        <div class="row"><div class="t">整理偏好</div></div>
        <div class="note">英文术语保持小写。</div>
        <div class="adds"><span class="chip">${i('plus', 's')}不要使用列表</span><span class="chip">${i('plus', 's')}保留我的口语语气</span></div>
      </div>
    </section>
  </div>
</main>`, `
.sheet { flex: 1; min-width: 0; padding: 28px 32px 0; }
.io.short { margin-top: 20px; grid-template-columns: 330px 1fr; padding-bottom: 18px; }
mark { background: none; color: inherit; text-decoration: underline 2px color-mix(in srgb, var(--caret) 55%, transparent); text-underline-offset: 6px; text-decoration-skip-ink: none; }
.halves { display: grid; grid-template-columns: 1fr 332px; column-gap: 24px; margin-top: 20px; }
.halves .label { margin-bottom: 8px; } .next { margin-top: 18px; }
.find { display: flex; gap: 12px; align-items: center; padding: 10px 0 8px; } .find .seg { height: 28px; padding: 2px; background: var(--fill); font-size: 12px; } .find .seg span { padding: 0 10px; line-height: 24px; }
.field { background: var(--fill); border-radius: 7px; padding: 4px 12px; line-height: 20px; flex: 1; font-size: 13px; }
.field.add { display: flex; align-items: center; gap: 8px; color: var(--secondary); height: 28px; padding: 0 10px; }
.word { min-height: 36px; border-top: 1px solid var(--hairline); gap: 10px; }
.star { width: 14px; height: 14px; color: var(--secondary); opacity: .55; } .star.on { color: var(--primary); fill: var(--primary); opacity: 1; }
.learn { gap: 10px; } .snip { min-height: 40px; } .snip .t { font-size: 13px; }
code { font: 12px/16px "SF Mono", ui-monospace, monospace; background: var(--fill); border-radius: 4px; padding: 1px 4px; }
.halves > section { display: flex; flex-direction: column; } .halves > section > .panel:last-child { flex: 1; }
.you { padding: 4px 20px 12px; }
.f { display: flex; align-items: flex-start; gap: 12px; margin-bottom: 8px; } .f > span { width: 40px; line-height: 28px; }
hr { border: 0; border-top: 1px solid var(--hairline); margin: 12px 0 2px; }
.you .row { min-height: 40px; font-weight: 600; } .note { font-size: 14px; line-height: 23px; background: var(--fill); border-radius: 7px; padding: 6px 12px; font-size: 13px; }
.acts { display: flex; gap: 14px; margin-top: 8px; } .adds { display: flex; gap: 8px; margin-top: 10px; }
.fig { font-size: 20px; }
`)
}
