/* PAUL — chargement des modules de langue JSON (interface + aide) et sélecteur de drapeau.
   Les commandes NetBioDyn et le langage NISMA restent en anglais. */
(function () {
  'use strict';
  var STORAGE_KEY = 'paulLanguage';
  var LANGS = [];
  var current = null;
  var SETTINGS_KEY = 'paulLanguageSettings';
  var moduleData = null;
  var displayModule = null;
  var dict = null;
  var termDict = {};
  var commandDict = {};
  var settings = { core: true, terminology: false, commands: false, alphabet: 'latin' };
  var phraseCache = null;

  function readSettings() {
    var s = { core: true, terminology: false, commands: false, alphabet: 'latin' };
    try {
      var raw = localStorage.getItem(SETTINGS_KEY);
      if (raw) {
        var p = JSON.parse(raw);
        if (p && typeof p === 'object') {
          s.core = p.core !== false;
          s.terminology = p.terminology === true;
          s.commands = p.commands === true;
          s.alphabet = p.alphabet === 'locale' ? 'locale' : 'latin';
        }
      }
    } catch (e) {}
    return s;
  }
  function lookup(key) {
    if (settings.terminology && Object.prototype.hasOwnProperty.call(termDict, key)) return termDict[key];
    if (Object.prototype.hasOwnProperty.call(dict || {}, key)) return dict[key];
    return undefined;
  }
  var readyResolve;
  var readyPromise = new Promise(function (resolve) { readyResolve = resolve; });
  window.PAUL_I18N = {
    lang: 'fr-FR', t: function (s) { return s; }, languages: [], module: null,
    helpTopics: function () { return null; }, tutorials: function () { return null; }, ready: readyPromise
  };

  function pickLanguage(langs) {
    var saved = null;
    try { saved = localStorage.getItem(STORAGE_KEY); } catch (e) {}
    var wanted = [saved, (navigator.language || '')].filter(Boolean);
    for (var i = 0; i < wanted.length; i++) {
      var code = String(wanted[i]).toLowerCase();
      for (var j = 0; j < langs.length; j++) {
        var lc = langs[j].code.toLowerCase();
        if (lc === code || lc.split('-')[0] === code.split('-')[0]) return langs[j];
      }
    }
    return langs[0];
  }
  function loadJson(url) {
    return fetch(url, { cache: 'no-store' }).then(function (r) {
      if (!r.ok) throw new Error('HTTP ' + r.status);
      return r.json();
    });
  }
  function escapeRegExp(s) { return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'); }
  function phraseRegex() {
    if (phraseCache !== null) return phraseCache;
    if (!dict) { phraseCache = false; return false; }
    var merged = {};
    var k;
    for (k in dict) merged[k] = true;
    if (settings.terminology) for (k in termDict) merged[k] = true;
    var keys = Object.keys(merged).filter(function (key) { return key.length >= 4 && /[A-Za-zÀ-ÿ]/.test(key); });
    keys.sort(function (a, b) { return b.length - a.length; });
    if (!keys.length) { phraseCache = false; return false; }
    phraseCache = new RegExp(keys.map(escapeRegExp).join('|'), 'g');
    return phraseCache;
  }
  function translateValue(value) {
    if (!dict || typeof value !== 'string' || !value) return value;
    var m = value.match(/^(\s*)([\s\S]*?)(\s*)$/);
    var lead = m[1], core = m[2], trail = m[3];
    if (!core) return value;
    var exact = lookup(core);
    if (exact !== undefined) return lead + exact + trail;
    var re = phraseRegex();
    if (!re) return value;
    var out = core.replace(re, function (key) { var v = lookup(key); return v !== undefined ? v : key; });
    return lead + out + trail;
  }
  var SKIP = { SCRIPT: 1, STYLE: 1, CODE: 1, PRE: 1, KBD: 1, TEXTAREA: 1, NOSCRIPT: 1 };
  var NO_I18N_IDS = { 'help-body': 1, 'tutorial-content': 1 };
  function skipped(node) {
    var el = node && node.nodeType === 1 ? node : (node && node.parentElement);
    for (var e = el; e; e = e.parentElement) {
      if (SKIP[e.tagName]) return true;
      if (e.id && NO_I18N_IDS[e.id]) return true;
      if (e.hasAttribute && e.hasAttribute('data-no-i18n')) return true;
    }
    return false;
  }
  var textSources = new WeakMap();
  var attrSources = new WeakMap();
  var applying = false;
  function applyText(node) {
    if (!node || node.nodeType !== 3 || skipped(node)) return;
    var cur = node.nodeValue;
    var src = textSources.get(node);
    if (src === undefined || cur !== translateValue(src)) { src = cur; textSources.set(node, src); }
    var out = translateValue(src);
    if (out !== cur) { applying = true; node.nodeValue = out; applying = false; }
  }
  function applyAttr(el, name) {
    if (!el || el.nodeType !== 1 || skipped(el)) return;
    if (!el.hasAttribute(name)) return;
    var cur = el.getAttribute(name);
    var bag = attrSources.get(el) || {};
    attrSources.set(el, bag);
    var src = bag[name];
    if (src === undefined || cur !== translateValue(src)) { src = cur; bag[name] = src; }
    var out = translateValue(src);
    if (out !== cur) { applying = true; el.setAttribute(name, out); applying = false; }
  }
  var ATTRS = ['title', 'placeholder', 'aria-label', 'alt'];
  function walk(root) {
    if (!root) return;
    if (root.nodeType === 3) { applyText(root); return; }
    if (root.nodeType !== 1 && root.nodeType !== 9) return;
    if (root.nodeType === 1) { for (var a = 0; a < ATTRS.length; a++) applyAttr(root, ATTRS[a]); }
    var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT, null);
    var n = walker.nextNode();
    while (n) {
      if (n.nodeType === 3) applyText(n);
      else if (n.nodeType === 1) { for (var k = 0; k < ATTRS.length; k++) applyAttr(n, ATTRS[k]); }
      n = walker.nextNode();
    }
  }
  function populateSelector() {
    var sel = document.getElementById('paul-language');
    if (!sel) return;
    sel.setAttribute('data-no-i18n', '');
    sel.innerHTML = '';
    for (var i = 0; i < LANGS.length; i++) {
      var opt = document.createElement('option');
      opt.value = LANGS[i].code;
      opt.textContent = LANGS[i].flag + ' ' + LANGS[i].label;
      sel.appendChild(opt);
    }
    sel.value = current.code;
    sel.title = translateValue('Langue');
    sel.setAttribute('aria-label', sel.title);
    sel.onchange = function () {
      try { localStorage.setItem(STORAGE_KEY, sel.value); } catch (e) {}
      location.reload();
    };
    var tpl = document.getElementById('language-template');
    if (tpl) {
      tpl.setAttribute('href', 'langues/_template.json');
      tpl.setAttribute('download', 'paul-language-template.json');
      tpl.title = translateValue('Télécharger le modèle de langue');
      tpl.setAttribute('aria-label', tpl.title);
    }
  }
  function applyInputDirection(root) {
    if (!current || current.direction !== 'rtl') return;
    var scope = root && root.querySelectorAll ? root : document;
    var fields = scope.querySelectorAll("input:not([type=checkbox]):not([type=radio]):not([type=button]):not([type=submit]):not([type=reset]), textarea");
    for (var i = 0; i < fields.length; i++) fields[i].setAttribute('dir', 'auto');
  }
  function install() {
    populateSelector();
    // L'interface reste en LTR : seule la direction du texte arabe change (CSS + dir=auto
    // sur les champs de saisie). Ne jamais poser dir="rtl" sur <html>.
    document.documentElement.setAttribute('lang', current.code);
    document.documentElement.setAttribute('dir', 'ltr');
    if (dict) {
      if (document.title) document.title = translateValue(document.title);
      walk(document.body);
      applyInputDirection(document);
      var obs = new MutationObserver(function (muts) {
        if (applying) return;
        applying = true;
        try {
          for (var i = 0; i < muts.length; i++) {
            var mu = muts[i];
            if (mu.type === 'characterData') applyText(mu.target);
            else if (mu.type === 'attributes') applyAttr(mu.target, mu.attributeName);
            else {
              for (var j = 0; j < mu.addedNodes.length; j++) {
                walk(mu.addedNodes[j]);
                applyInputDirection(mu.addedNodes[j]);
              }
            }
          }
        } finally { applying = false; }
      });
      obs.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATTRS });
    }
    document.documentElement.setAttribute('data-paul-lang', current.code);
    window.PAUL_I18N = {
      lang: current.code,
      t: translateValue,
      languages: LANGS,
      module: moduleData,
      displayModule: displayModule,
      settings: settings,
      commands: commandDict,
      commandValue: function (key) {
        return commandDict && Object.prototype.hasOwnProperty.call(commandDict, key) ? commandDict[key] : key;
      },
      helpTopics: function () {
        return displayModule && displayModule.help && displayModule.help.topics ? displayModule.help.topics : null;
      },
      tutorials: function () {
        return displayModule && displayModule.tutorials ? displayModule.tutorials : null;
      },
      ready: readyPromise
    };
    readyResolve(window.PAUL_I18N);
  }
  function boot() {
    settings = readSettings();
    return loadJson('langues/index.json').then(function (index) {
      LANGS = (index && index.languages) || [];
      current = pickLanguage(LANGS);
      return loadJson('langues/' + current.code + '.json');
    }).then(function (mod) {
      moduleData = mod || {};
      if (settings.core || current.code === 'fr-FR') return moduleData;
      return loadJson('langues/fr-FR.json').then(function (fr) { return fr || moduleData; })
        .catch(function () { return moduleData; });
    }).then(function (display) {
      displayModule = display || moduleData || {};
      dict = displayModule.interface || {};
      termDict = settings.terminology ? (moduleData.terminology || {}) : {};
      commandDict = settings.commands ? (moduleData.commands || {}) : {};
      phraseCache = null;
      install();
    }).catch(function () {
      loadJson('langues/fr-FR.json').then(function (mod) {
        moduleData = mod || {};
        displayModule = moduleData;
        current = LANGS[0] || {code:'fr-FR', label:'Français', flag:'🇫🇷', direction:'ltr'};
        dict = moduleData.interface || {};
        termDict = {};
        commandDict = {};
        phraseCache = null;
        install();
      }).catch(function () {
        window.PAUL_I18N = { lang: 'fr-FR', t: function (s) { return s; }, languages: [], module: null, helpTopics: function () { return null; }, tutorials: function () { return null; }, ready: Promise.resolve(null) };
        readyResolve(window.PAUL_I18N);
      });
    });
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})();
