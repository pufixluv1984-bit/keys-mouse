// Keys & Mouse: shared widget renderer and connection, used by overlay.html and settings.html.
// Performance: nothing runs while idle. Styles change only when a key changes state,
// and the mouse-trail canvas animates only while the trail is still visible.
(function () {
  'use strict';

  var DEFAULTS = {
    preset: 'compact', lang: '', k5: false, frow: true, side: false, combo: true,
    pad_dim: 35, trail: 45, dist: true, dpi: 800,
    c_on: '#0a84ff', c_key: '#2c2c2e', c_txt: '#f2f2f7', a_key: 85, glow: true,
    scale: 100, depth: 3, rad: 8,
    remap: {}               // slot (default label) -> scan code of the key shown there instead
  };
  var GAP = 5;

  // Names of physical keys by scan code (US positions), so it works with any keyboard language.
  var NAMES = { 0x01: 'Esc', 0x0C: '-', 0x0D: '=', 0x0E: 'Bksp', 0x0F: 'Tab', 0x1A: '[', 0x1B: ']', 0x1C: 'Enter', 0x1D: 'Ctrl',
    0x27: ';', 0x28: "'", 0x29: '~', 0x2A: 'Shift', 0x2B: '\\', 0x33: ',', 0x34: '.', 0x35: '/', 0x36: 'Shift', 0x37: 'Num*',
    0x38: 'Alt', 0x39: 'Space', 0x3A: 'Caps', 0x45: 'NumLk', 0x46: 'ScrLk', 0x4A: 'Num-', 0x4E: 'Num+', 0x53: 'Num.', 0x56: '\\',
    0x57: 'F11', 0x58: 'F12', 0xE01C: 'Enter', 0xE01D: 'Ctrl', 0xE035: 'Num/', 0xE038: 'Alt', 0xE047: 'Home', 0xE048: '↑',
    0xE049: 'PgUp', 0xE04B: '←', 0xE04D: '→', 0xE04F: 'End', 0xE050: '↓', 0xE051: 'PgDn', 0xE052: 'Ins', 0xE053: 'Del',
    0xE05B: 'Win', 0xE05C: 'Win', 0xE05D: 'Menu' };
  '1234567890'.split('').forEach(function (n, i) { NAMES[0x02 + i] = n; });
  'QWERTYUIOP'.split('').forEach(function (n, i) { NAMES[0x10 + i] = n; });
  'ASDFGHJKL'.split('').forEach(function (n, i) { NAMES[0x1E + i] = n; });
  'ZXCVBNM'.split('').forEach(function (n, i) { NAMES[0x2C + i] = n; });
  for (var f = 0; f < 10; f++) NAMES[0x3B + f] = 'F' + (f + 1);
  [[0x47, 7], [0x48, 8], [0x49, 9], [0x4B, 4], [0x4C, 5], [0x4D, 6], [0x4F, 1], [0x50, 2], [0x51, 3], [0x52, 0]]
    .forEach(function (p) { NAMES[p[0]] = 'Num' + p[1]; });

  // Which physical keys light up each slot by default.
  var SLOT_SC = {};
  [0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x0F, 0x10, 0x11, 0x12, 0x13, 0x14,
   0x1E, 0x1F, 0x20, 0x21, 0x22, 0x39].forEach(function (sc) { SLOT_SC[NAMES[sc]] = [sc]; });
  SLOT_SC.Shift = [0x2A, 0x36]; SLOT_SC.Ctrl = [0x1D, 0xE01D]; SLOT_SC.Alt = [0x38, 0xE038];

  function keyName(sc) { return NAMES[sc] || ('#' + sc.toString(16)); }

  function rows(c) {
    if (c.preset !== 'extended') return [
      { lead: 1, keys: [['1', 1], ['2', 1], ['3', 1], ['4', 1]].concat(c.k5 ? [['5', 1]] : []) },
      { keys: [['Tab', 1.45], ['Q', 1], ['W', 1], ['E', 1], ['R', 1]] },
      { keys: [['Shift', 1.9], ['A', 1], ['S', 1], ['D', 1], ['F', 1]] },
      { keys: [['Ctrl', 1.45], ['Alt', 1.45], ['Space', 3]] }];
    var r = [];
    if (c.frow) r.push({ lead: 1, keys: ['F1', 'F2', 'F3', 'F4', 'F5', 'F6'].map(function (n) { return [n, 1]; }), after: 0.2 });
    r.push({ lead: 1, keys: '123456'.split('').map(function (n) { return [n, 1]; }) },
      { keys: [['Tab', 1.45]].concat('QWERT'.split('').map(function (n) { return [n, 1]; })) },
      { keys: [['Shift', 1.9]].concat('ASDFG'.split('').map(function (n) { return [n, 1]; })) },
      { keys: [['Ctrl', 1.45], ['Alt', 1.45], ['Space', 4]] });
    return r;
  }

  function geom(c) {
    var out = [], y = 0;
    rows(c).forEach(function (r) {
      var x = r.lead || 0;
      r.keys.forEach(function (k) { out.push({ n: k[0], x: x, y: y, w: k[1] }); x += k[1]; });
      y += 1 + (r.after || 0);
    });
    var W = 0; out.forEach(function (k) { W = Math.max(W, k.x + k.w); });
    return { keys: out, W: W, H: y };
  }

  function rgba(h, a) { var n = parseInt(h.slice(1), 16); return 'rgba(' + (n >> 16) + ',' + (n >> 8 & 255) + ',' + (n & 255) + ',' + a + ')'; }
  function lum(h) {
    var n = parseInt(h.slice(1), 16);
    function f(v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
    return 0.2126 * f(n >> 16) + 0.7152 * f(n >> 8 & 255) + 0.0722 * f(n & 255);
  }
  function onText(h) { return lum(h) > 0.45 ? '#1c1c1e' : '#ffffff'; }
  function el(css, txt, cls) {
    var d = document.createElement('div');
    if (cls) d.className = cls;
    d.style.cssText = css;
    if (txt != null) d.textContent = txt;
    return d;
  }

  var STYLE_ID = 'km-style';
  function injectStyle() {
    if (document.getElementById(STYLE_ID)) return;
    var s = document.createElement('style'); s.id = STYLE_ID;
    s.textContent =
      '.km-k{position:absolute;display:flex;align-items:center;justify-content:center;box-sizing:border-box;font-weight:500;' +
      'font-family:-apple-system,BlinkMacSystemFont,"Segoe UI Variable","Segoe UI",system-ui,sans-serif;letter-spacing:.3px;' +
      'transition:background .06s,color .06s,box-shadow .06s,transform .06s;user-select:none}' +
      '.km-combo{position:absolute;pointer-events:none;white-space:nowrap;opacity:0;z-index:5;line-height:1;' +
      'font-family:"Pixelify Sans",ui-monospace,Consolas,monospace;font-weight:700;color:#fff;' +
      'text-shadow:-2px 0 #111,2px 0 #111,0 -2px #111,0 2px #111,2px 2px #111}' +
      '@keyframes km-blink{50%{opacity:.45}}';
    document.head.appendChild(s);
  }

  // opts.fit: scale the widget to fill its window and center it (used by the OBS overlay).
  function Widget(root, opts) {
    injectStyle();
    this.root = root;
    this.fit = !!(opts && opts.fit);
    this.onKeyClick = opts && opts.onKeyClick;   // settings page: click a key to replace it
    this.picking = null;
    if (this.fit) {
      var self = this, t = 0;
      window.addEventListener('resize', function () { clearTimeout(t); t = setTimeout(function () { self.build(); }, 50); });
    }
    this.cfg = Object.assign({}, DEFAULTS);
    this.padUrl = null;
    this.keySrc = {};      // label -> set of scan codes held
    this.btn = {};         // 1..5 -> held
    this.wheelOn = false;
    this.cnt = 0; this.dir = 1;
    this.pos = null; this.pts = []; this.counts = 0;
    this.raf = 0;
    this.build();
  }

  Widget.prototype.setConfig = function (c) { this.cfg = Object.assign({}, DEFAULTS, c || {}); this.build(); };
  Widget.prototype.setPad = function (url) { this.padUrl = url; this.build(); };

  // Size of the whole widget at scale 1, in px (matches the layout in build()).
  function naturalSize(c) {
    var G = geom(c), u = 34, g = GAP;
    return { w: (G.W * (u + g) - g) + 16 + 6 * u + 16, h: (G.H * (u + g) - g) + 28 + 8 };
  }

  Widget.prototype.build = function () {
    var c = this.cfg, s = c.scale / 100;
    if (this.fit) {
      var n = naturalSize(c);
      s = Math.min(window.innerWidth / n.w, window.innerHeight / n.h) * 0.999;
    }
    var sf = this.fit ? 11 * s : Math.max(9, 11 * s);
    var u = 34 * s, g = GAP * s, r = c.rad * s, fs = Math.max(this.fit ? 1 : 10, 12 * s), G = geom(c);
    var kbH = G.H * (u + g) - g, self = this;
    this.root.innerHTML = '';
    this.s = s;
    if (this.fit) this.root.style.cssText = 'position:fixed;inset:0;display:flex;align-items:center;justify-content:center';
    var ov = el('display:inline-flex;box-sizing:border-box;gap:' + (16 * s) + 'px;align-items:flex-start;padding:' + (28 * s) + 'px ' + (8 * s) + 'px ' + (8 * s) + 'px', null);
    var kb = el('position:relative;flex:none;width:' + (G.W * (u + g) - g) + 'px;height:' + kbH + 'px', null);
    this.keys = {}; this.scSlots = {}; this.keySrc = {};
    var remap = c.remap || {};
    G.keys.forEach(function (k) {
      var has = remap[k.n] != null, label = has ? keyName(remap[k.n]) : k.n;
      var kf = label.length > 2 && k.w < 1.3 ? fs * (label.length > 4 ? 0.62 : 0.78) : fs;
      var d = el('left:' + (k.x * (u + g)) + 'px;top:' + (k.y * (u + g)) + 'px;width:' + (k.w * (u + g) - g) + 'px;height:' + u + 'px;border-radius:' + r + 'px;font-size:' + kf + 'px', label, 'km-k');
      if (self.onKeyClick) {
        d.style.cursor = 'pointer'; d.title = self.keyTitle || '';
        d.onclick = function () { self.onKeyClick(k.n, label); };
      }
      kb.appendChild(d); self.keys[k.n] = d;
      (has ? [remap[k.n]] : SLOT_SC[k.n] || []).forEach(function (sc) { (self.scSlots[sc] = self.scSlots[sc] || []).push(k.n); });
    });
    var mr = el('display:flex;flex-direction:column;gap:' + g + 'px;width:' + (6 * u) + 'px;height:' + kbH + 'px', null);
    var mb = el('position:relative;display:flex;gap:' + g + 'px;height:' + (u * 0.72) + 'px;flex:none', null);
    this.mouse = {};
    [['M1', 1], ['WH', 3], ['M2', 2]].forEach(function (p) {
      var d = el('position:relative;flex:1;border-radius:' + r + 'px;font-size:' + fs + 'px', p[0] === 'WH' ? null : p[0], 'km-k');
      if (p[0] === 'WH') { self.arrow = document.createElement('span'); self.arrow.style.fontSize = sf + 'px'; self.arrow.textContent = '•'; d.appendChild(self.arrow); }
      mb.appendChild(d); self.mouse[p[1]] = d;
    });
    this.wh = this.mouse[3];
    this.comboEl = el('', null, 'km-combo'); mb.appendChild(this.comboEl);

    var pad = el('position:relative;flex:1;border-radius:' + r + 'px;overflow:hidden;background:' + rgba(c.c_key, c.a_key / 100) + ';box-shadow:' + this.shadow(false), null);
    if (this.padUrl) {
      var im = document.createElement('img'); im.src = this.padUrl; im.alt = '';
      im.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;object-fit:cover';
      pad.appendChild(im);
      pad.appendChild(el('position:absolute;inset:0;background:rgba(0,0,0,' + (c.pad_dim / 100) + ')', null));
    }
    this.canvas = document.createElement('canvas');
    this.canvas.style.cssText = 'position:absolute;inset:0;width:100%;height:100%';
    pad.appendChild(this.canvas);
    this.distEl = null;
    if (c.dist) {
      this.distEl = el('position:absolute;right:' + (7 * s) + 'px;bottom:' + (5 * s) + 'px;font-size:' + sf + 'px;color:' + c.c_on + ';font-variant-numeric:tabular-nums;font-family:system-ui,sans-serif;text-shadow:0 1px 2px rgba(0,0,0,.6)', null);
      pad.appendChild(this.distEl);
    }
    this.padEl = pad;
    mr.appendChild(mb); mr.appendChild(pad);
    if (c.side) {
      var sb = el('display:flex;gap:' + g + 'px;height:' + (u * 0.72) + 'px;flex:none', null);
      [['M4', 4], ['M5', 5]].forEach(function (p) {
        var d = el('position:relative;flex:1;border-radius:' + r + 'px;font-size:' + fs + 'px', p[0], 'km-k');
        sb.appendChild(d); self.mouse[p[1]] = d;
      });
      mr.appendChild(sb);
    }
    ov.appendChild(kb); ov.appendChild(mr); this.root.appendChild(ov);

    // canvas resolution follows its box (once per build, not per frame)
    var dpr = window.devicePixelRatio || 1;
    this.cw = Math.max(1, Math.round(6 * u * dpr));
    this.ch = Math.max(1, Math.round((kbH - u * 0.72 * (c.side ? 2 : 1) - g * (c.side ? 2 : 1)) * dpr));
    this.canvas.width = this.cw; this.canvas.height = this.ch;
    this.ctx = this.canvas.getContext('2d');
    this.pos = null; this.pts = [];
    this.paintAll(); this.drawTrail(); this.updateDist();
    if (this.picking || this.editing) this.setPicking(this.picking);
  };

  Widget.prototype.shadow = function (a) {
    var c = this.cfg, d = c.depth;
    var p = ['inset 0 1px 0 ' + (a ? 'rgba(255,255,255,.35)' : 'rgba(255,255,255,.10)'), 'inset 0 0 0 1px ' + (a ? 'rgba(255,255,255,.12)' : 'rgba(255,255,255,.05)')];
    if (d && !a) p.push('inset 0 -' + d + 'px 0 rgba(0,0,0,.38)', '0 ' + Math.ceil(d / 2) + 'px ' + (d + 1) + 'px rgba(0,0,0,.25)');
    if (d && a) p.push('inset 0 -1px 0 rgba(0,0,0,.25)');
    if (a && c.glow) p.push('0 0 16px ' + rgba(c.c_on, 0.5));
    return p.join(',');
  };

  Widget.prototype.style = function (d, a) {
    var c = this.cfg;
    d.style.background = a ? c.c_on : rgba(c.c_key, c.a_key / 100);
    d.style.color = a ? onText(c.c_on) : c.c_txt;
    d.style.boxShadow = this.shadow(a);
    d.style.transform = a && c.depth ? 'translateY(' + Math.min(2, c.depth / 2) + 'px)' : 'none';
  };

  Widget.prototype.paintAll = function () {
    for (var n in this.keys) this.style(this.keys[n], !!(this.keySrc[n] && this.keySrc[n].size));
    for (var b in this.mouse) this.style(this.mouse[b], !!this.btn[b] || (b == 3 && this.wheelOn));
  };

  // ---- input
  Widget.prototype.key = function (sc, down) {
    var slots = this.scSlots[sc], self = this; if (!slots) return;
    slots.forEach(function (n) {
      var set = self.keySrc[n] || (self.keySrc[n] = new Set());
      var was = set.size > 0;
      if (down) set.add(sc); else set.delete(sc);
      if ((set.size > 0) !== was && self.keys[n]) self.style(self.keys[n], set.size > 0);
    });
  };

  // Settings page: mark the key that waits for a new key press.
  // editing: every key gets a dashed outline, so it is clear they can be clicked.
  Widget.prototype.setPicking = function (slot, editing) {
    this.picking = slot;
    if (editing !== undefined) this.editing = editing;
    for (var n in this.keys) {
      var d = this.keys[n], on = n === slot;
      d.style.outline = on ? '2px solid #fff' : this.editing ? '1.5px dashed rgba(255,255,255,.6)' : '';
      d.style.outlineOffset = on || this.editing ? '2px' : '';
      d.style.animation = on ? 'km-blink 1s ease-in-out infinite' : '';
    }
  };

  Widget.prototype.button = function (b, down) {
    this.btn[b] = !!down;
    if (this.mouse[b]) this.style(this.mouse[b], !!down || (b === 3 && this.wheelOn));
  };

  Widget.prototype.wheel = function (d, n) {
    var self = this, c = this.cfg, s = this.s;
    n = n || 1;
    if (d !== this.dir) this.cnt = 0;
    this.dir = d; this.cnt += n;
    this.wheelOn = true; this.arrow.textContent = d > 0 ? '▲' : '▼'; this.style(this.wh, true);
    clearTimeout(this.whT);
    this.whT = setTimeout(function () { self.wheelOn = false; self.arrow.textContent = '•'; self.style(self.wh, !!self.btn[3]); }, 160);
    if (!c.combo) return;
    var cb = this.comboEl, wh = this.wh, up = d > 0, fz = 20 * s;
    cb.style.fontSize = fz + 'px'; cb.textContent = this.cnt + 'x';
    cb.style.left = (up ? wh.offsetLeft - 4 * s : wh.offsetLeft + wh.offsetWidth * 0.55) + 'px';
    cb.style.top = (up ? -fz * 0.75 : wh.offsetHeight * 0.35) + 'px';
    cb.style.transformOrigin = up ? '100% 100%' : '0 0';
    var base = 'rotate(' + (up ? -14 : 14) + 'deg)';
    if (this.anim) this.anim.cancel();
    cb.style.opacity = 1;
    this.anim = cb.animate([{ transform: base + ' scale(1.25)' }, { transform: base + ' scale(1)' }], { duration: 90, easing: 'ease-out', fill: 'forwards' });
    clearTimeout(this.hideT);
    this.hideT = setTimeout(function () {
      if (self.anim) self.anim.cancel();
      self.anim = cb.animate([{ transform: base + ' scale(1)', opacity: 1 }, { transform: base + ' scale(1.5)', opacity: 1, offset: 0.45 }, { transform: base + ' scale(1.55)', opacity: 0 }], { duration: 260, fill: 'forwards' });
      self.cnt = 0;
    }, 350);
  };

  Widget.prototype.move = function (dx, dy, total) {
    if (total != null) this.counts = total;
    if (!this.pos) this.pos = [this.cw / 2, this.ch / 2];
    // about 1.5 inches (4 cm) of mouse travel crosses the pad
    var k = this.cw / (this.cfg.dpi * 1.5);
    this.pos[0] += dx * k; this.pos[1] += dy * k;
    var m = 6 * (window.devicePixelRatio || 1) * this.s;
    this.pos[0] = Math.min(this.cw - m, Math.max(m, this.pos[0]));
    this.pos[1] = Math.min(this.ch - m, Math.max(m, this.pos[1]));
    this.updateDist();
    this.kick();
  };

  Widget.prototype.setTotal = function (total) { this.counts = total; this.updateDist(); };

  Widget.prototype.updateDist = function () {
    if (this.distEl) this.distEl.textContent = (this.counts / this.cfg.dpi * 0.0254).toFixed(2) + ' m';
  };

  Widget.prototype.kick = function () {
    if (this.raf) return;
    var self = this;
    this.raf = requestAnimationFrame(function step() {
      self.raf = 0;
      var cx = self.cw / 2, cy = self.ch / 2, p = self.pos;
      // drift back to center so the line never gets stuck on an edge
      p[0] += (cx - p[0]) * 0.035; p[1] += (cy - p[1]) * 0.035;
      self.pts.push([p[0], p[1]]);
      while (self.pts.length > self.cfg.trail) self.pts.shift();
      self.drawTrail();
      var last = self.pts[0], moving = Math.abs(p[0] - cx) + Math.abs(p[1] - cy) > 0.5;
      var still = self.pts.every(function (q) { return Math.abs(q[0] - p[0]) + Math.abs(q[1] - p[1]) < 0.5; });
      if (moving || !still) self.raf = requestAnimationFrame(step); // stop when everything has settled
    });
  };

  Widget.prototype.drawTrail = function () {
    var ctx = this.ctx, c = this.cfg, pts = this.pts, dpr = (window.devicePixelRatio || 1) * this.s;
    ctx.clearRect(0, 0, this.cw, this.ch);
    var p = this.pos || [this.cw / 2, this.ch / 2];
    ctx.lineCap = 'round';
    for (var i = 1; i < pts.length; i++) {
      var a = i / pts.length;
      ctx.strokeStyle = rgba(c.c_on, a); ctx.lineWidth = (1 + a * 4) * dpr;
      ctx.beginPath(); ctx.moveTo(pts[i - 1][0], pts[i - 1][1]); ctx.lineTo(pts[i][0], pts[i][1]); ctx.stroke();
    }
    ctx.fillStyle = c.c_on; ctx.beginPath(); ctx.arc(p[0], p[1], 5 * dpr, 0, 7); ctx.fill();
  };

  // Feed a helper message into a widget.
  Widget.prototype.handle = function (m) {
    if (m.t === 'k') this.key(m.sc, m.d === 1);
    else if (m.t === 'b') this.button(m.b, m.d === 1);
    else if (m.t === 'w') this.wheel(m.d, m.n);
    else if (m.t === 'm') this.move(m.x, m.y, m.c);
    else if (m.t === 'hello') this.setTotal(m.c);
  };

  // ---- connection to the helper, reconnects forever, cheap while waiting
  function connect(onMessage, onState) {
    var delay = 500, boot = 0;
    function open() {
      var ws;
      try { ws = new WebSocket('ws://' + location.host + '/ws'); } catch (e) { retry(); return; }
      ws.onopen = function () { delay = 500; if (onState) onState(true); };
      ws.onmessage = function (e) {
        var m; try { m = JSON.parse(e.data); } catch (x) { return; }
        // the helper was restarted (maybe updated): load the fresh page once
        if (m.t === 'hello' && m.b) { if (boot && boot !== m.b) { location.reload(); return; } boot = m.b; }
        onMessage(m);
      };
      ws.onclose = function () { if (onState) onState(false); retry(); };
    }
    function retry() { setTimeout(open, delay); delay = Math.min(delay * 2, 5000); }
    open();
  }

  function loadConfig() {
    return fetch('/config', { cache: 'no-store' }).then(function (r) { return r.json(); }).catch(function () { return {}; });
  }

  window.KM = { Widget: Widget, connect: connect, loadConfig: loadConfig, DEFAULTS: DEFAULTS, onText: onText, SLOT_SC: SLOT_SC, keyName: keyName };
})();
