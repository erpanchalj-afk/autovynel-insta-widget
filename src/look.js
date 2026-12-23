// Runs inside Instagram's own notifications page. Changes only how it looks and switches clicks off; it sends nothing to the widget or anywhere else.
(() => {
  const on = () => location.hostname === 'www.instagram.com' && location.pathname.startsWith('/notifications');
  const D = '[role=dialog]', inD = (e) => !!(e && e.closest && e.closest(D)), hasD = (e) => e.matches(D) || !!e.querySelector(D);
  // Look only: a click does nothing. Scrolling and Instagram's own questions (dialogs) still work.
  const stop = (e) => { if (!on() || inD(e.target)) return; e.stopImmediatePropagation(); e.preventDefault(); };
  for (const k of ['click', 'auxclick', 'dblclick', 'contextmenu', 'mousedown', 'mouseup', 'pointerdown', 'pointerup', 'mouseover', 'pointerover', 'mouseenter', 'pointerenter', 'dragstart']) addEventListener(k, stop, true);
  addEventListener('scroll', (e) => { const s = e.target === document ? document.scrollingElement : e.target; if (s) document.documentElement.classList.toggle('aw-moved', s.scrollTop > 8); }, true);     // the widget does not swap the page while he reads further down
  addEventListener('keydown', (e) => { if (e.key === 'Enter' || e.key === ' ') stop(e); }, true);
  const css = `html.aw{background:#F4F6F4!important;color-scheme:light}
html.aw body{background:transparent!important}
html.aw :is(div,section,main,article,ul,li,header):not([role=button],[role=dialog],[role=dialog] *){background-color:transparent!important}
html.aw :not([role=dialog] *){font-family:"Segoe UI",sans-serif!important;cursor:default!important}
html.aw *{outline:none!important}
html.aw .aw-hide{display:none!important}
html.aw:not(.aw-ok) body{opacity:0!important}
html.aw:not(.aw-ok)::before{content:"Opening…";position:fixed;left:16px;top:12px;font:600 14px "Segoe UI";color:#17211B}
html.aw ::-webkit-scrollbar{width:9px}html.aw ::-webkit-scrollbar-track{background:transparent}html.aw ::-webkit-scrollbar-thumb{background:#C3CAC4;border-radius:5px}`;
  let since = 0, hidden = new Set(), timer = 0, sheet;
  const up = (a, b) => { while (a && !a.contains(b)) a = a.parentElement; return a; };
  function sweep() {
    timer = 0; const root = document.documentElement, body = document.body; if (!root) return;
    if (!sheet) { sheet = document.createElement('style'); sheet.textContent = css; }
    if (!sheet.isConnected) root.append(sheet);
    if (!on()) { if (root.classList.contains('aw')) { root.classList.remove('aw', 'aw-ok'); hidden.forEach((e) => e.classList.remove('aw-hide')); hidden = new Set(); } since = 0; return; }
    root.classList.add('aw'); since = since || Date.now(); if (!body) return;
    const want = new Set();
    // bars and buttons that float over the list
    for (const e of body.querySelectorAll('*')) { const p = getComputedStyle(e).position; if ((p === 'fixed' || p === 'sticky') && !inD(e) && !hasD(e) && e.querySelectorAll('img').length <= 3) want.add(e); }
    const free = (e) => { for (let n = e; n && n !== body; n = n.parentElement) if (want.has(n)) return false; return !inD(e) && !e.closest('nav,header'); };
    const imgs = [...body.querySelectorAll('img')].filter(free), list = imgs.length > 1 ? imgs.reduce((a, b) => up(a, b)) : null;
    // the page's own title above the list and menus below it; plain headings such as Today stay
    if (list) for (let n = list; n && n !== body; n = n.parentElement) {
      let after = false;
      for (const s of n.parentElement.children) { if (s === n) { after = true; continue; } if (hasD(s) || /^(SCRIPT|STYLE|LINK)$/.test(s.tagName)) continue; if (after ? s.querySelectorAll('a[href]').length > 1 : s.querySelector('svg,a,button,[role=button]')) want.add(s); }
    }
    // Follow Back, hearts and other small buttons
    for (const b of (list || body).querySelectorAll('button,[role=button]')) if (!inD(b) && !b.querySelector('img,a') && !b.closest('a') && b.textContent.trim().length <= 20) want.add(b);
    hidden.forEach((e) => { if (!want.has(e)) e.classList.remove('aw-hide'); }); want.forEach((e) => e.classList.add('aw-hide')); hidden = want;
    if (list || body.querySelector(D) || (Date.now() - since > 5000 && body.innerText.trim())) root.classList.add('aw-ok');
  }
  const soon = () => { if (!timer) timer = setTimeout(sweep, 80); };
  new MutationObserver(soon).observe(document, { childList: true, subtree: true }); setInterval(soon, 700); sweep();
})();
