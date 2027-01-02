/* PAUL — atelier (éditeur du langage NISMA). Aucune dépendance : le surlignage est lexical, la compilation
   est faite par NISMA Core derrière api/compile. */

(function () {
  'use strict';

  var KEYWORDS = {
    // sections
    declare: 1, variables: 1, measures: 1, geometries: 1, exports: 1, modifiers: 1, model: 1, process: 1, systems: 1, solvers: 1, start: 1,
    // déclarations
    grid: 1, update: 1, seed: 1, agent: 1, abstract: 1, tag: 1, property: 1, field: 1,
    variable: 1, uint: 1, int: 1, bool: 1, double: 1, positiveDouble: 1, vector2: 1, vector3: 1,
    matrix2: 1, matrix3: 1, get: 1,
    produces: 1, absorbs: 1, lets: 1, with: 1, without: 1, description: 1,
    mob: 1, life: 1, diff: 1, dirs: 1, opacity: 1, walls: 1, icon: 1, size: 1, desc: 1,
    parallel: 1, sequential: 1,
    // mesures, géométries, exports
    shape: 1, point: 1, line: 1, rect: 1, circle: 1, stencil: 1, mode: 1, add: 1, sub: 1,
    outline: 1, cadence: 1, disabled: 1, count: 1, density: 1, sum: 1, mean: 1, min: 1,
    max: 1, area: 1, target: 1, open: 1, blocked: 1, closed: 1, neumann: 1,
    transparent: 1, dirichlet: 1, all: 1, predicate: 1, file: 1, separator: 1,
    decimal: 1, column: 1, total: 1, agent_count: 1, position_x: 1, position_y: 1,
    agent_position_x: 1, agent_position_y: 1, agent_property: 1, measure: 1,
    formula: 1, number: 1, boolean: 1, string: 1, tab: 1, comma: 1, semicolon: 1,
    pipe: 1, slash: 1, dot: 1, id: 1,
    // comportements
    spawns: 1, dies: 1, reacts: 1, into: 1, neighbour: 1, when: 1,
    and: 1, or: 1, not: 1, finds: 1, only: 1, nothing: 1, any: 1,
    in: 1, near: 1, age: 1, step: 1, at: 1, is: 1, p: 1,
    // modificateurs et actions
    every: 1, steps: 1, everywhere: 1, set: 1, pause: 1, capture: 1,
    stop: 1, activate: 1, deactivate: 1, square: 1, random: 1,
    // processus
    becomes: 1, stays: 1, moves: 1, after: 1,
    // systèmes d'équations
    system: 1, ode: 1, edp: 1, field: 1, formula: 1, champ: 1, kernel: 1, euler: 1, dt: 1, substeps: 1, on: 1, initial: 1,
    radius: 1, core: 1, rank: 1, beta: 1, growth: 1, mu: 1, sigma: 1,
    inner: 1, outer: 1, birth: 1, survival: 1, alpha: 1, preset: 1
  };

  var TOKEN = new RegExp(
    '(\\/\\/[^\\n]*)' +                       // 1 commentaire
    '|("(?:[^"\\\\]|\\\\.)*")' +              // 2 chaîne
    '|(^\\s*#{1,2}[^\\n]*)' +                 // 3 titre de section ou de bloc
    '|(^\\s*[-*]\\s)' +                       // 4 puce
    '|(\\b\\d+(?:\\.\\d+)?\\b)' +             // 5 nombre
    '|([\\p{L}_][\\p{L}\\p{N}_]*)' + // 6 mot (toute écriture Unicode)
    '|(->|&&|\\|\\||>=|<=|==|!=|\\u2208|[><=!%])' +      // 7 opérateur
    '|([()\\[\\],;:.])',                      // 8 ponctuation
    'gu'
  );

  var source = document.getElementById('source');
  var highlight = document.getElementById('highlight');
  var gutter = document.getElementById('gutter');
  var statusEl = document.getElementById('status');
  var compileBtn = document.getElementById('compile');
  var downloadBtn = document.getElementById('download');
  var loadBtn = document.getElementById('load');
  var fileInput = document.getElementById('file');
  var examplesEl = document.getElementById('examples');
  var jsonEl = document.getElementById('json');
  var summaryEl = document.getElementById('log-summary');
  var problemsEl = document.getElementById('problems');
  var problemCount = document.getElementById('problemCount');
  var sendBtn = document.getElementById('send');
  var sessionBanner = document.getElementById('session-banner');

  var errorLine = 0;
  var lastErrorMessage = '';
  var lastNbd2 = null;
  var lastName = 'modele.nbd2';
  var busy = false;
  var linked = null;          // { nfOrigin, nfUrl, session, sourceText } quand ouverte par NetBioDyn
  var rejectedNetbiodynOrigin = ''; // ouverture depuis NetBioDyn refusée par l'allowlist
  var sessionConfig = null;   // { mode, allowedReturnOrigins, about }
  var compiledSource = null;  // source exacte de la derniere compilation acceptee
  var lastSummary = null;
  var lastNotes = null;
  var staticMode = false;          // export statique : compileur WASM + données JSON locales
  var staticCompilerReady = null;  // promesse de chargement de nisma-wasm.js

  // ---------------------------------------------------------------- apparence (réglages client)
  // Stockée dans localStorage : thème (clair/sombre), profil de coloration, police et taille du code.

  var STYLE_KEY = 'paul.style';
  var STYLE_DEFAULTS = { theme: 'light', syntax: 'default', font: 'system', size: 13,
    terminalBg: '#111827', terminalFg: '#e5e7eb', terminalFont: 'system', terminalSize: 13 };
  var STYLE_THEMES = ['light', 'dark'];
  var STYLE_SYNTAX = ['default', 'vivid', 'monokai', 'solarized', 'contrast'];
  var STYLE_FONTS = {
    system: 'ui-monospace, "SF Mono", "Cascadia Mono", "Roboto Mono", Menlo, Consolas, monospace',
    fira: '"Fira Code", "JetBrains Mono", "Cascadia Code", "Cascadia Mono", Menlo, Consolas, monospace',
    classic: 'Menlo, Consolas, "Courier New", monospace',
    sans: 'system-ui, -apple-system, "Segoe UI", Roboto, sans-serif',
    serif: 'Georgia, "Times New Roman", serif'
  };
  var styleSettings = STYLE_DEFAULTS;

  function loadStyleSettings() {
    var raw = null;
    try { raw = JSON.parse(localStorage.getItem(STYLE_KEY) || 'null'); } catch (error) { raw = null; }
    var loaded = { theme: STYLE_DEFAULTS.theme, syntax: STYLE_DEFAULTS.syntax,
      font: STYLE_DEFAULTS.font, size: STYLE_DEFAULTS.size,
      terminalBg: STYLE_DEFAULTS.terminalBg, terminalFg: STYLE_DEFAULTS.terminalFg,
      terminalFont: STYLE_DEFAULTS.terminalFont, terminalSize: STYLE_DEFAULTS.terminalSize };
    if (raw && typeof raw === 'object') {
      if (STYLE_THEMES.indexOf(raw.theme) >= 0) loaded.theme = raw.theme;
      if (STYLE_SYNTAX.indexOf(raw.syntax) >= 0) loaded.syntax = raw.syntax;
      if (STYLE_FONTS[raw.font]) loaded.font = raw.font;
      var size = parseInt(raw.size, 10);
      if (isFinite(size) && size >= 9 && size <= 28) loaded.size = size;
      if (typeof raw.terminalBg === 'string' && /^#[0-9a-fA-F]{6}$/.test(raw.terminalBg)) loaded.terminalBg = raw.terminalBg;
      if (typeof raw.terminalFg === 'string' && /^#[0-9a-fA-F]{6}$/.test(raw.terminalFg)) loaded.terminalFg = raw.terminalFg;
      if (STYLE_FONTS[raw.terminalFont]) loaded.terminalFont = raw.terminalFont;
      var terminalSize = parseInt(raw.terminalSize, 10);
      if (isFinite(terminalSize) && terminalSize >= 8 && terminalSize <= 28) loaded.terminalSize = terminalSize;
    }
    styleSettings = loaded;
  }

  function applyStyleSettings() {
    var root = document.documentElement;
    root.setAttribute('data-theme', styleSettings.theme);
    root.setAttribute('data-syntax', styleSettings.syntax);
    root.style.setProperty('--mono', STYLE_FONTS[styleSettings.font] || STYLE_FONTS.system);
    root.style.setProperty('--code-size', styleSettings.size + 'px');
    root.style.setProperty('--code-line-height', Math.round(styleSettings.size * 1.6) + 'px');
    applyTerminalStyle();
  }

  function saveStyleSettings() {
    applyStyleSettings();
    try { localStorage.setItem(STYLE_KEY, JSON.stringify(styleSettings)); } catch (error) { /* mode privé */ }
    syncStyleControls();
  }

  function syncStyleControls() {
    var theme = document.getElementById('style-theme');
    if (theme) theme.value = styleSettings.theme;
    var syntax = document.getElementById('style-syntax');
    if (syntax) syntax.value = styleSettings.syntax;
    var font = document.getElementById('style-font');
    if (font) font.value = styleSettings.font;
    var size = document.getElementById('style-size');
    if (size) size.value = String(styleSettings.size);
    var terminalBg = document.getElementById('style-terminal-bg');
    if (terminalBg) terminalBg.value = styleSettings.terminalBg;
    var terminalFg = document.getElementById('style-terminal-fg');
    if (terminalFg) terminalFg.value = styleSettings.terminalFg;
    var terminalFont = document.getElementById('style-terminal-font');
    if (terminalFont) terminalFont.value = styleSettings.terminalFont;
    var terminalSize = document.getElementById('style-terminal-size');
    if (terminalSize) terminalSize.value = String(styleSettings.terminalSize);
  }

  loadStyleSettings();
  applyStyleSettings();

  var LANGUAGE_SETTINGS_KEY = 'paulLanguageSettings';
  function readLanguageSettings() {
    var s = { core: true, terminology: false, commands: false, alphabet: 'latin' };
    try {
      var raw = localStorage.getItem(LANGUAGE_SETTINGS_KEY);
      if (raw) {
        var p = JSON.parse(raw);
        s.core = p.core !== false;
        s.terminology = p.terminology === true;
        s.commands = p.commands === true;
        s.alphabet = p.alphabet === 'locale' ? 'locale' : 'latin';
      }
    } catch (e) {}
    return s;
  }
  function initLanguageSettings() {
    var core = document.getElementById('settings-lang-core');
    var terms = document.getElementById('settings-lang-terms');
    var commands = document.getElementById('settings-lang-commands');
    var alphabet = document.getElementById('settings-lang-alphabet');
    var save = document.getElementById('settings-lang-save');
    if (!core || !terms || !commands || !alphabet || !save) return;
    var s = readLanguageSettings();
    core.checked = s.core; terms.checked = s.terminology; commands.checked = s.commands;
    alphabet.value = s.alphabet;
    save.addEventListener('click', function () {
      try {
        localStorage.setItem(LANGUAGE_SETTINGS_KEY, JSON.stringify({
          core: core.checked, terminology: terms.checked, commands: commands.checked, alphabet: alphabet.value
        }));
      } catch (e) {}
      location.reload();
    });
  }
  initLanguageSettings();

  // ---------------------------------------------------------------- types de fichiers (templates)
  // Chargés depuis /api/filetypes (version locale, éditable dans Réglages) ou data/filetypes.json
  // (export statique). .nbd2 reste toujours non éditable, quelle que soit la configuration.

  var fileTypes = [];
  var fileTypesState = { path: '', isDefault: true, content: '' };

  function parseFileTypesContent(content) {
    try {
      var data = JSON.parse(content);
      var list = Array.isArray(data) ? data : (data && data.types) || [];
      return list.filter(function (t) { return t && t.id && Array.isArray(t.extensions); }).map(function (t) {
        return {
          id: String(t.id),
          label: String(t.label || t.id),
          extensions: t.extensions.map(function (e) { return String(e).toLowerCase(); }),
          language: String(t.language || ''),
          kind: String(t.kind || ''),
          editable: t.editable === true,
          wysiwyg: t.wysiwyg === true,
          template: typeof t.template === 'string' ? t.template : ''
        };
      });
    } catch (error) { return []; }
  }

  function defaultFileTypes() {
    return parseFileTypesContent(JSON.stringify({ types: [
      { id: 'markdown', label: 'Markdown (.md)', extensions: ['.md'], language: 'markdown',
        kind: 'documentation', editable: true, wysiwyg: true, template: '# Nouveau document\n\n' },
      { id: 'text', label: 'Texte (.txt)', extensions: ['.txt'], language: 'text', kind: 'text',
        editable: true, template: '' },
      { id: 'nbd2', label: 'Modèle NetBioDyn (.nbd2)', extensions: ['.nbd2', '.netbiodyn'],
        language: 'json', kind: 'model', editable: false }
    ] }));
  }

  function fileTypeForName(name) {
    var lower = String(name || '').toLowerCase();
    var dot = lower.lastIndexOf('.');
    var ext = dot >= 0 ? lower.slice(dot) : '';
    if (!ext) return null;
    for (var i = 0; i < fileTypes.length; i++) {
      var type = fileTypes[i];
      if (type.extensions.indexOf(ext) >= 0) {
        if ((ext === '.nbd2' || ext === '.netbiodyn') && type.editable) {
          return { id: type.id, label: type.label, extensions: type.extensions,
            language: type.language, kind: type.kind, editable: false, wysiwyg: false, template: '' };
        }
        return type;
      }
    }
    return null;
  }

  function isEditableFile(name) {
    if (/\.(nbd2|netbiodyn)$/i.test(String(name || ''))) return false;
    var type = fileTypeForName(name);
    return !!(type && type.editable);
  }

  function isMarkdownFile(name) {
    var type = fileTypeForName(name);
    if (type && type.wysiwyg) return true;
    return /\.md$/i.test(String(name || ''));
  }

  function languageFor(name, kind) {
    var type = fileTypeForName(name);
    if (type && type.language) return type.language;
    return languageOf(name, kind);
  }

  function renderFileTypeControls() {
    var area = document.getElementById('settings-filetypes');
    if (area) area.value = fileTypesState.content || '';
    var pathEl = document.getElementById('settings-filetypes-path');
    if (pathEl) {
      pathEl.textContent = staticMode
        ? 'export statique : types par défaut figés (lecture seule)'
        : (fileTypesState.path + (fileTypesState.isDefault ? ' (défaut du dépôt — cet enregistrement crée ton fichier utilisateur)' : ''));
    }
    var saveBtn = document.getElementById('settings-filetypes-save');
    var resetBtn = document.getElementById('settings-filetypes-reset');
    if (saveBtn) saveBtn.disabled = staticMode;
    if (resetBtn) resetBtn.disabled = staticMode;
    var areaEl = document.getElementById('settings-filetypes-area');
    if (areaEl) areaEl.hidden = !staticMode;
  }

  function loadFileTypes() {
    var url = staticMode ? 'data/filetypes.json' : 'api/filetypes';
    return fetch(url, { cache: 'no-store' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200 || !result.data) throw new Error('types indisponibles');
        if (staticMode) {
          fileTypes = parseFileTypesContent(JSON.stringify(result.data));
          fileTypesState = { path: '', isDefault: true, content: JSON.stringify(result.data, null, 2) };
        } else {
          fileTypesState = { path: result.data.path || '', isDefault: result.data.isDefault !== false,
            content: result.data.content || '' };
          fileTypes = parseFileTypesContent(fileTypesState.content);
        }
        if (!fileTypes.length) fileTypes = defaultFileTypes();
        renderFileTypeControls();
        renderProject();
      })
      .catch(function () {
        fileTypes = defaultFileTypes();
        renderFileTypeControls();
      });
  }

  // ---------------------------------------------------------------- surlignage

  function escapeHtml(text) {
    return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  }

  function span(cls, text) {
    return '<span class="' + cls + '">' + escapeHtml(text) + '</span>';
  }

  function classifyWord(word) {
    if (KEYWORDS[word.toLowerCase()]) return span('kw', word);
    if (/^[A-Z\u00C0-\u00DE]/.test(word)) return span('typ', word);
    return escapeHtml(word);
  }

  function highlightLine(line) {
    var out = '';
    var last = 0;
    var match;
    TOKEN.lastIndex = 0;
    while ((match = TOKEN.exec(line)) !== null) {
      if (match.index > last) out += escapeHtml(line.slice(last, match.index));
      var token = match[0];
      if (match[1]) out += span('com', token);
      else if (match[2]) out += span('str', token);
      else if (match[3]) out += span('hdr', token);
      else if (match[4]) out += span('bul', token);
      else if (match[5]) out += span('num', token);
      else if (match[6]) out += classifyWord(token);
      else if (match[7]) out += span('op', token);
      else out += span('pun', token);
      last = match.index + token.length;
    }
    out += escapeHtml(line.slice(last));
    return out;
  }

  function render() {
    var lines = source.value.split('\n');
    var html = '';
    var numbers = '';
    for (var i = 0; i < lines.length; i++) {
      var isError = (i + 1) === errorLine;
      html += '<div class="line' + (isError ? ' error' : '') + '">' +
        (highlightLine(lines[i]) || '\u200b') + '</div>';
      numbers += '<div' + (isError ? ' class="error"' : '') + '>' + (i + 1) + '</div>';
    }
    highlight.innerHTML = html;
    gutter.innerHTML = numbers;
    syncScroll();
  }

  function syncScroll() {
    highlight.scrollTop = source.scrollTop;
    highlight.scrollLeft = source.scrollLeft;
    gutter.scrollTop = source.scrollTop;
  }

  // ---------------------------------------------------------------- coloration syntaxique des visualiseurs

  function escapeRegex(text) { return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'); }

  function wordSet(words) {
    var map = {};
    (words || '').split(/\s+/).forEach(function (word) { if (word) map[word.toLowerCase()] = true; });
    return map;
  }

  var LANG_DEFS = {
    python: { line: '#', block: null,
      kw: 'and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield match case',
      types: 'bool bytes dict float int list object set str tuple None True False self' },
    julia: { line: '#', block: ['#=', '=#'],
      kw: 'abstract type struct mutable function end for while if elseif else begin let local global const return break continue module baremodule using import export where do try catch finally quote macro in isa',
      types: 'Bool Char String Int Int64 Float64 Array Vector Tuple Dict Any Nothing true false' },
    csharp: { line: '//', block: ['/*', '*/'],
      kw: 'abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using var virtual void volatile while',
      types: 'bool byte char decimal double float int long object sbyte short string uint ulong ushort void' },
    c: { line: '//', block: ['/*', '*/'],
      kw: 'auto break case char const continue default do double else enum extern float for goto if inline int long register restrict return short signed sizeof static struct switch typedef union unsigned void volatile while',
      types: 'char double float int long short signed unsigned void size_t' },
    cpp: { line: '//', block: ['/*', '*/'],
      kw: 'alignas alignof and asm auto bool break case catch char class const constexpr const_cast continue decltype default delete do double dynamic_cast else enum explicit export extern false float for friend goto if inline int long mutable namespace new noexcept nullptr operator or private protected public register reinterpret_cast return short signed sizeof static static_assert static_cast struct switch template this thread_local throw true try typedef typeid typename union unsigned using virtual void volatile while',
      types: 'bool char double float int long short unsigned void size_t string vector map' },
    java: { line: '//', block: ['/*', '*/'],
      kw: 'abstract assert boolean break byte case catch char class const continue default do double else enum extends final finally float for goto if implements import instanceof int interface long native new package private protected public return short static strictfp super switch synchronized this throw throws transient try void volatile while',
      types: 'boolean byte char double float int long short void String' },
    kotlin: { line: '//', block: ['/*', '*/'],
      kw: 'as break class continue do else false for fun if in interface is null object package return super this throw true try typealias typeof val var when while by catch constructor delegate dynamic field file finally get import init param property receiver set setparam where actual abstract annotation companion const crossinline data enum expect external final infix inline inner internal lateinit noinline open operator out override private protected public reified sealed suspend tailrec vararg',
      types: 'Boolean Byte Char Double Float Int Long Short String Unit Any Nothing List Map Set Array' },
    javascript: { line: '//', block: ['/*', '*/'],
      kw: 'async await break case catch class const continue debugger default delete do else export extends false finally for from function get if import in instanceof let new null of return set static super switch this throw true try typeof undefined var void while with yield',
      types: 'Array Boolean Date Error Function JSON Map Math Number Object Promise RegExp Set String Symbol console document window' },
    css: { line: null, block: ['/*', '*/'],
      kw: 'important media keyframes import supports font-face root',
      types: '' },
    shell: { line: '#', block: null,
      kw: 'if then else elif fi while until do done case esac function in select return exit export local readonly declare typeset unset shift break continue source eval exec trap set',
      types: '' },
    r: { line: '#', block: null,
      kw: 'if else repeat while function for next break return library require',
      types: 'TRUE FALSE NULL NA Inf NaN c list data.frame matrix vector' },
    yaml: { line: '#', block: null, kw: 'true false null yes no on off', types: '' },
    toml: { line: '#', block: null, kw: 'true false', types: '' },
    sql: { line: '--', block: ['/*', '*/'], ci: true,
      kw: 'select from where insert into values update set delete create table drop alter add primary key foreign references join inner left right outer on group by order having limit offset as distinct union all and or not null is in between like case when then else end exists index view',
      types: 'int integer varchar text boolean date timestamp float double numeric' },
    latex: { line: '%', block: null,
      kw: 'begin end section subsection subsubsection paragraph chapter part documentclass usepackage newcommand renewcommand def label ref eqref cite bibliography bibliographystyle title author date maketitle item textbf textit emph verb include input',
      types: '' },
    make: { line: '#', block: null,
      kw: 'ifeq ifneq ifdef ifndef else endif include define endef override export unexport',
      types: '' },
    graphviz: { line: '//', block: ['/*', '*/'], kw: 'strict digraph graph subgraph node edge', types: '' },
    plantuml: { line: "'", block: null, noSingle: true,
      kw: 'startuml enduml class interface abstract enum annotation entity actor boundary control database component package namespace node rectangle folder frame cloud note legend title header footer skinparam hide show scale left to right top bottom together',
      types: 'String Integer Boolean void' },
    mermaid: { line: '%%', block: null, noSingle: true,
      kw: 'graph flowchart sequenceDiagram classDiagram stateDiagram erDiagram gantt pie journey mindmap subgraph end participant actor loop alt else opt par and rect note over right of participant class style click linkStyle classDef',
      types: '' }
  };
  Object.keys(LANG_DEFS).forEach(function (key) {
    LANG_DEFS[key].kwSet = wordSet(LANG_DEFS[key].kw);
    LANG_DEFS[key].typeSet = wordSet(LANG_DEFS[key].types);
  });

  var LANG_LEXERS = {};

  function buildLangLexer(lang) {
    var def = LANG_DEFS[lang];
    var parts = [];
    var kinds = [];
    if (def.block) {
      parts.push(escapeRegex(def.block[0]) + '[\\s\\S]*?' + escapeRegex(def.block[1]));
      kinds.push('com');
    }
    if (def.line) {
      parts.push('(?:' + escapeRegex(def.line) + ')[^\\n]*');
      kinds.push('com');
    }
    if (lang === 'python' || lang === 'julia') {
      parts.push('"""[\\s\\S]*?"""');
      kinds.push('str');
      parts.push("'''[\\s\\S]*?'''");
      kinds.push('str');
    }
    parts.push('"(?:[^"\\\\\\n]|\\\\.)*"');
    kinds.push('str');
    if (!def.noSingle) {
      parts.push("'(?:[^'\\\\\\n]|\\\\.)*'");
      kinds.push('str');
    }
    if (lang === 'javascript' || lang === 'kotlin') {
      parts.push('`(?:[^`\\\\]|\\\\.)*`');
      kinds.push('str');
    }
    if (lang === 'css') {
      parts.push('#[0-9a-fA-F]{3,8}\\b');
      kinds.push('num');
    }
    if (lang === 'latex') {
      parts.push('\\\\[A-Za-z@]+');
      kinds.push('cmd');
    }
    parts.push('\\b0[xX][0-9a-fA-F]+\\b|\\b\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?\\b');
    kinds.push('num');
    parts.push('[A-Za-z_$][A-Za-z0-9_$]*');
    kinds.push('word');
    parts.push('[-+*/%=<>!&|^~?:]+');
    kinds.push('op');
    parts.push('[()[\\]{},;.]+');
    kinds.push('pun');
    var regex = new RegExp(parts.map(function (part) { return '(' + part + ')'; }).join('|'), 'g');
    return { regex: regex, kinds: kinds };
  }

  function classifyLangWord(word, def, lang) {
    var key = def.ci ? word.toLowerCase() : word;
    var lower = word.toLowerCase();
    if (def.kwSet[key] || def.kwSet[lower]) return span('kw', word);
    if (def.typeSet[key] || def.typeSet[lower]) return span('typ', word);
    if (/^[A-Z\u00C0-\u00DE]/.test(word) && lang !== 'shell' && lang !== 'make') return span('typ', word);
    return escapeHtml(word);
  }

  function highlightGeneric(text, lang) {
    var def = LANG_DEFS[lang];
    if (!def) return escapeHtml(text);
    var lexer = LANG_LEXERS[lang] || (LANG_LEXERS[lang] = buildLangLexer(lang));
    var out = '';
    var last = 0;
    var match;
    lexer.regex.lastIndex = 0;
    while ((match = lexer.regex.exec(text)) !== null) {
      if (match[0].length === 0) { lexer.regex.lastIndex += 1; continue; }
      if (match.index > last) out += escapeHtml(text.slice(last, match.index));
      var kind = 'plain';
      for (var i = 1; i < match.length; i++) {
        if (match[i] !== undefined) { kind = lexer.kinds[i - 1]; break; }
      }
      var token = match[0];
      if (kind === 'com') out += span('com', token);
      else if (kind === 'str') out += span('str', token);
      else if (kind === 'num') out += span('num', token);
      else if (kind === 'op') out += span('op', token);
      else if (kind === 'pun') out += span('pun', token);
      else if (kind === 'cmd') out += span('kw', token);
      else if (kind === 'word') out += classifyLangWord(token, def, lang);
      else out += escapeHtml(token);
      last = match.index + token.length;
    }
    out += escapeHtml(text.slice(last));
    return out;
  }

  function highlightXml(text) {
    var re = /(<!--[\s\S]*?-->)|(<!\[CDATA\[[\s\S]*?\]\]>)|(<\?[\s\S]*?\?>)|(<!DOCTYPE[^>]*>)|(<\/?)([A-Za-z_][\w:.-]*)|([A-Za-z_][\w:.-]*)(?=\s*=)|("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')|([<>/=])|([^<>]+)/g;
    var out = '';
    var last = 0;
    var m;
    while ((m = re.exec(text)) !== null) {
      if (m[0].length === 0) { re.lastIndex += 1; continue; }
      if (m.index > last) out += escapeHtml(text.slice(last, m.index));
      if (m[1]) out += span('com', m[1]);
      else if (m[2]) out += span('str', m[2]);
      else if (m[3] || m[4]) out += span('com', m[0]);
      else if (m[5]) { out += span('pun', m[5]); out += span('tag', m[6]); }
      else if (m[7]) out += span('attr', m[7]);
      else if (m[8]) out += span('str', m[8]);
      else if (m[9]) out += span('pun', m[9]);
      else if (m[10]) out += escapeHtml(m[10]);
      else out += escapeHtml(m[0]);
      last = m.index + m[0].length;
    }
    out += escapeHtml(text.slice(last));
    return out;
  }

  function highlightJson(text) {
    var re = /("(?:[^"\\]|\\.)*")(?=\s*:)|("(?:[^"\\]|\\.)*")|(-?\b\d+(?:\.\d+)?(?:[eE][+-]?\d+)?\b)|\b(true|false|null)\b|([{}\[\],:])/g;
    var out = '';
    var last = 0;
    var m;
    while ((m = re.exec(text)) !== null) {
      if (m[0].length === 0) { re.lastIndex += 1; continue; }
      if (m.index > last) out += escapeHtml(text.slice(last, m.index));
      if (m[1]) out += span('key', m[1]);
      else if (m[2]) out += span('str', m[2]);
      else if (m[3]) out += span('num', m[3]);
      else if (m[4]) out += span('kw', m[4]);
      else if (m[5]) out += span('pun', m[5]);
      else out += escapeHtml(m[0]);
      last = m.index + m[0].length;
    }
    out += escapeHtml(text.slice(last));
    return out;
  }

  function highlightMarkdownLine(line) {
    if (/^\s*#{1,6}\s/.test(line)) return span('hdr', line);
    var out = '';
    var rest = line;
    var quote = rest.match(/^(\s*(?:>\s*)+)/);
    if (quote) { out += span('com', quote[1]); rest = rest.slice(quote[1].length); }
    var list = rest.match(/^(\s*(?:[-*+]|\d+\.)\s+)/);
    if (list) { out += span('bul', list[1]); rest = rest.slice(list[1].length); }
    var tokenRe = /(`[^`]*`)|(\*\*[^*]+\*\*)|(__[^_]+__)|(\*[^*\n]+\*)|(_[^_\n]+_)|(!?\[[^\]]*\]\([^)]*\))|(https?:\/\/[^\s)]+)/g;
    var last = 0;
    var m;
    while ((m = tokenRe.exec(rest)) !== null) {
      if (m.index > last) out += escapeHtml(rest.slice(last, m.index));
      if (m[1]) out += span('str', m[1]);
      else if (m[2] || m[3]) out += span('kw', m[0]);
      else if (m[4] || m[5]) out += span('typ', m[0]);
      else if (m[6]) out += span('tag', m[0]);
      else if (m[7]) out += span('str', m[7]);
      else out += escapeHtml(m[0]);
      last = m.index + m[0].length;
    }
    out += escapeHtml(rest.slice(last));
    return out || '\u200b';
  }

  function highlightMarkdown(text) {
    var lines = text.split('\n');
    var out = [];
    var inCode = false;
    for (var i = 0; i < lines.length; i++) {
      var line = lines[i];
      if (/^\s*(```|~~~)/.test(line)) { inCode = !inCode; out.push(span('hdr', line)); continue; }
      if (inCode) out.push(line ? span('str', line) : '\u200b');
      else out.push(highlightMarkdownLine(line));
    }
    return out.join('\n');
  }

  function languageOf(name, kind) {
    var lower = (name || '').toLowerCase();
    var ext = (lower.match(/\.[a-z0-9]+$/) || [''])[0];
    if (ext === '.ni') return 'nisma';
    if (lower === 'makefile') return 'make';
    if (ext === '.puml' || ext === '.plantuml' || ext === '.pu' || ext === '.iuml' || ext === '.wsd') return 'plantuml';
    if (ext === '.uml') return 'plantuml';
    if (ext === '.mmd' || ext === '.mermaid') return 'mermaid';
    if (ext === '.dot' || ext === '.gv') return 'graphviz';
    if (ext === '.paul' || ext === '.xml' || ext === '.xsd' || ext === '.xsl' || ext === '.xslt' || ext === '.svg') return 'xml';
    if (ext === '.html' || ext === '.htm') return 'html';
    if (ext === '.nbd2' || ext === '.json') return 'json';
    if (ext === '.md' || ext === '.markdown') return 'markdown';
    if (ext === '.py' || ext === '.pyw') return 'python';
    if (ext === '.jl') return 'julia';
    if (ext === '.cs') return 'csharp';
    if (ext === '.c' || ext === '.h') return 'c';
    if (ext === '.cpp' || ext === '.cc' || ext === '.cxx' || ext === '.hpp' || ext === '.hh' || ext === '.hxx') return 'cpp';
    if (ext === '.java') return 'java';
    if (ext === '.kt' || ext === '.kts') return 'kotlin';
    if (ext === '.js' || ext === '.mjs' || ext === '.cjs' || ext === '.ts' || ext === '.tsx' || ext === '.jsx') return 'javascript';
    if (ext === '.css' || ext === '.scss' || ext === '.less') return 'css';
    if (ext === '.sh' || ext === '.bash' || ext === '.zsh') return 'shell';
    if (ext === '.r') return 'r';
    if (ext === '.yaml' || ext === '.yml') return 'yaml';
    if (ext === '.toml' || ext === '.ini' || ext === '.cfg' || ext === '.conf') return 'toml';
    if (ext === '.sql') return 'sql';
    if (ext === '.tex' || ext === '.sty' || ext === '.cls' || ext === '.bib') return 'latex';
    if (kind === 'script') return 'nisma';
    if (kind === 'bibliography') return 'latex';
    if (kind === 'diagram') return 'plantuml';
    return 'text';
  }

  function highlightCode(text, lang) {
    if (text === null || text === undefined) return '';
    var value = String(text);
    if (lang === 'nisma') {
      return value.split('\n').map(function (line) { return highlightLine(line) || '\u200b'; }).join('\n');
    }
    if (lang === 'markdown') return highlightMarkdown(value);
    if (lang === 'xml' || lang === 'html') return highlightXml(value);
    if (lang === 'json') return highlightJson(value);
    if (LANG_DEFS[lang]) return highlightGeneric(value, lang);
    return escapeHtml(value);
  }

  // ---------------------------------------------------------------- état

  function setStatus(text, kind) {
    statusEl.textContent = text;
    statusEl.className = 'status' + (kind ? ' ' + kind : '');
  }

  function setBusy(value) {
    busy = value;
    compileBtn.disabled = value;
    document.body.style.cursor = value ? 'progress' : '';
  }

  function goToLine(line) {
    var lines = source.value.split('\n');
    var offset = 0;
    for (var i = 0; i < line - 1 && i < lines.length; i++) offset += lines[i].length + 1;
    source.focus();
    source.setSelectionRange(offset, offset + (lines[line - 1] || '').length);
    var perLine = parseFloat(getComputedStyle(source).lineHeight) || 21;
    source.scrollTop = Math.max(0, (line - 3) * perLine);
    syncScroll();
  }

  // ---------------------------------------------------------------- onglets

  function activateTab(name) {
    var buttons = document.querySelectorAll('.tabs button');
    for (var i = 0; i < buttons.length; i++) {
      buttons[i].classList.toggle('active', buttons[i].getAttribute('data-tab') === name);
    }
    var tabs = document.querySelectorAll('.tab');
    for (var j = 0; j < tabs.length; j++) {
      tabs[j].classList.toggle('active', tabs[j].id === 'tab-' + name);
    }
    if (name === 'git') gitAction('status');
    if (name === 'help') loadHelp();
    if (name === 'project') renderProject();
    if (name === 'settings') {
      syncStyleControls();
      var note = document.getElementById('settings-static-note');
      var modeLabel = document.getElementById('settings-mode');
      var tabsSettings = document.querySelectorAll('#settings-tabs button');
      for (var k = 0; k < tabsSettings.length; k++) {
        var key = tabsSettings[k].getAttribute('data-settings-tab');
        tabsSettings[k].disabled = staticMode && key !== 'style' && key !== 'language';
      }
      if (staticMode) {
        if (note) note.hidden = false;
        if (modeLabel) {
          modeLabel.textContent = 'Version statique (sans backend) : compilation WASM dans le navigateur ; ' +
            'pas d\'assistant IA, pas de jeton de transfert NetBioDyn, écriture des projets désactivée.';
        }
        switchSettingsTab('style');
      } else {
        if (note) note.hidden = true;
        loadSettings();
      }
      renderFileTypeControls();
    }
  }

  // ---------------------------------------------------------------- compilation

  function showProblems(problems) {
    problemsEl.innerHTML = '';
    if (!problems.length) {
      problemCount.classList.add('hidden');
      problemsEl.innerHTML = '<li class="empty">Aucun problème.</li>';
      return;
    }
    problemCount.textContent = problems.length;
    problemCount.classList.remove('hidden');
    problems.forEach(function (problem) {
      var li = document.createElement('li');
      var where = document.createElement('div');
      where.className = 'where';
      where.textContent = problem.line > 0 ? 'ligne ' + problem.line : 'erreur';
      where.addEventListener('click', function () {
        if (problem.line > 0) goToLine(problem.line);
      });
      var what = document.createElement('div');
      what.className = 'what';
      what.textContent = problem.message;
      li.appendChild(where);
      li.appendChild(what);
      problemsEl.appendChild(li);
    });
  }

  function showSummary(summary, notes) {
    var html = '<dl class="summary-grid">' +
      '<dt>agents</dt><dd>' + summary.agents + '</dd>' +
      '<dt>champs</dt><dd>' + summary.fields + '</dd>' +
      '<dt>comportements</dt><dd>' + summary.behaviours + '</dd>' +
      '<dt>modificateurs</dt><dd>' + summary.modifiers + '</dd>' +
      '<dt>variables</dt><dd>' + (summary.variables || 0) + '</dd>' +
      '<dt>cellules</dt><dd>' + summary.cells + '</dd>' +
      '<dt>fichier</dt><dd>' + summary.bytes + ' octets</dd>' +
      '</dl>';
    if (notes && notes.length) {
      html += '<ul class="notes">';
      notes.forEach(function (note) { html += '<li>' + escapeHtml(note) + '</li>'; });
      html += '</ul>';
    }
    summaryEl.innerHTML = html;
  }

  function compileRequest(script) {
    if (!staticMode) {
      return fetch('api/compile', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ script: script })
      }).then(function (response) { return response.json(); });
    }
    if (!staticCompilerReady) return Promise.reject(new Error('compilateur statique non chargé'));
    return staticCompilerReady
      .then(function () { return window.nismaStaticCompile(script); })
      .then(function (text) {
        return typeof text === 'string' ? JSON.parse(text) : text;
      });
  }

  function compile(options) {
    var keepTab = !!(options && options.keepTab);
    if (busy) return Promise.resolve({ ok: false, error: { line: 0, message: 'compilation déjà en cours' } });
    setBusy(true);
    setStatus('compilation…');

    return compileRequest(source.value)
      .then(function (data) {
        if (data.ok) {
          lastNbd2 = data.nbd2;
          lastName = guessFileName();
          compiledSource = source.value;
          lastSummary = data.summary;
          lastNotes = data.notes || [];
          updateSendState();
          downloadBtn.disabled = false;
          errorLine = 0;
          lastErrorMessage = '';
          render();
          showProblems([]);
          showSummary(data.summary, data.notes);
          if (jsonEl) jsonEl.textContent = data.nbd2;
          var summaryStatus = data.summary.agents + ' agents · ' + data.summary.behaviours +
            ' comportements · ' + (data.summary.variables || 0) + ' variables · ' +
            data.summary.cells + ' cellules';
          setStatus(summaryStatus, 'ok');
          if (!keepTab) activateTab('log');
          if (editorBinding && editorBinding.name) {
            var boundProject = projectInfo[editorBinding.projectKey];
            if (boundProject && writableMode(boundProject) && source.value !== editorSavedValue) {
              saveScriptToProject(true).catch(function () { /* déjà signalé */ });
            }
          }
          saveCompiledModel(data.nbd2).then(function (modelName) {
            if (modelName) setStatus(summaryStatus + ' · modèle écrit : ' + modelName, 'ok');
          }).catch(function (error) {
            setStatus(summaryStatus + ' · modèle non écrit : ' + error.message, 'bad');
          });
          return data;
        } else {
          lastNbd2 = null;
          compiledSource = null;
          lastSummary = null;
          lastNotes = null;
          updateSendState();
          downloadBtn.disabled = true;
          errorLine = data.error.line || 0;
          lastErrorMessage = (errorLine > 0 ? 'ligne ' + errorLine + ' : ' : '') + data.error.message;
          render();
          showProblems([{ line: data.error.line || 0, message: data.error.message }]);
          setStatus('erreur ligne ' + (data.error.line || '?'), 'bad');
          if (!keepTab) activateTab('log');
          return data;
        }
      })
      .catch(function (error) {
        setStatus(staticMode ? 'compilateur statique indisponible' : 'serveur injoignable', 'bad');
        lastErrorMessage = String(error);
        showProblems([{ line: 0, message: String(error) }]);
        if (!keepTab) activateTab('log');
        return { ok: false, error: { line: 0, message: String(error) } };
      })
      .finally(function () { setBusy(false); });
  }

  function guessFileName() {
    var match = source.value.match(/^\s*-\s*model\s+"([^"]+)"/m);
    if (!match) return 'modele.nbd2';
    return match[1].replace(/[^\w\-À-ÿ ]+/g, '').trim().replace(/\s+/g, '_') + '.nbd2';
  }

  /* ------------------------------------------------------------------ enregistrement
     « Enregistrer sous » : le sélecteur natif (File System Access API) permet de
     choisir le nom et l'emplacement ; le handle du dernier fichier enregistré est
     gardé en IndexedDB et repasse en startIn au sélecteur suivant, qui rouvre donc
     dans le dernier dossier utilisé. Sans l'API (ou si elle échoue), repli sur le
     téléchargement par Blob, disponible dans tous les navigateurs. */

  var SAVE_DB = 'nisma-ide-files';
  var SAVE_STORE = 'handles';
  var SAVE_KEY = 'save';
  var saveHandle = null;

  function withSaveDb(open, failure) {
    try {
      var request = indexedDB.open(SAVE_DB, 1);
      request.onupgradeneeded = function () {
        var db = request.result;
        if (!db.objectStoreNames.contains(SAVE_STORE)) db.createObjectStore(SAVE_STORE);
      };
      request.onsuccess = function () {
        var db = request.result;
        try { open(db); } catch (error) { db.close(); failure(); }
      };
      request.onerror = function () { failure(); };
    } catch (error) { failure(); }
  }

  function restoreSaveHandle() {
    withSaveDb(function (db) {
      var get = db.transaction(SAVE_STORE).objectStore(SAVE_STORE).get(SAVE_KEY);
      get.onsuccess = function () {
        db.close();
        saveHandle = get.result || null;
      };
      get.onerror = function () { db.close(); };
    }, function () { saveHandle = null; });
  }

  function rememberSaveHandle(handle) {
    saveHandle = handle;
    withSaveDb(function (db) {
      try {
        db.transaction(SAVE_STORE, 'readwrite').objectStore(SAVE_STORE).put(handle, SAVE_KEY);
      } catch (error) { /* handle non clonable : on continue sans mémoire */ }
      db.close();
    }, function () {});
  }

  function writeThroughHandle(handle, content) {
    return handle.createWritable().then(function (writable) {
      return writable.write(content).then(function () { return writable.close(); });
    });
  }

  function pickSaveHandle(suggestedName) {
    var options = {
      suggestedName: suggestedName,
      id: 'nisma-nbd2',
      types: [{ description: 'Modèle NetBioDyn', accept: { 'application/json': ['.nbd2'] } }]
    };
    if (!saveHandle) return window.showSaveFilePicker(options);
    var withStart = Object.assign({}, options, { startIn: saveHandle });
    var attempt;
    try { attempt = window.showSaveFilePicker(withStart); } catch (error) { attempt = null; }
    if (!attempt) return window.showSaveFilePicker(options);
    return attempt.catch(function (error) {
      // handle périmé ou startIn refusé par ce navigateur : on rouvre sans
      if (error && (error.name === 'TypeError' || error.name === 'SecurityError')) {
        return window.showSaveFilePicker(options);
      }
      throw error;
    });
  }

  function downloadFile(name, content) {
    var blob = new Blob([content], { type: 'application/json' });
    var url = URL.createObjectURL(blob);
    var link = document.createElement('a');
    link.href = url;
    link.download = name;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
  }

  function saveAs() {
    if (!lastNbd2) return;
    var suggested = lastName || guessFileName();
    var content = lastNbd2;
    if (typeof window.showSaveFilePicker !== 'function') {
      downloadFile(suggested, content);
      setStatus('enregistré par téléchargement : ' + suggested, 'ok');
      return;
    }
    pickSaveHandle(suggested).then(function (handle) {
      return writeThroughHandle(handle, content).then(function () {
        lastName = handle.name || suggested;
        rememberSaveHandle(handle);
        setStatus('enregistré : ' + lastName, 'ok');
      });
    }).catch(function (error) {
      if (error && error.name === 'AbortError') {
        setStatus('enregistrement annulé');
        return;
      }
      downloadFile(suggested, content);
      setStatus('enregistré par téléchargement : ' + suggested, 'ok');
    });
  }

  // ---------------------------------------------------------------- session NetBioDyn

  function utf8ToBase64Url(text) {
    var bytes;
    if (window.TextEncoder) bytes = new TextEncoder().encode(text);
    else {
      bytes = new Uint8Array(text.length);
      for (var i = 0; i < text.length; i++) bytes[i] = text.charCodeAt(i) & 0xFF;
    }
    var binary = '';
    for (var j = 0; j < bytes.length; j++) binary += String.fromCharCode(bytes[j]);
    return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  }

  function base64UrlToUtf8(text) {
    var b64 = text.replace(/-/g, '+').replace(/_/g, '/');
    while (b64.length % 4) b64 += '=';
    var binary = atob(b64);
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
    if (window.TextDecoder) return new TextDecoder('utf-8').decode(bytes);
    return decodeURIComponent(escape(binary));
  }

  function draftKey() {
    return linked ? 'nisma.ide.session.' + linked.session : 'nisma.ide.source';
  }

  function updateSendState() {
    if (!sendBtn) return;
    if (!linked) { sendBtn.hidden = true; sendBtn.disabled = true; return; }
    sendBtn.hidden = false;
    var ready = !!lastNbd2 && source.value === compiledSource;
    sendBtn.disabled = !ready;
    sendBtn.title = ready
      ? 'Envoyer le modèle compilé à NetBioDyn Forever et revenir à son onglet'
      : 'Compiler la source pour pouvoir l\'envoyer à NetBioDyn Forever';
  }

  function readSessionParams() {
    var params;
    try { params = new URLSearchParams(window.location.search); } catch (error) { return null; }
    if (params.get('from') !== 'netbiodyn') return null;
    var session = params.get('session') || '';
    var nfOrigin = (params.get('nf_origin') || '').replace(/\/+$/, '');
    var nfUrl = params.get('nf_url') || '';
    if (!session || !nfOrigin || !nfUrl) return null;
    var allowed = (sessionConfig && sessionConfig.allowedReturnOrigins) || [];
    if (allowed.indexOf(nfOrigin) < 0) {
      rejectedNetbiodynOrigin = nfOrigin;
      return null;
    }
    var sourceText = null;
    var hash = window.location.hash || '';
    if (hash.indexOf('#source=') === 0) {
      try { sourceText = base64UrlToUtf8(hash.slice(8)); } catch (error) { sourceText = null; }
    }
    try {
      window.history.replaceState(null, '', window.location.pathname + window.location.search);
    } catch (error) { /* historique indisponible : sans conséquence */ }
    return { nfOrigin: nfOrigin, nfUrl: nfUrl, session: session, sourceText: sourceText };
  }

  function startSession() {
    linked = readSessionParams();
    if (linked) {
      if (sessionBanner) sessionBanner.hidden = false;
      if (linked.sourceText !== null) {
        source.value = linked.sourceText;
      } else {
        restore();
      }
      setStatus('session liée à NetBioDyn');
    } else {
      restore();
      if (rejectedNetbiodynOrigin) {
        if (sessionBanner) {
          sessionBanner.hidden = false;
          sessionBanner.classList.add('warn');
          sessionBanner.textContent = 'Ouverture depuis NetBioDyn (' + rejectedNetbiodynOrigin +
            ') refusée : ajoutez cette origine à NISMA_ALLOWED_RETURN_ORIGINS ' +
            '(ou Nisma:AllowedReturnOrigins) pour activer le bouton de retour.';
        }
        setStatus('session NetBioDyn non autorisée', 'bad');
      } else {
        setStatus('prêt');
      }
    }
    render();
    updateSendState();
    updateEditorTabLabel();
    updateSaveScriptButton();
    loadExamples();
    loadProjects();
  }

  function returnToNetBioDyn() {
    if (window.opener && !window.opener.closed) {
      try { window.opener.focus(); } catch (error) { /* focus refusé : fermeture ci-dessous */ }
    }
    setTimeout(function () {
      try { window.close(); } catch (error) { /* onglet non ouvert par script : focus déjà tenté */ }
    }, 200);
  }

  function sendToNetBioDyn() {
    if (!linked || !lastNbd2 || source.value !== compiledSource) return;
    var payload = {
      type: 'nisma:model',
      version: 1,
      session: linked.session,
      nbd2: lastNbd2,
      source: source.value,
      summary: lastSummary,
      notes: lastNotes || []
    };
    if (window.opener && !window.opener.closed) {
      try {
        window.opener.postMessage(payload, linked.nfOrigin);
        if (window.opener.focus) window.opener.focus();
        setStatus('modèle envoyé — retour à NetBioDyn Forever', 'ok');
        returnToNetBioDyn();
        return;
      } catch (error) { /* on essaie le jeton de transfert */ }
    }
    if (staticMode) {
      // Pas de serveur en statique : repli 1, même origine → stockage local lu par NetBioDyn ;
      // repli 2, autre origine → modèle dans le fragment d'URL, lu par NetBioDyn au chargement.
      var sameOrigin = false;
      try { sameOrigin = window.location.origin === linked.nfOrigin; } catch (error) { sameOrigin = false; }
      var sep = linked.nfUrl.indexOf('?') >= 0 ? '&' : '?';
      if (sameOrigin) {
        try {
          localStorage.setItem('nisma.handoff.' + linked.session, JSON.stringify({
            ok: true, nbd2: lastNbd2, source: source.value, session: linked.session
          }));
          var urlLocal = linked.nfUrl + sep + 'from=nisma&handoff=local&nisma=' +
            encodeURIComponent(window.location.origin) + '&session=' + encodeURIComponent(linked.session);
          var openedLocal = window.open(urlLocal, '_blank');
          if (!openedLocal) window.location.href = urlLocal;
          setStatus('modèle transféré à NetBioDyn (même origine)', 'ok');
          if (openedLocal) returnToNetBioDyn();
          return;
        } catch (error) { /* quota ou stockage indisponible : on essaie le fragment */ }
      }
      var encodedHash = '';
      try {
        encodedHash = utf8ToBase64Url(JSON.stringify({
          ok: true, nbd2: lastNbd2, source: source.value, session: linked.session
        }));
      } catch (error) { encodedHash = ''; }
      if (encodedHash && encodedHash.length <= 700000) {
        var urlHash = linked.nfUrl + '#nisma-handoff=' + encodedHash;
        var openedHash = window.open(urlHash, '_blank');
        if (openedHash) {
          setStatus('modèle transféré à NetBioDyn (fragment d\'URL)', 'ok');
          returnToNetBioDyn();
          return;
        }
      }
      setStatus('envoi impossible en mode statique : rouvrez PAUL depuis l\'onglet NetBioDyn ouvert, ou utilisez « Enregistrer sous » puis ouvrez le .nbd2 dans NetBioDyn', 'bad');
      return;
    }
    setStatus('envoi à NetBioDyn…');
    fetch('api/handoff', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        nbd2: lastNbd2,
        source: source.value,
        summary: lastSummary,
        notes: lastNotes || [],
        session: linked.session,
        target_origin: linked.nfOrigin
      })
    })
      .then(function (response) { return response.json(); })
      .then(function (data) {
        if (!data.ok) throw new Error(data.error || 'refusé');
        var sep = linked.nfUrl.indexOf('?') >= 0 ? '&' : '?';
        var url = linked.nfUrl + sep + 'from=nisma&handoff=' + encodeURIComponent(data.id) +
          '&nisma=' + encodeURIComponent(window.location.origin) +
          '&session=' + encodeURIComponent(linked.session);
        var opened = window.open(url, '_blank');
        if (!opened) window.location.href = url;
        setStatus('modèle transféré à NetBioDyn', 'ok');
        if (opened) returnToNetBioDyn();
      })
      .catch(function (error) {
        setStatus('envoi impossible : ' + error.message, 'bad');
      });
  }

  // ---------------------------------------------------------------- chargement
  // Un nouveau script remplace la source : la sortie compilée précédente ne lui
  // correspond plus et ne doit plus pouvoir être envoyée ni enregistrée sous ce nom.

  function loadSourceText(text, label) {
    closeCompletion();
    source.value = text;
    editorSavedValue = text;
    updateSaveScriptButton();
    errorLine = 0;
    lastErrorMessage = '';
    lastNbd2 = null;
    compiledSource = null;
    lastSummary = null;
    lastNotes = null;
    downloadBtn.disabled = true;
    if (jsonEl) jsonEl.textContent = '';
    summaryEl.innerHTML = '<p class="empty">Compilez le script pour voir ce qu\'il produit.</p>';
    showProblems([]);
    render();
    save();
    updateSendState();
    setStatus(label, '');
  }

  function loadLocalFile(file) {
    if (!file) return;
    var reader = new FileReader();
    reader.onload = function () {
      var text = String(reader.result || '');
      if (source.value.trim() && source.value !== text &&
          !window.confirm('Remplacer le script actuel par « ' + file.name + ' » ?')) {
        return;
      }
      bindEditorFile(null, file.name);
      loadSourceText(text, 'chargé : ' + file.name);
      attachOrCreateProject(file.name, text);
    };
    reader.onerror = function () {
      setStatus('lecture impossible : ' + file.name, 'bad');
    };
    reader.readAsText(file);
  }

  // ---------------------------------------------------------------- exemples

  function loadExamples() {
    fetch(staticMode ? 'data/examples.json' : 'api/examples')
      .then(function (response) { return response.json(); })
      .then(function (examples) {
        if (!examples.length) {
          examplesEl.innerHTML = '<option value="">aucun exemple</option>';
          return;
        }
        var html = '<option value="">exemples…</option>';
        examples.forEach(function (example, index) {
          html += '<option value="' + index + '">' + escapeHtml(example.name) + '</option>';
        });
        examplesEl.innerHTML = html;
        examplesEl._examples = examples;
      })
      .catch(function () { examplesEl.innerHTML = '<option value="">exemples indisponibles</option>'; });
  }

  examplesEl.addEventListener('change', function () {
    var examples = examplesEl._examples || [];
    var index = examplesEl.value;
    if (index === '') return;
    var example = examples[Number(index)];
    if (!example) return;
    loadSourceText(example.source, example.name);
    setProject(example.project || null);
    var exampleProject = example.project ? projectInfo[example.project] : null;
    bindEditorFile(example.project || null, exampleProject ? (exampleProject.script || null) : example.name);
  });

  // ---------------------------------------------------------------- projet

  var projectInfo = {};        // id -> { id, title, description, script, archived, files }
  var currentProject = null;   // projet du script chargé (depuis la liste des exemples)
  var projectOpened = null;    // fichier affiché dans l'onglet Projet
  var localProjects = {};      // projets ouverts depuis un dossier du navigateur : id -> { nom: URL blob }

  function encodeProjectPath(name) {
    return String(name || '').split('/').map(encodeURIComponent).join('/');
  }

  function projectUrl(id, name) {
    var info = projectInfo[id];
    if (info && info.homePath !== undefined)
      return 'api/home/file?path=' + encodeURIComponent(info.homePath) + '&name=' + encodeURIComponent(name);
    if (info && info.local) return (localProjects[id] || {})[name] || '';
    return staticMode
      ? 'projects/' + encodeURIComponent(id) + '/' + encodeProjectPath(name)
      : 'api/project/' + encodeURIComponent(id) + '/file/' + encodeProjectPath(name);
  }

  function loadProjects() {
    return fetch(staticMode ? 'data/projects.json' : 'api/projects')
      .then(function (response) { return response.json(); })
      .then(function (data) {
        var list = (data && data.projects) || [];
        var previous = projectInfo;
        projectInfo = {};
        Object.keys(previous || {}).forEach(function (key) {
          if (previous[key] && previous[key].local) projectInfo[key] = previous[key];
        });
        list.forEach(function (item) { projectInfo[item.id] = item; });
        renderProject();
      })
      .catch(function () { projectInfo = {}; });
  }

  function projectScriptFile(project) {
    if (!project || !project.script) return null;
    if ((project.files || []).some(function (file) { return file.name === project.script; })) return project.script;
    return null;
  }

  function updateProjectWarning(project) {
    var bar = document.getElementById('project-warning');
    if (!bar) return;
    if (project && !projectScriptFile(project)) {
      bar.textContent = 'Attention : ce projet n\'a pas de script .ni — l\'éditeur est vide.';
      bar.hidden = false;
    } else {
      bar.textContent = '';
      bar.hidden = true;
    }
  }

  // Vide l'éditeur quand on ouvre un projet sans .ni (aucun texte du projet précédent ne doit rester).
  function emptyEditorForProject(project) {
    bindEditorFile(currentProject, null);
    loadSourceText('', 'projet sans script .ni : ' + ((project && (project.title || project.id)) || ''));
    activateTab('project');
    setStatus('attention : ce projet n\'a pas de script .ni', 'bad');
  }

  function setProject(id) {
    currentProject = id && projectInfo[id] ? id : null;
    projectOpened = null;
    closeProjectFileTabs();
    clearProjectViewer();
    renderProject();
    if (currentProject) {
      var project = projectInfo[currentProject];
      if (project && !projectScriptFile(project)) emptyEditorForProject(project);
    }
  }

  function writableMode(project) {
    if (!project || staticMode || project.archived) return null;
    if (project.homePath !== undefined) return 'home';
    if (!project.local) return 'server';
    return null;
  }

  function projectHasModel(project) {
    return (project.files || []).some(function (file) {
      return /\.(nbd2|netbiodyn)$/i.test(file.name) ||
        (file.kind === 'model' && /\.nbd2$/i.test(file.name));
    });
  }

  function defaultModelName(project) {
    var id = project.projectId || (project.homePath !== undefined ? project.homePath.split('/').pop() : project.id);
    return (id || 'modele') + '.nbd2';
  }

  function refreshHomeProject(project) {
    var key = currentProject;
    return fetch('api/home/folder?path=' + encodeURIComponent(project.homePath || ''), { cache: 'no-store' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200 || !result.data || !result.data.ok) return;
        var fresh = result.data.project;
        var target = projectInfo[key] || project;
        target.id = key;
        target.projectId = fresh.id;
        target.title = fresh.title;
        target.description = fresh.description;
        target.script = fresh.script;
        target.archived = false;
        target.local = true;
        target.homePath = fresh.homePath || '';
        target.files = fresh.files || [];
        target.directories = fresh.directories || [];
        target.links = fresh.links || [];
        projectInfo[key] = target;
        renderProject();
      });
  }

  // Après une compilation réussie dans un projet writable qui n'a pas encore de modèle :
  // écrit <Projet>.nbd2 dans le dossier, le déclare dans le .paul et rafraîchit l'explorateur.
  function saveCompiledModel(nbd2) {
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!project || !project.script) return Promise.resolve('');
    if (!writableMode(project)) return Promise.resolve('');
    if (projectHasModel(project)) return Promise.resolve('');
    var name = defaultModelName(project);
    var url = writableMode(project) === 'home'
      ? 'api/home/model?path=' + encodeURIComponent(project.homePath)
      : 'api/project/' + encodeURIComponent(project.id) + '/model';
    return fetch(url, {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: name, nbd2: nbd2 })
    }).then(function (response) {
      return response.json().then(function (data) { return { status: response.status, data: data }; });
    }).then(function (result) {
      if (result.status !== 200 && result.status !== 201)
        throw new Error((result.data && result.data.error) || 'écriture du modèle refusée');
      var refresh = writableMode(project) === 'home' ? refreshHomeProject(project) : loadProjects();
      return refresh.then(function () { return name; });
    });
  }

  // ---------------------------------------------------------------- éditeur lié au script .ni

  var editorBinding = null;      // { projectKey, name } : fichier .ni édité dans l'onglet script
  var editorSavedValue = '';     // dernière version chargée ou enregistrée du script lié

  function updateEditorTabLabel() {
    var label = document.getElementById('file-tab-editor-label');
    var tab = document.getElementById('file-tab-editor');
    var name = (editorBinding && editorBinding.name) || 'Sans titre.ni';
    if (label) label.textContent = name;
    if (tab) tab.title = editorBinding && editorBinding.name
      ? 'Script ' + editorBinding.name + ' (éditable)' : 'Script NISMA (éditable)';
  }

  function updateSaveScriptButton() {
    var btn = document.getElementById('save-script');
    if (!btn) return;
    var project = editorBinding ? projectInfo[editorBinding.projectKey] : null;
    var canSave = !!project && !!writableMode(project) && !!(editorBinding && editorBinding.name);
    btn.hidden = !canSave;
    btn.disabled = !canSave || source.value === editorSavedValue;
    if (canSave) btn.title = 'Enregistrer ' + editorBinding.name + ' dans le dossier du projet';
  }

  function bindEditorFile(projectKey, name) {
    if (name) editorBinding = { projectKey: projectKey || null, name: name };
    else editorBinding = null;
    editorSavedValue = source.value;
    updateEditorTabLabel();
    updateSaveScriptButton();
  }

  function isLinkedFile(project, name) {
    return (project && project.files || []).some(function (file) {
      return file && file.name === name && file.linked;
    });
  }

  function linkedTargetOf(project, name) {
    var found = (project && project.files || []).filter(function (file) {
      return file && file.name === name && file.linked;
    })[0];
    return found ? (found.linkTarget || '(cible inconnue)') : '';
  }

  function saveTextFile(project, name, content) {
    var mode = writableMode(project);
    if (!mode) return Promise.reject(new Error('enregistrement indisponible (version statique ou dossier local)'));
    if (isLinkedFile(project, name))
      return Promise.reject(new Error('fichier lié symboliquement : enregistrement refusé'));
    var url = mode === 'home'
      ? 'api/home/file?path=' + encodeURIComponent(project.homePath || '') + '&name=' + encodeURIComponent(name)
      : 'api/project/' + encodeURIComponent(project.id) + '/file/' + encodeProjectPath(name);
    return fetch(url, {
      method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content: content })
    }).then(function (response) {
      return response.json().then(function (data) { return { status: response.status, data: data }; });
    }).then(function (result) {
      if (result.status !== 200 && result.status !== 201)
        throw new Error((result.data && result.data.error) || 'enregistrement refusé');
      return result.data;
    });
  }

  function saveScriptToProject(silent) {
    if (!editorBinding || !editorBinding.name) return Promise.resolve(false);
    var project = projectInfo[editorBinding.projectKey];
    if (!project) return Promise.resolve(false);
    var content = source.value;
    var name = editorBinding.name;
    return saveTextFile(project, name, content).then(function () {
      editorSavedValue = content;
      updateSaveScriptButton();
      if (!silent) setStatus('script enregistré : ' + name, 'ok');
      return true;
    }).catch(function (error) {
      setStatus('enregistrement impossible : ' + error.message, 'bad');
      throw error;
    });
  }

  function openNismaInEditor(name, text) {
    var projectKey = currentProject;
    bindEditorFile(projectKey, name);
    loadSourceText(text, 'projet : ' + name);
    activateFileTab('editor');
  }

  function fileViewerKind(name, kind) {
    var ext = (name.match(/\.[A-Za-z0-9]+$/) || [''])[0].toLowerCase();
    var type = fileTypeForName(name);
    if (type) {
      var declared = (type.kind || '').toLowerCase();
      if (declared === 'image') return 'image';
      if (declared === 'pdf') return 'pdf';
      if (declared === 'script') return 'script';
    }
    if (ext === '.png' || ext === '.jpg' || ext === '.jpeg' || ext === '.gif' || ext === '.svg' || ext === '.webp') return 'image';
    if (ext === '.pdf') return 'pdf';
    if (ext === '.ni') return 'script';
    if (kind === 'script') return 'script';
    return 'text';
  }

  function markProjectFileActive() {
    var buttons = document.querySelectorAll('#project-files .project-file');
    for (var i = 0; i < buttons.length; i++) {
      buttons[i].classList.toggle('active', buttons[i].getAttribute('data-file-name') === projectOpened);
    }
  }

  var tooltipTimer = null;
  var tooltipToken = 0;

  function pseudoFileTitle(name) {
    return String(name || '').replace(/\.(paul|xml)$/i, '').replace(/_/g, ' ') || name;
  }

  function hideProjectTooltip() {
    if (tooltipTimer) { clearTimeout(tooltipTimer); tooltipTimer = null; }
    tooltipToken++;
    var tooltip = document.getElementById('project-tooltip');
    if (tooltip) {
      tooltip.hidden = true;
      tooltip.innerHTML = '';
    }
  }

  function clearProjectViewer() { hideProjectTooltip(); }

  function positionProjectTooltip(button) {
    var tooltip = document.getElementById('project-tooltip');
    if (!tooltip || !button) return;
    var rect = button.getBoundingClientRect();
    var width = 420;
    var left = rect.left - width - 10;
    if (left < 8) left = Math.max(8, Math.min(window.innerWidth - width - 8, rect.right + 10));
    var top = Math.max(8, Math.min(window.innerHeight - 430, rect.top));
    tooltip.style.left = left + 'px';
    tooltip.style.top = top + 'px';
  }

  function scheduleProjectTooltip(button, file) {
    hideProjectTooltip();
    tooltipTimer = setTimeout(function () {
      tooltipTimer = null;
      showProjectTooltip(button, file);
    }, 1000);
  }

  function showProjectTooltip(button, file) {
    var tooltip = document.getElementById('project-tooltip');
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!tooltip || !project) return;
    var name = file.name;
    var token = ++tooltipToken;
    tooltip.innerHTML = '<p class="empty">lecture…</p>';
    tooltip.hidden = false;
    positionProjectTooltip(button);
    var url = projectUrl(project.id, name);
    if (project.local && !url) {
      tooltip.innerHTML = '<p class="empty">aperçu indisponible (dossier non chargé).</p>';
      return;
    }
    var kind = fileViewerKind(name, file.kind || '');
    if (kind === 'image') {
      tooltip.innerHTML = '';
      var img = document.createElement('img');
      img.className = 'project-tooltip-image';
      img.alt = name;
      img.src = url;
      img.addEventListener('error', function () {
        if (token === tooltipToken) tooltip.innerHTML = '<p class="empty">image illisible.</p>';
      });
      tooltip.appendChild(img);
      return;
    }
    if (kind === 'pdf') {
      tooltip.innerHTML = '';
      var frame = document.createElement('iframe');
      frame.className = 'project-tooltip-pdf';
      frame.title = name;
      frame.src = url;
      tooltip.appendChild(frame);
      return;
    }
    fetch(url).then(function (response) { return response.text(); }).then(function (text) {
      if (token !== tooltipToken) return;
      tooltip.innerHTML = '';
      if (isMarkdownFile(name)) {
        renderMarkdownPreview(tooltip, text, project);
        var md = tooltip.querySelector('.project-markdown');
        if (md) md.classList.add('project-tooltip-markdown');
        return;
      }
      var lang = languageFor(name, '');
      var pre = document.createElement('pre');
      pre.className = 'project-text code-view project-tooltip-text';
      pre.setAttribute('data-lang', lang);
      pre.innerHTML = highlightCode(text, lang);
      tooltip.appendChild(pre);
    }).catch(function () {
      if (token === tooltipToken) tooltip.innerHTML = '<p class="empty">fichier illisible.</p>';
    });
  }

  // Simple clic sur un fichier : ouverture directe dans un onglet (édition si éditable,
  // visualisation sinon). La miniature n'est plus affichée en permanence : elle apparaît en
  // infobulle après une seconde de survol.
  function openProjectFile(name) {
    openFileTab(name);
  }

  // ---------------------------------------------------------------- onglets de fichiers (fenêtre de gauche)

  var openFileTabs = {};   // key -> { key, name, button, pane }

  function fileTabKey(name) {
    return (currentProject || '') + '::' + name;
  }

  function activateFileTab(key) {
    var buttons = document.querySelectorAll('#file-tabs .file-tab');
    for (var i = 0; i < buttons.length; i++) {
      var active = buttons[i].getAttribute('data-file-tab') === key;
      buttons[i].classList.toggle('active', active);
      buttons[i].setAttribute('aria-selected', active ? 'true' : 'false');
    }
    var panes = document.querySelectorAll('#file-panes .file-pane');
    for (var j = 0; j < panes.length; j++) {
      panes[j].classList.toggle('active', panes[j].getAttribute('data-file-pane') === key);
    }
    if (key === 'editor') syncScroll();
  }

  function closeFileTab(key) {
    if (key === 'editor') return;
    var tab = openFileTabs[key];
    if (!tab) return;
    var wasActive = tab.pane.classList.contains('active');
    if (tab.button.parentNode) tab.button.parentNode.removeChild(tab.button);
    if (tab.pane.parentNode) tab.pane.parentNode.removeChild(tab.pane);
    delete openFileTabs[key];
    if (wasActive) activateFileTab('editor');
  }

  function closeProjectFileTabs() {
    Object.keys(openFileTabs).forEach(function (key) { closeFileTab(key); });
    activateFileTab('editor');
  }

  function renderFileTab(key, name) {
    var tab = openFileTabs[key];
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!tab || !project) return;
    var pane = tab.pane;
    pane.innerHTML = '';
    var head = document.createElement('div');
    head.className = 'file-pane-head';
    head.textContent = name;
    pane.appendChild(head);
    var url = projectUrl(project.id, name);
    if (project.local && !url) {
      pane.innerHTML = '<p class="empty">fichier indisponible.</p>';
      return;
    }
    var kind = fileViewerKind(name, '');
    if (kind === 'image') {
      var img = document.createElement('img');
      img.className = 'file-image';
      img.alt = name;
      img.src = url;
      pane.appendChild(img);
      return;
    }
    if (kind === 'pdf') {
      var frame = document.createElement('iframe');
      frame.className = 'file-pdf';
      frame.title = name;
      frame.src = url;
      pane.appendChild(frame);
      return;
    }
    var body = document.createElement('div');
    body.className = 'file-pane-body';
    body.innerHTML = '<p class="empty">lecture…</p>';
    pane.appendChild(body);
    fetch(url).then(function (response) { return response.text(); }).then(function (text) {
      if (!body.parentNode) return;
      body.innerHTML = '';
      var editable = isEditableFile(name) && !isLinkedFile(project, name);
      if (isMarkdownFile(name)) {
        if (editable) { renderMarkdownEditor(body, text, project, name, key); return; }
        var mdPreview = document.createElement('div');
        mdPreview.className = 'project-markdown';
        body.appendChild(mdPreview);
        renderMarkdownPreview(mdPreview, text, project);
        return;
      }
      var lang = languageFor(name, '');
      if (editable) {
        renderTextEditor(body, text, project, name, key, lang);
        return;
      }
      var pre = document.createElement('pre');
      pre.className = 'file-text code-view';
      pre.setAttribute('data-lang', lang);
      pre.innerHTML = highlightCode(text, lang);
      body.appendChild(pre);
    }).catch(function () {
      body.innerHTML = '<p class="empty">fichier illisible.</p>';
    });
  }

  // Double-clic dans l'explorateur : ouvre le fichier dans un onglet fermable de la fenêtre de gauche.
  function openFileTab(name) {
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!project) { setStatus('aucun projet PAUL ouvert', 'bad'); return; }
    projectOpened = name;
    markProjectFileActive();
    if (/\.ni$/i.test(name) && !isLinkedFile(project, name)) {
      if (editorBinding && editorBinding.projectKey === (currentProject || '') && editorBinding.name === name) {
        activateFileTab('editor');
        return;
      }
      var niUrl = projectUrl(project.id, name);
      if (project.local && !niUrl) { setStatus('ouvrez le dossier du projet pour lire ' + name, 'bad'); return; }
      fetch(niUrl).then(function (response) { return response.text(); }).then(function (text) {
        projectOpened = name;
        markProjectFileActive();
        openNismaInEditor(name, text);
      }).catch(function () { setStatus('fichier illisible : ' + name, 'bad'); });
      return;
    }
    var key = fileTabKey(name);
    if (openFileTabs[key]) { activateFileTab(key); return; }
    var tabsBar = document.getElementById('file-tabs');
    var panes = document.getElementById('file-panes');
    if (!tabsBar || !panes) return;
    var button = document.createElement('div');
    button.className = 'file-tab';
    button.setAttribute('data-file-tab', key);
    button.setAttribute('role', 'tab');
    button.tabIndex = 0;
    button.title = name;
    var label = document.createElement('span');
    label.textContent = name;
    button.appendChild(label);
    var close = document.createElement('button');
    close.type = 'button';
    close.className = 'file-tab-close';
    close.title = 'Fermer l\'onglet';
    close.setAttribute('aria-label', 'Fermer ' + name);
    close.textContent = '×';
    close.addEventListener('click', function (event) { event.stopPropagation(); closeFileTab(key); });
    button.appendChild(close);
    button.addEventListener('click', function () { activateFileTab(key); });
    button.addEventListener('keydown', function (event) {
      if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); activateFileTab(key); }
    });
    tabsBar.appendChild(button);
    var pane = document.createElement('div');
    pane.className = 'file-pane viewer';
    pane.setAttribute('data-file-pane', key);
    pane.setAttribute('role', 'tabpanel');
    panes.appendChild(pane);
    openFileTabs[key] = { key: key, name: name, button: button, pane: pane };
    activateFileTab(key);
    renderFileTab(key, name);
  }

  // Visualisation Markdown : mode « visualisation » (HTML rendu, images, mermaid) ou « édition »
  // (source dans un <pre>). Le séparateur est un simple interrupteur à deux boutons.
  var mermaidLoading = null;

  function ensureMermaid() {
    if (window.mermaid) return Promise.resolve(window.mermaid);
    if (mermaidLoading) return mermaidLoading;
    mermaidLoading = new Promise(function (resolve, reject) {
      var script = document.createElement('script');
      script.src = 'vendor/mermaid.min.js';
      script.onload = function () {
        window.mermaid.initialize({ startOnLoad: false, securityLevel: 'loose', theme: 'default' });
        resolve(window.mermaid);
      };
      script.onerror = function () { mermaidLoading = null; reject(new Error('mermaid absent')); };
      document.head.appendChild(script);
    });
    return mermaidLoading;
  }

  function renderMermaidDiagrams(root) {
    var blocks = Array.prototype.slice.call(root.querySelectorAll('pre.mermaid'));
    if (!blocks.length) return;
    ensureMermaid().then(function (mermaid) {
      mermaid.run({ nodes: blocks }).catch(function () { /* diagramme invalide : le source reste lisible */ });
    }).catch(function () {
      blocks.forEach(function (block) { block.className = 'mermaid-source'; });
    });
  }

  function markdownInline(source, project) {
    var html = escapeHtml(source);
    html = html.replace(/`([^`]+)`/g, '<code>$1</code>');
    html = html.replace(/!\[([^\]]*)\]\(([^)\s]+)\)/g, function (match, alt, src) {
      var resolved = src;
      if (!/^(https?:|data:|\/)/.test(src)) {
        var base = src.split('/').pop();
        var known = (project && project.files || []).some(function (f) { return f.name === base; });
        if (known) resolved = projectUrl(project.id, base);
      }
      return '<img alt="' + alt + '" src="' + resolved + '">';
    });
    html = html.replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, function (match, label, href) {
      if (!/^(https?:|mailto:|#)/.test(href)) return label;
      return '<a href="' + href + '" target="_blank" rel="noopener">' + label + '</a>';
    });
    html = html.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
    html = html.replace(/(^|[^*])\*([^*\n]+)\*/g, '$1<em>$2</em>');
    return html;
  }

  function renderMarkdown(text, project) {
    var lines = text.replace(/\r\n?/g, '\n').split('\n');
    var out = [];
    var i = 0;
    var list = null;          // 'ul' | 'ol' | null
    function closeList() { if (list) { out.push('</' + list + '>'); list = null; } }
    while (i < lines.length) {
      var line = lines[i];
      var fence = line.match(/^\s*(```|~~~)\s*([A-Za-z0-9_+-]*)/);
      if (fence) {
        closeList();
        var marker = fence[1];
        var language = (fence[2] || '').toLowerCase();
        var code = [];
        i += 1;
        while (i < lines.length && lines[i].trim().indexOf(marker) !== 0) { code.push(lines[i]); i += 1; }
        i += 1;
        if (language === 'mermaid') {
          out.push('<pre class="mermaid">' + escapeHtml(code.join('\n')) + '</pre>');
        } else {
          out.push('<pre class="md-code"><code>' + escapeHtml(code.join('\n')) + '</code></pre>');
        }
        continue;
      }
      var heading = line.match(/^(#{1,6})\s+(.*)$/);
      if (heading) {
        closeList();
        out.push('<h' + heading[1].length + '>' + markdownInline(heading[2], project) + '</h' + heading[1].length + '>');
        i += 1;
        continue;
      }
      if (/^\s*([-*_])\1{2,}\s*$/.test(line)) { closeList(); out.push('<hr>'); i += 1; continue; }
      if (/^\s*>/.test(line)) {
        closeList();
        var quote = [];
        while (i < lines.length && /^\s*>/.test(lines[i])) { quote.push(lines[i].replace(/^\s*>\s?/, '')); i += 1; }
        out.push('<blockquote>' + markdownInline(quote.join(' '), project) + '</blockquote>');
        continue;
      }
      // tableau : ligne | ... | suivie d'une ligne de séparateurs |---|---|
      if (/^\s*\|/.test(line) && i + 1 < lines.length && /^\s*\|?[\s:|-]+\|/.test(lines[i + 1]) && /-/.test(lines[i + 1])) {
        closeList();
        var cells = function (row) {
          return row.trim().replace(/^\|/, '').replace(/\|$/, '').split('|').map(function (c) { return c.trim(); });
        };
        var head = cells(line);
        i += 2;
        var body = [];
        while (i < lines.length && /^\s*\|/.test(lines[i])) { body.push(cells(lines[i])); i += 1; }
        var table = ['<table><thead><tr>'];
        head.forEach(function (c) { table.push('<th>' + markdownInline(c, project) + '</th>'); });
        table.push('</tr></thead><tbody>');
        body.forEach(function (row) {
          table.push('<tr>');
          row.forEach(function (c) { table.push('<td>' + markdownInline(c, project) + '</td>'); });
          table.push('</tr>');
        });
        table.push('</tbody></table>');
        out.push(table.join(''));
        continue;
      }
      var item = line.match(/^\s*([-*+]|\d+\.)\s+(.*)$/);
      if (item) {
        var order = /\d+\./.test(item[1]) ? 'ol' : 'ul';
        if (list !== order) { closeList(); out.push('<' + order + '>'); list = order; }
        out.push('<li>' + markdownInline(item[2], project) + '</li>');
        i += 1;
        continue;
      }
      if (!line.trim()) { closeList(); i += 1; continue; }
      closeList();
      var paragraph = [line];
      i += 1;
      while (i < lines.length && lines[i].trim() && !/^(#{1,6}\s|\s*(```|~~~)|\s*([-*+]|\d+\.)\s|\s*>|\s*\|)/.test(lines[i])) {
        paragraph.push(lines[i]); i += 1;
      }
      out.push('<p>' + markdownInline(paragraph.join(' '), project) + '</p>');
    }
    closeList();
    return out.join('\n');
  }

  window.__renderMarkdown = function (text, project) { return renderMarkdown(text, project); };

  function renderMarkdownPreview(container, text, project) {
    var div = document.createElement('div');
    div.className = 'project-markdown';
    div.innerHTML = renderMarkdown(text, project);
    container.appendChild(div);
    renderMermaidDiagrams(div);
  }

  // ---------------------------------------------------------------- éditeurs de fichiers texte

  function uploadFileToProject(project, file) {
    var mode = writableMode(project);
    if (!mode) return Promise.reject(new Error('ajout indisponible hors version locale'));
    // Réutiliser un fichier déjà déclaré dans le projet (la même image peut être insérée
    // plusieurs fois dans un Markdown sans être renvoyée ni refusée comme doublon).
    if ((project.files || []).some(function (f) { return f.name === file.name; }))
      return Promise.resolve(file.name);
    var form = new FormData();
    form.append('file', file, file.name);
    var url = mode === 'home'
      ? 'api/home/file?path=' + encodeURIComponent(project.homePath || '')
      : 'api/project/' + encodeURIComponent(project.id) + '/file';
    return fetch(url, { method: 'POST', body: form }).then(function (response) {
      return response.text().then(function (text) {
        var data = null;
        if (text) { try { data = JSON.parse(text); } catch (error) { data = null; } }
        return { status: response.status, data: data };
      });
    }).then(function (result) {
      if (result.status === 409 && result.data && /déjà présent/.test(result.data.error || ''))
        return refreshProjectView(project).then(function () { return file.name; });
      if (result.status !== 200 && result.status !== 201)
        throw new Error((result.data && result.data.error) || 'ajout refusé');
      return refreshProjectView(project).then(function () {
        var fresh = currentProject ? projectInfo[currentProject] : null;
        if (fresh && fresh !== project) {
          // projet serveur : loadProjects() remplace projectInfo ; garder la référence de
          // l'éditeur à jour pour que l'image soit résolue dans le rendu et le Markdown.
          project.files = (fresh.files || []).slice();
          project.directories = (fresh.directories || []).slice();
          project.links = (fresh.links || []).slice();
        }
        if (!(project.files || []).some(function (f) { return f.name === file.name; }))
          project.files = (project.files || []).concat([{ name: file.name, kind: 'image', size: file.size || 0 }]);
        return file.name;
      });
    });
  }

  function imageSrcToProjectName(src, project) {
    if (!project) return src;
    var files = project.files || [];
    for (var i = 0; i < files.length; i++) {
      if (projectUrl(project.id, files[i].name) === src) return files[i].name;
    }
    try {
      var q = src.indexOf('?');
      if (q >= 0) {
        var params = new URLSearchParams(src.slice(q + 1));
        if (params.get('name')) return params.get('name');
      }
      var path = src.split('#')[0].split('?')[0];
      return decodeURIComponent(path.substring(path.lastIndexOf('/') + 1));
    } catch (error) { return src; }
  }

  function inlineMarkdown(node, project) {
    var out = '';
    node.childNodes.forEach(function (child) {
      if (child.nodeType === 3) { out += child.nodeValue; return; }
      if (child.nodeType !== 1) return;
      var tag = child.tagName.toLowerCase();
      if (tag === 'strong' || tag === 'b') out += '**' + inlineMarkdown(child, project) + '**';
      else if (tag === 'em' || tag === 'i') out += '*' + inlineMarkdown(child, project) + '*';
      else if (tag === 'code') out += '`' + child.textContent + '`';
      else if (tag === 'a') out += '[' + inlineMarkdown(child, project) + '](' + (child.getAttribute('href') || '') + ')';
      else if (tag === 'img') out += '![' + (child.getAttribute('alt') || '') + '](' + imageSrcToProjectName(child.getAttribute('src') || '', project) + ')';
      else if (tag === 'br') out += '  \n';
      else out += inlineMarkdown(child, project);
    });
    return out;
  }

  function wysiwygToMarkdown(root, project) {
    var blocks = [];
    function blockText(node) {
      var tag = (node.tagName || '').toLowerCase();
      if (/^h[1-6]$/.test(tag)) {
        blocks.push('#'.repeat(parseInt(tag.charAt(1), 10)) + ' ' + inlineMarkdown(node, project).trim());
        return;
      }
      if (tag === 'p' || tag === 'div') {
        var inner = inlineMarkdown(node, project).trim();
        if (inner) blocks.push(inner);
        return;
      }
      if (tag === 'ul' || tag === 'ol') {
        var lines = [];
        var index = 1;
        node.querySelectorAll(':scope > li').forEach(function (li) {
          lines.push((tag === 'ol' ? (index++) + '. ' : '- ') + inlineMarkdown(li, project).trim());
        });
        if (lines.length) blocks.push(lines.join('\n'));
        return;
      }
      if (tag === 'blockquote') {
        var text = inlineMarkdown(node, project).trim().split('\n').map(function (line) { return '> ' + line; }).join('\n');
        if (text) blocks.push(text);
        return;
      }
      if (tag === 'pre') {
        blocks.push('```\n' + node.textContent + '\n```');
        return;
      }
      if (tag === 'hr') { blocks.push('---'); return; }
      if (tag === 'img') {
        blocks.push('![' + (node.getAttribute('alt') || '') + '](' + imageSrcToProjectName(node.getAttribute('src') || '', project) + ')');
        return;
      }
      if (tag === 'table') {
        var rows = [];
        node.querySelectorAll('tr').forEach(function (tr) {
          var cells = [];
          tr.querySelectorAll('th,td').forEach(function (cell) { cells.push(inlineMarkdown(cell, project).trim().replace(/\|/g, '\\|')); });
          rows.push('| ' + cells.join(' | ') + ' |');
          if (rows.length === 1) rows.push('| ' + cells.map(function () { return '---'; }).join(' | ') + ' |');
        });
        if (rows.length) blocks.push(rows.join('\n'));
        return;
      }
      var text = inlineMarkdown(node, project).trim();
      if (text) blocks.push(text);
    }
    root.childNodes.forEach(function (child) {
      if (child.nodeType === 3) {
        var text = child.nodeValue.trim();
        if (text) blocks.push(text);
      } else if (child.nodeType === 1) blockText(child);
    });
    return blocks.join('\n\n').replace(/\n{3,}/g, '\n\n').replace(/[ \t]+$/gm, '').replace(/\s+$/, '') + '\n';
  }

  function renderTextEditor(container, text, project, name, key, language) {
    var wrap = document.createElement('div');
    wrap.className = 'file-pane-edit';
    var bar = document.createElement('div');
    bar.className = 'md-mode';
    var title = document.createElement('span');
    title.className = 'file-pane-head';
    title.style.margin = '0';
    title.textContent = 'Édition · ' + name;
    bar.appendChild(title);
    var saveButton = document.createElement('button');
    saveButton.type = 'button';
    saveButton.textContent = 'Enregistrer';
    saveButton.className = 'md-save-button';
    var stateEl = document.createElement('span');
    stateEl.className = 'md-save-state';
    bar.appendChild(saveButton);
    bar.appendChild(stateEl);
    wrap.appendChild(bar);
    var body = document.createElement('div');
    body.className = 'file-pane-body';
    wrap.appendChild(body);
    container.appendChild(wrap);

    var currentText = text;
    var savedText = text;
    var host = document.createElement('div');
    host.className = 'code-editor';
    var highlightPre = document.createElement('pre');
    highlightPre.className = 'code-highlight';
    highlightPre.setAttribute('aria-hidden', 'true');
    var textarea = document.createElement('textarea');
    textarea.className = 'code-input';
    textarea.spellcheck = false;
    textarea.value = currentText;
    textarea.setAttribute('aria-label', 'Éditeur de ' + name);
    host.appendChild(highlightPre);
    host.appendChild(textarea);
    body.appendChild(host);

    function writable() { return !!writableMode(project) && !isLinkedFile(project, name); }
    function renderHighlight() { highlightPre.innerHTML = highlightCode(currentText, language); }
    function updateState(message, kind) {
      var dirty = currentText !== savedText;
      saveButton.hidden = !writable();
      saveButton.disabled = !writable() || !dirty;
      if (message) { stateEl.textContent = message; stateEl.className = 'md-save-state ' + (kind || ''); return; }
      if (!writable()) stateEl.textContent = isLinkedFile(project, name) ? 'lien symbolique : lecture seule' : 'enregistrement indisponible hors version locale';
      else stateEl.textContent = dirty ? 'modifié (non enregistré)' : 'enregistré';
    }
    function save() {
      if (!writable()) { updateState('enregistrement indisponible hors version locale'); return; }
      if (currentText === savedText) { updateState('déjà enregistré'); return; }
      var content = currentText;
      saveTextFile(project, name, content).then(function () {
        savedText = content;
        updateState('enregistré');
        setStatus('fichier enregistré : ' + name, 'ok');
      }).catch(function (error) {
        updateState('échec : ' + error.message);
        setStatus('enregistrement impossible : ' + error.message, 'bad');
      });
    }
    textarea.addEventListener('input', function () {
      currentText = textarea.value;
      renderHighlight();
      updateState();
    });
    textarea.addEventListener('scroll', function () {
      highlightPre.scrollTop = textarea.scrollTop;
      highlightPre.scrollLeft = textarea.scrollLeft;
    });
    textarea.addEventListener('keydown', function (event) {
      if ((event.ctrlKey || event.metaKey) && (event.key === 's' || event.key === 'S')) {
        event.preventDefault();
        save();
      }
    });
    saveButton.addEventListener('click', save);
    renderHighlight();
    updateState();
  }

  // Onglet Markdown : bascule visible Markdown (code) / WYSIWYG (contenu éditable
  // avec barre d'outils : titres, gras/italique, listes, citation, code, lien, image, hr).
  function renderMarkdownEditor(container, text, project, name, key) {
    var wrap = document.createElement('div');
    wrap.className = 'file-pane-edit';
    var bar = document.createElement('div');
    bar.className = 'md-mode';
    var toggleLabel = document.createElement('label');
    toggleLabel.className = 'md-switch';
    toggleLabel.title = 'Basculer entre le code Markdown et l\'éditeur WYSIWYG';
    var toggle = document.createElement('input');
    toggle.type = 'checkbox';
    toggle.className = 'md-wysiwyg-toggle';
    toggle.addEventListener('change', function () {
      if (toggle.checked) showWysiwyg(); else showMarkdownCode();
    });
    var toggleText = document.createElement('span');
    toggleText.textContent = 'WYSIWYG';
    var toggleText2 = document.createElement('span');
    toggleText2.textContent = '(code si décoché)';
    toggleText2.style.fontWeight = '400';
    toggleText2.style.fontSize = '0.72rem';
    toggleText2.style.color = 'var(--dim)';
    toggleLabel.appendChild(toggle);
    toggleLabel.appendChild(toggleText);
    toggleLabel.appendChild(toggleText2);
    var saveButton = document.createElement('button');
    saveButton.type = 'button';
    saveButton.textContent = 'Enregistrer';
    saveButton.className = 'md-save-button';
    var stateEl = document.createElement('span');
    stateEl.className = 'md-save-state';
    bar.appendChild(toggleLabel);
    bar.appendChild(saveButton);
    bar.appendChild(stateEl);
    wrap.appendChild(bar);

    var toolbar = document.createElement('div');
    toolbar.className = 'md-toolbar';
    toolbar.hidden = true;
    wrap.appendChild(toolbar);

    var body = document.createElement('div');
    body.className = 'file-pane-body';
    wrap.appendChild(body);
    container.appendChild(wrap);

    var currentText = text;
    var savedText = text;
    var wysiwygActive = false;
    var modeInitialised = false;
    var editorHost = null;
    var textarea = null;
    var highlightPre = null;
    var wysiwygDiv = null;

    function writable() { return !!writableMode(project) && !isLinkedFile(project, name); }
    function updateState(message, kind) {
      var dirty = currentText !== savedText;
      saveButton.hidden = !writable();
      saveButton.disabled = !writable() || !dirty;
      if (message) { stateEl.textContent = message; stateEl.className = 'md-save-state ' + (kind || ''); return; }
      if (!writable()) stateEl.textContent = isLinkedFile(project, name) ? 'lien symbolique : lecture seule' : 'enregistrement indisponible hors version locale';
      else stateEl.textContent = dirty ? 'modifié (non enregistré)' : 'enregistré';
    }
    function renderHighlight() {
      if (highlightPre) highlightPre.innerHTML = highlightCode(currentText, 'markdown');
    }
    function ensureEditor() {
      if (editorHost) return;
      editorHost = document.createElement('div');
      editorHost.className = 'code-editor';
      highlightPre = document.createElement('pre');
      highlightPre.className = 'code-highlight';
      highlightPre.setAttribute('aria-hidden', 'true');
      textarea = document.createElement('textarea');
      textarea.className = 'code-input';
      textarea.spellcheck = false;
      textarea.setAttribute('aria-label', 'Source Markdown de ' + name);
      textarea.addEventListener('input', function () {
        currentText = textarea.value;
        renderHighlight();
        updateState();
      });
      textarea.addEventListener('scroll', function () {
        highlightPre.scrollTop = textarea.scrollTop;
        highlightPre.scrollLeft = textarea.scrollLeft;
      });
      textarea.addEventListener('keydown', function (event) {
        if ((event.ctrlKey || event.metaKey) && (event.key === 's' || event.key === 'S')) {
          event.preventDefault();
          save();
        }
      });
      editorHost.appendChild(highlightPre);
      editorHost.appendChild(textarea);
      renderHighlight();
    }

    function updateToolbarState() {
      if (!toolbar) return;
      toolbar.querySelectorAll('button[data-cmd]').forEach(function (button) {
        var cmd = button.getAttribute('data-cmd');
        try { button.classList.toggle('active', document.queryCommandState && document.queryCommandState(cmd)); }
        catch (error) { /* ignore */ }
      });
    }
    function toolbarButton(label, title, handler) {
      var button = document.createElement('button');
      button.type = 'button';
      button.textContent = label;
      button.title = title;
      button.addEventListener('mousedown', function (event) { event.preventDefault(); });
      button.addEventListener('click', function () { handler(button); });
      toolbar.appendChild(button);
      return button;
    }
    function exec(command, value) {
      try { document.execCommand(command, false, value); } catch (error) { /* ignore */ }
      if (wysiwygDiv) {
        currentText = wysiwygToMarkdown(wysiwygDiv, project);
        updateState();
        wysiwygDiv.focus();
      }
    }

    function ensureWysiwyg() {
      if (wysiwygDiv) return;
      wysiwygDiv = document.createElement('div');
      wysiwygDiv.className = 'wysiwyg';
      wysiwygDiv.contentEditable = 'true';
      wysiwygDiv.spellcheck = false;
      wysiwygDiv.setAttribute('aria-label', 'Éditeur WYSIWYG de ' + name);
      wysiwygDiv.addEventListener('input', function () {
        currentText = wysiwygToMarkdown(wysiwygDiv, project);
        updateState();
      });
      wysiwygDiv.addEventListener('keyup', updateToolbarState);
      wysiwygDiv.addEventListener('mouseup', updateToolbarState);
    }
    function showMarkdownCode() {
      if (!wysiwygActive && modeInitialised) return;
      if (wysiwygActive && wysiwygDiv) currentText = wysiwygToMarkdown(wysiwygDiv, project);
      wysiwygActive = false;
      modeInitialised = true;
      toggle.checked = false;
      toolbar.hidden = true;
      body.innerHTML = '';
      ensureEditor();
      textarea.value = currentText;
      body.appendChild(editorHost);
      renderHighlight();
      updateState();
    }
    function showWysiwyg() {
      wysiwygActive = true;
      modeInitialised = true;
      toggle.checked = true;
      toolbar.hidden = false;
      body.innerHTML = '';
      ensureWysiwyg();
      wysiwygDiv.innerHTML = renderMarkdown(currentText, project);
      body.appendChild(wysiwygDiv);
      wysiwygDiv.focus();
      updateState();
    }
    function save() {
      if (!writable()) { updateState('enregistrement indisponible hors version locale'); return; }
      if (wysiwygActive && wysiwygDiv) currentText = wysiwygToMarkdown(wysiwygDiv, project);
      if (currentText === savedText) { updateState('déjà enregistré'); return; }
      var content = currentText;
      saveTextFile(project, name, content).then(function () {
        savedText = content;
        updateState('enregistré');
        setStatus('fichier enregistré : ' + name, 'ok');
      }).catch(function (error) {
        updateState('échec : ' + error.message);
        setStatus('enregistrement impossible : ' + error.message, 'bad');
      });
    }

    toolbarButton('H1', 'Titre de niveau 1', function () { exec('formatBlock', '<h1>'); });
    toolbarButton('H2', 'Titre de niveau 2', function () { exec('formatBlock', '<h2>'); });
    toolbarButton('H3', 'Titre de niveau 3', function () { exec('formatBlock', '<h3>'); });
    toolbarButton('¶', 'Paragraphe normal', function () { exec('formatBlock', '<p>'); });
    var boldButton = toolbarButton('G', 'Gras (sélection)', function () { exec('bold'); });
    boldButton.setAttribute('data-cmd', 'bold');
    boldButton.style.fontWeight = '700';
    var italicButton = toolbarButton('I', 'Italique (sélection)', function () { exec('italic'); });
    italicButton.setAttribute('data-cmd', 'italic');
    italicButton.style.fontStyle = 'italic';
    toolbarButton('• Liste', 'Liste à puces', function () { exec('insertUnorderedList'); });
    toolbarButton('1. Liste', 'Liste numérotée', function () { exec('insertOrderedList'); });
    toolbarButton('Citation', 'Citation', function () { exec('formatBlock', '<blockquote>'); });
    toolbarButton('Code', 'Bloc de code', function () { exec('formatBlock', '<pre>'); });
    toolbarButton('Lien', 'Insérer un lien', function () {
      var url = window.prompt('URL du lien :', 'https://');
      if (url) exec('createLink', url);
    });
    toolbarButton('Image', 'Insérer une image (envoyée au projet) ou une URL', function () {
      var projectNow = currentProject ? projectInfo[currentProject] : null;
      if (!projectNow || !writableMode(projectNow)) {
        var url = window.prompt('URL de l\'image :', 'https://');
        if (url) exec('insertImage', url);
        return;
      }
      // Le sélecteur de fichier déplace le focus : mémoriser la selection dans le WYSIWYG
      // pour insérer l'image exactement à l'endroit du curseur après l'envoi.
      var savedRange = null;
      try {
        var currentSelection = window.getSelection();
        if (currentSelection && currentSelection.rangeCount &&
            wysiwygDiv && wysiwygDiv.contains(currentSelection.anchorNode))
          savedRange = currentSelection.getRangeAt(0).cloneRange();
      } catch (error) { savedRange = null; }
      var input = document.createElement('input');
      input.type = 'file';
      input.accept = 'image/*';
      input.addEventListener('change', function () {
        var file = input.files && input.files[0];
        if (!file) return;
        uploadFileToProject(projectNow, file).then(function (uploadedName) {
          var imageUrl = projectUrl(projectNow.id, uploadedName);
          var insertOk = false;
          try {
            if (savedRange && wysiwygDiv && wysiwygDiv.contains(savedRange.startContainer)) {
              wysiwygDiv.focus();
              var selection = window.getSelection();
              selection.removeAllRanges();
              selection.addRange(savedRange);
              var img = document.createElement('img');
              img.setAttribute('src', imageUrl);
              img.setAttribute('alt', uploadedName.replace(/\.[^.]+$/, ''));
              img.setAttribute('data-project-image', uploadedName);
              savedRange.deleteContents();
              savedRange.insertNode(img);
              var caret = document.createRange();
              caret.setStartAfter(img);
              caret.collapse(true);
              selection.removeAllRanges();
              selection.addRange(caret);
              insertOk = true;
            }
          } catch (error) { insertOk = false; }
          if (!insertOk) {
            try { wysiwygDiv.focus(); document.execCommand('insertImage', false, imageUrl); insertOk = true; }
            catch (error) { insertOk = false; }
          }
          if (!insertOk) { setStatus('image ajoutée au projet mais insertion impossible dans l’éditeur', 'bad'); return; }
          currentText = wysiwygToMarkdown(wysiwygDiv, projectNow);
          updateState();
          setStatus('image ajoutée au projet et insérée : ' + uploadedName, 'ok');
        }).catch(function (error) { setStatus('image non ajoutée : ' + error.message, 'bad'); });
      });
      input.click();
    });
    toolbarButton('—', 'Ligne horizontale', function () { exec('insertHorizontalRule'); });

    saveButton.addEventListener('click', save);
    updateState();
    showMarkdownCode();
  }

  function parseProjectXml(text) {
    try {
      var doc = new DOMParser().parseFromString(text, 'application/xml');
      var root = doc.documentElement;
      if (!root || root.nodeName !== 'project') return null;
      var files = [];
      var list = root.getElementsByTagName('file');
      for (var i = 0; i < list.length; i++) {
        files.push({ name: list[i].getAttribute('name') || '', kind: list[i].getAttribute('kind') || 'resource' });
      }
      var description = root.getElementsByTagName('description')[0];
      return {
        id: root.getAttribute('id') || '',
        title: root.getAttribute('title') || root.getAttribute('id') || '',
        description: description ? description.textContent.replace(/\s+/g, ' ').trim() : '',
        script: root.getAttribute('script') || '',
        files: files
      };
    } catch (error) { return null; }
  }

  // Ouvre un dossier de projet PAUL choisi dans le navigateur : l'explorateur liste tous les
  // fichiers et l'onglet Projet les lit (URLs blob), comme pour un projet du serveur.
  function openProjectFolder(fileList) {
    var files = Array.prototype.slice.call(fileList);
    if (!files.length) return;
    var descriptor = null;
    for (var i = 0; i < files.length; i++) {
      var path = files[i].webkitRelativePath || files[i].name;
      var rootName = path.split('/')[0];
      if (/\.(paul|xml)$/i.test(files[i].name) && files[i].name.replace(/\.(paul|xml)$/i, '') === rootName) { descriptor = files[i]; break; }
    }
    if (!descriptor) {
      for (var j = 0; j < files.length; j++) if (/\.paul$/i.test(files[j].name)) { descriptor = files[j]; break; }
      if (!descriptor) for (var k = 0; k < files.length; k++) if (/\.xml$/i.test(files[k].name)) { descriptor = files[k]; break; }
    }
    if (!descriptor) { setStatus('aucun descripteur <Projet>.paul dans ce dossier', 'bad'); return; }
    var reader = new FileReader();
    reader.onload = function () {
      var meta = parseProjectXml(String(reader.result || ''));
      if (!meta) { setStatus('descripteur de projet illisible', 'bad'); return; }
      var key = 'local:' + meta.id;
      var present = {};
      var urls = {};
      files.forEach(function (file) {
        var name = (file.webkitRelativePath || file.name).split('/').pop();
        present[name] = file;
        urls[name] = URL.createObjectURL(file);
      });
      localProjects[key] = urls;
      var listed = [];
      meta.files.forEach(function (item) {
        if (present[item.name]) listed.push({ name: item.name, kind: item.kind, size: present[item.name].size });
      });
      Object.keys(present).forEach(function (name) {
        if (listed.some(function (item) { return item.name === name; })) return;
        listed.push({ name: name, kind: /\.ni$/i.test(name) ? 'script' : 'resource', size: present[name].size });
      });
      projectInfo[key] = {
        id: key, projectId: meta.id, title: meta.title, description: meta.description, script: meta.script,
        archived: false, local: true, files: listed
      };
      currentProject = key;
      projectOpened = null;
      closeProjectFileTabs();
      clearProjectViewer();
      renderProject();
      activateTab('project');
      if (meta.script && present[meta.script]) {
        bindEditorFile(key, meta.script);
        var scriptReader = new FileReader();
        scriptReader.onload = function () {
          loadSourceText(String(scriptReader.result || ''), 'projet : ' + meta.id);
        };
        scriptReader.readAsText(present[meta.script]);
        setStatus('projet ouvert : ' + meta.id);
      } else {
        emptyEditorForProject(projectInfo[key]);
      }
    };
    reader.readAsText(descriptor);
  }

  function openProjectXmlFile(file) {
    if (!file) return;
    var reader = new FileReader();
    reader.onload = function () {
      var meta = parseProjectXml(String(reader.result || ''));
      if (!meta) { setStatus('descripteur de projet illisible', 'bad'); return; }
      var key = 'local:' + meta.id;
      localProjects[key] = {};
      projectInfo[key] = {
        id: key, projectId: meta.id, title: meta.title, description: meta.description, script: meta.script,
        archived: false, local: true,
        files: meta.files.map(function (item) { return { name: item.name, kind: item.kind, size: 0 }; })
      };
      currentProject = key;
      projectOpened = null;
      closeProjectFileTabs();
      clearProjectViewer();
      renderProject();
      activateTab('project');
      var declaredScript = meta.script && meta.files.some(function (item) { return item.name === meta.script; });
      if (declaredScript) {
        bindEditorFile(key, meta.script);
        loadSourceText('', 'projet ' + meta.id + ' — cliquez « Ouvrir un projet… » pour lire ses fichiers');
        activateTab('project');
        setStatus('projet ' + meta.id + ' — cliquez « Ouvrir un projet… » pour lire ses fichiers');
      } else {
        emptyEditorForProject(projectInfo[key]);
      }
    };
    reader.readAsText(file);
  }

  // Un .ni sans projet : PAUL propose et crée le projet de recherche associé.
  function attachOrCreateProject(fileName, text) {
    if (!/\.ni$/i.test(fileName)) { setProject(null); return; }
    var hit = null;
    Object.keys(projectInfo).forEach(function (key) {
      var project = projectInfo[key];
      if (project.local) return;
      if (project.script === fileName || project.id === fileName.replace(/\.ni$/i, '')) hit = project.id;
    });
    if (hit) { setProject(hit); return; }
    if (staticMode) { setProject(null); return; }
    var dialog = document.getElementById('project-dialog');
    if (!dialog) { setProject(null); return; }
    var stem = fileName.replace(/\.ni$/i, '').replace(/[^A-Za-z0-9_-]/g, '_');
    document.getElementById('project-id').value = stem;
    document.getElementById('project-title').value = stem;
    document.getElementById('project-description').value = '';
    document.getElementById('project-dialog-message').innerHTML =
      'Le script « ' + escapeHtml(fileName) + ' » n\'appartient à aucun projet de recherche PAUL. ' +
      'PAUL en crée un : dossier <code>NetBioDyn_Models/Projects/&lt;Id&gt;</code>, ' +
      'descripteur <code>&lt;Id&gt;.paul</code> et script.';
    dialog._pending = { fileName: fileName, text: text };
    openDialog(dialog);
  }

  function mutateProject(project, action, args) {
    var mode = writableMode(project);
    if (!mode) return Promise.reject(new Error('modification indisponible (export statique ou dossier local)'));
    var url = '';
    var method = 'POST';
    var body = null;
    var id = encodeURIComponent(project.id);
    if (action === 'create') {
      url = mode === 'home' ? 'api/home/create' : 'api/project/' + id + '/create';
      body = mode === 'home'
        ? { path: project.homePath || '', name: args.name, content: args.content || '' }
        : { name: args.name, content: args.content || '' };
    } else if (action === 'duplicate') {
      url = mode === 'home' ? 'api/home/duplicate' : 'api/project/' + id + '/duplicate';
      body = mode === 'home' ? { path: project.homePath || '', name: args.name } : { name: args.name };
    } else if (action === 'move') {
      url = mode === 'home' ? 'api/home/move' : 'api/project/' + id + '/move';
      body = mode === 'home'
        ? { path: project.homePath || '', source: args.source, target: args.target || '' }
        : { source: args.source, target: args.target || '' };
    } else if (action === 'folder') {
      url = mode === 'home' ? 'api/home/folder' : 'api/project/' + id + '/folder';
      body = mode === 'home' ? { path: project.homePath || '', name: args.name } : { name: args.name };
    } else if (action === 'delete-file') {
      method = 'DELETE';
      url = mode === 'home'
        ? 'api/home/file?path=' + encodeURIComponent(project.homePath || '') + '&name=' + encodeURIComponent(args.name)
        : 'api/project/' + id + '/file/' + encodeProjectPath(args.name);
    } else if (action === 'delete-folder') {
      method = 'DELETE';
      url = mode === 'home'
        ? 'api/home/folder?path=' + encodeURIComponent(project.homePath || '') + '&name=' + encodeURIComponent(args.name)
        : 'api/project/' + id + '/folder/' + encodeProjectPath(args.name);
    } else if (action === 'add-link') {
      url = mode === 'home' ? 'api/home/link' : 'api/project/' + id + '/link';
      body = mode === 'home'
        ? { path: project.homePath || '', name: args.name, url: args.url }
        : { name: args.name, url: args.url };
    } else if (action === 'delete-link') {
      method = 'DELETE';
      url = mode === 'home'
        ? 'api/home/link?path=' + encodeURIComponent(project.homePath || '') + '&name=' + encodeURIComponent(args.name)
        : 'api/project/' + id + '/link?name=' + encodeURIComponent(args.name);
    } else if (action === 'symlink') {
      url = mode === 'home' ? 'api/home/symlink' : 'api/project/' + id + '/symlink';
      body = mode === 'home'
        ? { path: project.homePath || '', name: args.name || '', target: args.target }
        : { name: args.name || '', target: args.target };
    } else if (action === 'attach') {
      url = mode === 'home' ? 'api/home/attach' : 'api/project/' + id + '/attach';
      body = mode === 'home'
        ? { path: project.homePath || '', source: args.source, name: args.name || '', symlink: !!args.symlink }
        : { source: args.source, name: args.name || '', symlink: !!args.symlink };
    } else if (action === 'rename') {
      url = mode === 'home' ? 'api/home/rename' : 'api/project/' + id + '/rename';
      body = mode === 'home'
        ? { path: project.homePath || '', name: args.name, newName: args.newName }
        : { name: args.name, newName: args.newName };
    } else if (action === 'rename-project') {
      url = mode === 'home' ? 'api/home/rename-project' : 'api/project/' + id + '/rename-project';
      body = mode === 'home'
        ? { path: project.homePath || '', newName: args.newName }
        : { newName: args.newName };
    } else {
      return Promise.reject(new Error('action inconnue : ' + action));
    }
    var options = { method: method, headers: {} };
    if (body !== null) {
      options.headers['Content-Type'] = 'application/json';
      options.body = JSON.stringify(body);
    }
    return fetch(url, options).then(function (response) {
      // Certaines réponses d'erreur (404 de routage, 500 sans corps) ne sont pas du JSON :
      // lire le texte d'abord évite « Failed to execute 'json' on 'Response' ».
      return response.text().then(function (text) {
        var data = null;
        if (text && text.trim()) {
          try { data = JSON.parse(text); }
          catch (error) {
            throw new Error('réponse non JSON du serveur (HTTP ' + response.status + ')' +
              (text.trim().charAt(0) === '<' ? ' — route indisponible, reconstruire/relancer le serveur' : ''));
          }
        }
        return { status: response.status, data: data, empty: !text || !text.trim() };
      });
    }).then(function (result) {
      if (result.status !== 200 && result.status !== 201)
        throw new Error((result.data && result.data.error) ||
          ('HTTP ' + result.status + (result.empty ? ' (réponse vide : serveur à reconstruire ?)' : '')));
      if (action === 'rename-project') {
        var fresh = result.data && result.data.project;
        closeProjectFileTabs();
        if (mode === 'home' && fresh) {
          project.homePath = fresh.homePath || fresh.path || project.homePath;
          project.projectId = fresh.id || project.projectId;
          project.title = fresh.title || project.title;
          project.description = fresh.description || '';
          project.script = fresh.script || '';
          project.files = fresh.files || [];
          project.directories = fresh.directories || [];
          project.links = fresh.links || [];
          renderProject();
          return;
        }
        if (mode === 'server' && fresh && fresh.id) {
          return loadProjects().then(function () { setProject(fresh.id); });
        }
        return;
      }
      return refreshProjectView(project);
    });
  }

  function refreshProjectView(project) {
    return writableMode(project) === 'home' ? refreshHomeProject(project) : loadProjects();
  }

  function closeTabsForPrefix(prefix) {
    Object.keys(openFileTabs).forEach(function (key) {
      var tab = openFileTabs[key];
      if (tab.name === prefix || tab.name.indexOf(prefix + '/') === 0) closeFileTab(key);
    });
    if (projectOpened === prefix || (projectOpened && projectOpened.indexOf(prefix + '/') === 0)) {
      projectOpened = null;
      clearProjectViewer();
    }
  }

  function fillFolderSelect(select, directories, exclude) {
    if (!select) return;
    select.innerHTML = '';
    var root = document.createElement('option');
    root.value = '';
    root.textContent = '📁 (racine du projet)';
    select.appendChild(root);
    (directories || []).slice().sort().forEach(function (dir) {
      if (exclude && (dir === exclude || dir.indexOf(exclude + '/') === 0)) return;
      var option = document.createElement('option');
      option.value = dir;
      option.textContent = '📁 ' + dir;
      select.appendChild(option);
    });
  }

  function openConfirm(title, message, confirmLabel, onConfirm) {
    var dialog = document.getElementById('confirm-dialog');
    if (!dialog) { if (window.confirm(message)) onConfirm(); return; }
    document.getElementById('confirm-title').textContent = title;
    document.getElementById('confirm-message').textContent = message;
    var ok = document.getElementById('confirm-ok');
    ok.textContent = confirmLabel || 'Confirmer';
    ok.onclick = function () {
      if (dialog.open) dialog.close();
      onConfirm();
    };
    openDialog(dialog);
  }

  function showInfo(title, message) {
    var dialog = document.getElementById('info-dialog');
    if (!dialog) { window.alert(message || ''); return; }
    document.getElementById('info-title').textContent = title || 'Information';
    document.getElementById('info-message').textContent = message || '';
    openDialog(dialog);
  }

  function openLinkTab(link) {
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!project || !link) return;
    var key = (currentProject || '') + '::link::' + link.name;
    if (openFileTabs[key]) { activateFileTab(key); return; }
    var tabsBar = document.getElementById('file-tabs');
    var panes = document.getElementById('file-panes');
    if (!tabsBar || !panes) return;
    var button = document.createElement('div');
    button.className = 'file-tab';
    button.setAttribute('data-file-tab', key);
    button.setAttribute('role', 'tab');
    button.tabIndex = 0;
    button.title = link.url;
    var label = document.createElement('span');
    label.textContent = '🌐 ' + link.name;
    button.appendChild(label);
    var close = document.createElement('button');
    close.type = 'button';
    close.className = 'file-tab-close';
    close.title = 'Fermer l\'onglet';
    close.setAttribute('aria-label', 'Fermer ' + link.name);
    close.textContent = '×';
    close.addEventListener('click', function (event) { event.stopPropagation(); closeFileTab(key); });
    button.appendChild(close);
    button.addEventListener('click', function () { activateFileTab(key); });
    tabsBar.appendChild(button);
    var pane = document.createElement('div');
    pane.className = 'file-pane viewer link-pane';
    pane.setAttribute('data-file-pane', key);
    pane.setAttribute('role', 'tabpanel');
    var head = document.createElement('div');
    head.className = 'file-pane-head';
    head.textContent = 'Sous-navigateur · ' + link.name;
    pane.appendChild(head);
    var bar = document.createElement('div');
    bar.className = 'link-bar';
    var urlBox = document.createElement('input');
    urlBox.type = 'text';
    urlBox.className = 'link-url';
    urlBox.readOnly = true;
    urlBox.value = link.url;
    bar.appendChild(urlBox);
    var openExternal = document.createElement('a');
    openExternal.className = 'link-open-external';
    openExternal.href = link.url;
    openExternal.target = '_blank';
    openExternal.rel = 'noopener noreferrer';
    openExternal.textContent = 'Ouvrir dans un onglet du navigateur';
    bar.appendChild(openExternal);
    var reload = document.createElement('button');
    reload.type = 'button';
    reload.textContent = 'Recharger';
    bar.appendChild(reload);
    pane.appendChild(bar);
    var notice = document.createElement('p');
    notice.className = 'settings-hint link-notice';
    notice.textContent = 'Certains sites refusent l\'affichage intégré (X-Frame-Options / CSP) : utilisez alors « Ouvrir dans un onglet du navigateur ».';
    pane.appendChild(notice);
    var frame = document.createElement('iframe');
    frame.className = 'link-frame';
    frame.title = link.name;
    frame.src = link.url;
    frame.referrerPolicy = 'no-referrer';
    frame.setAttribute('sandbox', 'allow-scripts allow-forms allow-popups allow-same-origin');
    pane.appendChild(frame);
    reload.addEventListener('click', function () { frame.src = link.url; });
    panes.appendChild(pane);
    openFileTabs[key] = { key: key, name: link.name, button: button, pane: pane };
    activateFileTab(key);
  }

  function openMoveDialog(project, source, isDir) {
    var dialog = document.getElementById('move-dialog');
    if (!dialog) return;
    document.getElementById('move-source-label').textContent =
      (isDir ? 'Dossier : ' : 'Fichier : ') + source;
    var select = document.getElementById('move-target-select');
    fillFolderSelect(select, project.directories || [], isDir ? source : null);
    dialog._pending = { project: project, source: source, isDir: isDir };
    openDialog(dialog);
  }

  var renameState = null;
  function openRenameDialog(project, name, projectMode) {
    var dialog = document.getElementById('rename-dialog');
    if (!dialog) return;
    var input = document.getElementById('rename-input');
    var title = document.getElementById('rename-title');
    var hint = document.getElementById('rename-hint');
    var message = document.getElementById('rename-message');
    if (message) message.textContent = '';
    if (projectMode) {
      title.textContent = 'Renommer le projet';
      hint.textContent = 'Le fichier de script .ni ne peut pas être renommé seul : le dossier du projet, son descripteur .paul, le .ni et le .nbd2 associés sont renommés ensemble.';
      input.value = project.projectId || (project.homePath ? project.homePath.split('/').pop() : project.id) || '';
    } else {
      title.textContent = 'Renommer le fichier';
      hint.textContent = 'Le nom peut être modifié dans le même dossier ; extension comprise.';
      input.value = name.split('/').pop();
    }
    input.dataset.auto = '0';
    renameState = { project: project, name: name, projectMode: !!projectMode };
    openDialog(dialog);
    input.focus();
    input.select();
  }

  var renameDialog = document.getElementById('rename-dialog');
  if (renameDialog) {
    document.getElementById('rename-confirm').addEventListener('click', function () {
      if (!renameState) return;
      var input = document.getElementById('rename-input');
      var newName = input.value.trim();
      var message = document.getElementById('rename-message');
      if (!newName) { if (message) message.textContent = 'Nom manquant.'; return; }
      var state = renameState;
      var button = this;
      button.disabled = true;
      var action = state.projectMode ? 'rename-project' : 'rename';
      var args = state.projectMode ? { newName: newName } : { name: state.name, newName: newName };
      mutateProject(state.project, action, args)
        .then(function () {
          if (renameDialog.open) renameDialog.close();
          renameState = null;
          if (state.projectMode) {
            setStatus('projet renommé : ' + newName, 'ok');
          } else {
            closeTabsForPrefix(state.name);
            setStatus('fichier renommé : ' + state.name + ' → ' + newName, 'ok');
          }
        })
        .catch(function (error) {
          if (message) message.textContent = 'renommage impossible : ' + error.message;
          setStatus('renommage impossible : ' + error.message, 'bad');
        })
        .finally(function () { button.disabled = false; });
    });
  }

  function deleteProjectEntry(project, name, isDir) {
    openConfirm(isDir ? 'Enlever le dossier du projet' : 'Enlever le fichier du projet',
      (isDir ? 'Enlever le dossier « ' + name + ' » du projet ? Son contenu est conservé sur le disque (déplacé dans le sous-dossier caché .removed du projet).'
             : 'Enlever le fichier « ' + name + ' » du projet ? Le fichier est conservé sur le disque, il n’est pas détruit.'),
      'Enlever du projet', function () {
        mutateProject(project, isDir ? 'delete-folder' : 'delete-file', { name: name })
          .then(function () {
            closeTabsForPrefix(name);
            setStatus((isDir ? 'dossier enlevé du projet : ' : 'fichier enlevé du projet : ') + name, 'ok');
          })
          .catch(function (error) { setStatus('retrait impossible : ' + error.message, 'bad'); });
      });
  }

  function renderProject() {
    if (sessionConfig?.terminal && !staticMode) syncSpace();
    if (terminalAvailable && terminalPanel && !terminalPanel.hidden) {
      var terminalKey = terminalProjectId();
      if (terminalSocketProject !== (terminalKey || 'home')) refreshTerminalProject();
    }
    var head = document.getElementById('project-head');
    var list = document.getElementById('project-files');
    if (!head || !list) return;
    var project = currentProject ? projectInfo[currentProject] : null;
    updateProjectWarning(project);
    var canModify = !!project && !!writableMode(project);
    ['add-resource', 'create-resource', 'create-folder'].forEach(function (id) {
      var button = document.getElementById(id);
      if (button) {
        button.hidden = !canModify;
        button.disabled = !canModify;
      }
    });
    if (!project) {
      head.innerHTML = '<p class="empty">Aucun projet PAUL associé : chargez un exemple (projet) ou écrivez un script.</p>';
      list.innerHTML = '';
      clearProjectViewer();
      return;
    }
    head.innerHTML = '<div class="project-title">' + escapeHtml(project.title || project.id) + '</div>' +
      (project.description ? '<p class="project-desc">' + escapeHtml(project.description) + '</p>' : '') +
      (project.archived ? '<p class="project-archived">Modèle archivé (Old_Models).</p>' : '') +
      (canModify ? '<p class="settings-hint">Glissez-déposez un fichier ou un dossier ici pour le remettre à la racine.</p>' : '');
    list.innerHTML = '';

    var directories = (project.directories || []).slice();
    var files = (project.files || []).slice();
    files.forEach(function (file) {
      var parts = file.name.split('/');
      for (var i = 1; i < parts.length; i++) {
        var parent = parts.slice(0, i).join('/');
        if (directories.indexOf(parent) < 0) directories.push(parent);
      }
    });
    directories.sort();
    files.sort(function (a, b) { return a.name < b.name ? -1 : a.name > b.name ? 1 : 0; });

    function parentDir(path) {
      var index = path.lastIndexOf('/');
      return index < 0 ? '' : path.slice(0, index);
    }
    function baseName(path) {
      var index = path.lastIndexOf('/');
      return index < 0 ? path : path.slice(index + 1);
    }

    function addDragSource(element, name, isDir) {
      if (!canModify) return;
      element.setAttribute('draggable', 'true');
      element.addEventListener('dragstart', function (event) {
        try {
          event.dataTransfer.effectAllowed = 'move';
          event.dataTransfer.setData('text/plain', JSON.stringify({ name: name, dir: isDir }));
        } catch (error) { /* ignore */ }
      });
    }

    function addDropTarget(element, targetDir) {
      if (!canModify) return;
      element.addEventListener('dragover', function (event) {
        event.preventDefault();
        try { event.dataTransfer.dropEffect = 'move'; } catch (error) { /* ignore */ }
        element.classList.add('drop-target');
      });
      element.addEventListener('dragleave', function () { element.classList.remove('drop-target'); });
      element.addEventListener('drop', function (event) {
        event.preventDefault();
        event.stopPropagation();
        element.classList.remove('drop-target');
        var payload = null;
        try { payload = JSON.parse(event.dataTransfer.getData('text/plain')); } catch (error) { payload = null; }
        if (!payload || !payload.name) return;
        if (targetDir === payload.name) return;
        mutateProject(project, 'move', { source: payload.name, target: targetDir || '' })
          .then(function () { setStatus('déplacé : ' + payload.name + ' → ' + (targetDir || 'racine'), 'ok'); })
          .catch(function (error) { setStatus('déplacement impossible : ' + error.message, 'bad'); });
      });
    }

    function actionButton(label, title, className, handler) {
      var button = document.createElement('button');
      button.type = 'button';
      button.className = 'project-action-btn ' + (className || '');
      button.textContent = label;
      button.title = title;
      button.addEventListener('click', function (event) { event.stopPropagation(); handler(); });
      return button;
    }

    function renderDirectory(dirPath, depth) {
      directories.filter(function (d) { return parentDir(d) === dirPath; }).forEach(function (dir) {
        var li = document.createElement('li');
        var row = document.createElement('div');
        row.className = 'project-tree-row';
        row.setAttribute('data-dir', dir);
        addDragSource(row, dir, true);
        var folderButton = document.createElement('button');
        folderButton.type = 'button';
        folderButton.className = 'project-folder';
        folderButton.setAttribute('data-dir', dir);
        folderButton.style.paddingLeft = (8 + depth * 14) + 'px';
        folderButton.textContent = '📁 ' + baseName(dir);
        folderButton.title = 'Dossier ' + dir + ' — déposer ici pour y déplacer un élément';
        addDropTarget(row, dir);
        row.appendChild(folderButton);
        var actions = document.createElement('span');
        actions.className = 'project-row-actions';
        if (canModify) {
          actions.appendChild(actionButton('⇄', 'Déplacer ' + dir, 'move', function () { openMoveDialog(project, dir, true); }));
          actions.appendChild(actionButton('✕', 'Enlever le dossier du projet ' + dir, 'delete', function () {
            deleteProjectEntry(project, dir, true);
          }));
        }
        row.appendChild(actions);
        li.appendChild(row);
        list.appendChild(li);
        renderDirectory(dir, depth + 1);
      });
      files.filter(function (file) { return parentDir(file.name) === dirPath; }).forEach(function (file) {
        var li = document.createElement('li');
        var row = document.createElement('div');
        row.className = 'project-tree-row';
        addDragSource(row, file.name, false);
        var button = document.createElement('button');
        button.type = 'button';
        button.className = 'project-file' + (projectOpened === file.name ? ' active' : '');
        button.setAttribute('data-file-name', file.name);
        button.style.paddingLeft = (8 + depth * 14) + 'px';
        button.textContent = baseName(file.name);
        button.title = file.name + ' · ' + (file.kind || '') + ' · ' +
          Math.max(1, Math.round(file.size / 1024)) + ' Ko' +
          (file.linked ? ' · lien symbolique → ' + (file.linkTarget || '?') : '') +
          ' · clic : ouvrir dans un onglet';
        button.addEventListener('click', function () {
          hideProjectTooltip();
          openFileTab(file.name);
        });
        button.addEventListener('mouseenter', function () { scheduleProjectTooltip(button, file); });
        button.addEventListener('mouseleave', hideProjectTooltip);
        button.addEventListener('focus', function () { scheduleProjectTooltip(button, file); });
        button.addEventListener('blur', hideProjectTooltip);
        if (file.linked) {
          var linkIcon = document.createElement('button');
          linkIcon.type = 'button';
          linkIcon.className = 'project-action-btn project-link-icon';
          linkIcon.textContent = '🔗';
          linkIcon.title = 'Lien symbolique — cliquer pour afficher le chemin';
          linkIcon.setAttribute('aria-label', 'Chemin du lien symbolique ' + file.name);
          linkIcon.addEventListener('click', function (event) {
            event.stopPropagation();
            showInfo('Lien symbolique — ' + file.name, (file.linkTarget || '(cible inconnue)'));
          });
          row.appendChild(linkIcon);
        }
        row.appendChild(button);
        var actions = document.createElement('span');
        actions.className = 'project-row-actions';
        if (canModify) {
          if (/\.ni$/i.test(file.name)) {
            actions.appendChild(actionButton('✎', 'Renommer le projet (le fichier .ni ne peut pas être renommé seul)', 'rename', function () {
              openRenameDialog(project, file.name, true);
            }));
          } else if (!/\.nbd2$/i.test(file.name)) {
            actions.appendChild(actionButton('✎', 'Renommer ' + file.name, 'rename', function () {
              openRenameDialog(project, file.name, false);
            }));
          }
          actions.appendChild(actionButton('⇄', 'Déplacer ' + file.name, 'move', function () {
            openMoveDialog(project, file.name, false);
          }));
          actions.appendChild(actionButton('⧉', 'Dupliquer ' + file.name, 'duplicate', function () {
            mutateProject(project, 'duplicate', { name: file.name })
              .then(function () { setStatus('fichier dupliqué : ' + file.name, 'ok'); })
              .catch(function (error) { setStatus('duplication impossible : ' + error.message, 'bad'); });
          }));
          actions.appendChild(actionButton('✕', 'Enlever le fichier du projet ' + file.name, 'delete', function () {
            deleteProjectEntry(project, file.name, false);
          }));
        }
        row.appendChild(actions);
        li.appendChild(row);
        list.appendChild(li);
      });
    }

    renderDirectory('', 0);
    (project.links || []).forEach(function (link) {
      var li = document.createElement('li');
      var row = document.createElement('div');
      row.className = 'project-tree-row';
      var linkButton = document.createElement('button');
      linkButton.type = 'button';
      linkButton.className = 'project-link';
      linkButton.setAttribute('data-link-name', link.name);
      linkButton.style.paddingLeft = '8px';
      linkButton.textContent = '🌐 ' + link.name;
      linkButton.title = link.url + ' · clic : ouvrir dans un onglet (sous-navigateur)';
      linkButton.addEventListener('click', function () { openLinkTab(link); });
      row.appendChild(linkButton);
      var linkActions = document.createElement('span');
      linkActions.className = 'project-row-actions';
      if (canModify) {
        linkActions.appendChild(actionButton('✕', 'Enlever le lien du projet ' + link.name, 'delete', function () {
          openConfirm('Enlever le lien du projet', 'Enlever le lien « ' + link.name + ' » du projet ?',
            'Enlever du projet', function () {
              mutateProject(project, 'delete-link', { name: link.name })
                .then(function () { setStatus('lien enlevé du projet : ' + link.name, 'ok'); })
                .catch(function (error) { setStatus('retrait du lien impossible : ' + error.message, 'bad'); });
            });
        }));
      }
      row.appendChild(linkActions);
      li.appendChild(row);
      list.appendChild(li);
    });
    if (canModify) {
      var rootDrop = document.createElement('li');
      rootDrop.className = 'project-root-drop';
      rootDrop.textContent = 'Déposer ici : racine du projet';
      addDropTarget(rootDrop, '');
      list.appendChild(rootDrop);
      addDropTarget(head, '');
    }
  }

  // Ajoute une ou plusieurs ressources au projet serveur courant (multipart, une requête par
  // fichier) ; le serveur les copie dans le dossier du projet et les déclare dans le .paul.
  function uploadResources(fileList) {
    var files = Array.prototype.slice.call(fileList);
    if (!files.length) return;
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!project) { setStatus('aucun projet PAUL ouvert', 'bad'); return; }
    var mode = writableMode(project);
    if (!mode) {
      setStatus('ajout de ressource indisponible pour ce projet', 'bad');
      return;
    }
    var added = [];
    var chain = Promise.resolve();
    files.forEach(function (file) {
      chain = chain.then(function () {
        var form = new FormData();
        form.append('file', file, file.name);
        var url = mode === 'home'
          ? 'api/home/file?path=' + encodeURIComponent(project.homePath || '')
          : 'api/project/' + encodeURIComponent(project.id) + '/file';
        return fetch(url, { method: 'POST', body: form })
          .then(function (response) {
            return response.json().then(function (data) { return { status: response.status, data: data }; });
          })
          .then(function (result) {
            if (result.status !== 200 && result.status !== 201) {
              throw new Error((result.data && result.data.error) || 'ajout refusé');
            }
            added.push(file.name);
          });
      });
    });
    chain.then(function () {
      var refresh = mode === 'home' ? refreshHomeProject(project) : loadProjects();
      return refresh.then(function () { setStatus('ressource(s) ajoutée(s) : ' + added.join(', '), 'ok'); });
    }).catch(function (error) {
      setStatus('ajout impossible : ' + error.message, 'bad');
      if (added.length) {
        var refresh = mode === 'home' ? refreshHomeProject(project) : loadProjects();
        refresh.then(function () { setStatus('ressource(s) ajoutée(s) : ' + added.join(', '), 'ok'); });
      }
    });
  }

  // ---------------------------------------------------------------- réglages PAUL

  var settingsState = null;

  function switchSettingsTab(name) {
    var buttons = document.querySelectorAll('#settings-tabs button');
    for (var i = 0; i < buttons.length; i++) {
      var active = buttons[i].getAttribute('data-settings-tab') === name;
      buttons[i].classList.toggle('active', active);
      buttons[i].setAttribute('aria-selected', active ? 'true' : 'false');
    }
    var panels = document.querySelectorAll('.settings-panel');
    for (var j = 0; j < panels.length; j++) {
      panels[j].classList.toggle('active', panels[j].getAttribute('data-settings-panel') === name);
    }
  }

  function setSettingsMessage(text, kind) {
    var el = document.getElementById('settings-message');
    if (!el) return;
    el.textContent = text || '';
    el.className = 'settings-message' + (kind ? ' ' + kind : '');
  }

  // ---------------------------------------------------------------- assistant IA : modèles et réflexion

  var assistantModelInfos = [];
  var assistantModelMap = {};

  function updateAssistantReasoningOptions(selectedOverride) {
    var modelInput = document.getElementById('settings-assistant-model');
    var select = document.getElementById('settings-assistant-reasoning');
    var note = document.getElementById('settings-assistant-reasoning-note');
    if (!select) return;
    var model = (modelInput && modelInput.value || '').trim();
    var info = assistantModelMap[model] || null;
    var reasoning = info && info.reasoning ? info.reasoning : null;
    var efforts = reasoning && reasoning.supportedEfforts ? reasoning.supportedEfforts.slice() : [];
    var keep = selectedOverride;
    if (keep === undefined) keep = select.value || '';
    if (!keep && settingsState && settingsState.assistant)
      keep = settingsState.assistant.reasoningEffort || '';
    select.innerHTML = '';
    var defaultOption = document.createElement('option');
    defaultOption.value = '';
    defaultOption.textContent = 'Défaut du modèle';
    select.appendChild(defaultOption);
    var seen = {};
    efforts.forEach(function (effort) {
      if (!effort || seen[effort]) return;
      seen[effort] = true;
      var option = document.createElement('option');
      option.value = effort;
      option.textContent = effort + (reasoning && reasoning.defaultEffort === effort ? ' (défaut)' : '');
      select.appendChild(option);
    });
    if (keep && !seen[keep]) {
      var keepOption = document.createElement('option');
      keepOption.value = keep;
      keepOption.textContent = keep;
      select.appendChild(keepOption);
    }
    select.value = keep || '';
    select.disabled = efforts.length === 0 && !keep;
    if (note) {
      if (!info) {
        note.textContent = assistantModelInfos.length
          ? 'Modèle absent de la liste détectée : niveaux de réflexion non connus.'
          : 'Cliquez « Détecter les modèles » pour récupérer les niveaux de réflexion disponibles.';
      } else if (!reasoning || reasoning.source === 'none') {
        note.textContent = 'Aucun niveau de réflexion annoncé ou détecté pour ce modèle.';
      } else if (reasoning.source === 'metadata') {
        note.textContent = 'Niveaux annoncés par le fournisseur' +
          (reasoning.mandatory ? ' (réflexion obligatoire)' : '') + '.';
      } else if (reasoning.source === 'heuristic') {
        note.textContent = 'Niveaux estimés d\'après le nom du modèle : le fournisseur ne les annonce pas.';
      } else {
        note.textContent = 'Le fournisseur annonce le support de la réflexion mais pas la liste des niveaux.';
      }
    }
  }

  function applyAssistantModels(data) {
    assistantModelInfos = (data && data.models) || [];
    assistantModelMap = {};
    assistantModelInfos.forEach(function (info) { if (info && info.id) assistantModelMap[info.id] = info; });
    var list = document.getElementById('settings-assistant-models');
    if (list) {
      list.innerHTML = '';
      assistantModelInfos.forEach(function (info) {
        var option = document.createElement('option');
        option.value = info.id;
        list.appendChild(option);
      });
    }
    updateAssistantReasoningOptions();
  }

  function assistantProbeBody() {
    var url = document.getElementById('settings-assistant-url');
    var key = document.getElementById('settings-assistant-key');
    var model = document.getElementById('settings-assistant-model');
    return {
      url: url ? url.value.trim() : '',
      apiKey: key ? key.value.trim() : '',
      model: model ? model.value.trim() : ''
    };
  }

  function setAssistantProbeMessage(text, ok) {
    var el = document.getElementById('settings-assistant-test-result');
    if (!el) return;
    el.textContent = text || '';
    el.style.color = ok ? '#2f8f46' : (text ? '#b23b3b' : '');
  }

  function detectAssistantModels() {
    var detectButton = document.getElementById('settings-assistant-detect');
    if (detectButton) detectButton.disabled = true;
    setAssistantProbeMessage('détection des modèles…', true);
    return fetch('api/assistant/models', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(assistantProbeBody())
    }).then(function (response) {
      return response.json().catch(function () { return { ok: false, error: 'HTTP ' + response.status }; });
    }).then(function (data) {
      if (!data || !data.ok) throw new Error((data && data.error) || 'détection impossible');
      applyAssistantModels(data);
      setAssistantProbeMessage(assistantModelInfos.length + ' modèle(s) détecté(s)' +
        (data.latencyMs ? ' en ' + data.latencyMs + ' ms' : '') + '.', true);
      return data;
    }).catch(function (error) {
      setAssistantProbeMessage('échec : ' + (error.message || 'détection impossible'), false);
      return null;
    }).finally(function () {
      if (detectButton) detectButton.disabled = false;
    });
  }

  function testAssistantConnection() {
    var testButton = document.getElementById('settings-assistant-test');
    if (testButton) testButton.disabled = true;
    setAssistantProbeMessage('test de la connexion…', true);
    return fetch('api/assistant/test', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(assistantProbeBody())
    }).then(function (response) {
      return response.json().catch(function () { return { ok: false, error: 'HTTP ' + response.status }; });
    }).then(function (data) {
      if (!data || !data.ok) throw new Error((data && data.error) || 'connexion impossible');
      if (data.models && data.models.length) applyAssistantModels(data);
      setAssistantProbeMessage((data.message || 'connexion réussie') +
        (data.latencyMs ? ' (' + data.latencyMs + ' ms)' : ''), true);
      return data;
    }).catch(function (error) {
      setAssistantProbeMessage('échec : ' + (error.message || 'connexion impossible'), false);
      return null;
    }).finally(function () {
      if (testButton) testButton.disabled = false;
    });
  }

  function renderSettings(data) {
    settingsState = data;
    var modeLabel = document.getElementById('settings-mode');
    if (modeLabel) {
      modeLabel.textContent = 'Version locale (backend complet) : compilation serveur, projets et home modifiables, ' +
        'transfert NetBioDyn par postMessage et par jeton' +
        (data.standalone ? ', assistant IA disponible (à configurer ci-dessous).' :
          ' ; assistant IA non compilé dans cette construction.');
    }
    var homeInput = document.getElementById('settings-home');
    if (homeInput) homeInput.value = data.home || '';
    var assistantBox = document.getElementById('settings-assistant');
    if (assistantBox) {
      var showAssistant = !!(data.standalone && data.assistant);
      assistantBox.hidden = !showAssistant;
      var unavailable = document.getElementById('settings-assistant-unavailable');
      if (unavailable) unavailable.hidden = showAssistant;
      if (showAssistant) {
        document.getElementById('settings-assistant-url').value = data.assistant.url || '';
        document.getElementById('settings-assistant-model').value = data.assistant.model || '';
        document.getElementById('settings-assistant-key').value = '';
        var maxTokensInput = document.getElementById('settings-assistant-max-tokens');
        if (maxTokensInput) maxTokensInput.value = data.assistant.maxTokens || 4096;
        document.getElementById('settings-assistant-state').textContent =
          (data.assistant.apiKeySet ? 'clé enregistrée (non affichée)' : 'aucune clé enregistrée') +
          (data.assistant.enabled ? ' · assistant actif' : ' · assistant inactif (URL et modèle requis)');
        updateAssistantReasoningOptions(data.assistant.reasoningEffort || '');
        if(workspaceData && sessionConfig?.terminal)updateSpace();else syncSpace();
        renderMcpServers(data.assistant.mcpServers || []);
        loadMcpPresets();
      }
    }
  }

  function loadSettings() {
    if (staticMode) return Promise.resolve(null);
    return fetch('api/settings', { cache: 'no-store' })
      .then(function (response) { return response.json(); })
      .then(function (data) { renderSettings(data); return data; })
      .catch(function () { setSettingsMessage('réglages indisponibles', 'bad'); return null; });
  }

  function postSettings(payload, okMessage) {
    return fetch('api/settings', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload)
    }).then(function (response) {
      return response.json().then(function (data) { return { status: response.status, data: data }; });
    }).then(function (result) {
      if (!result.data || !result.data.ok) throw new Error((result.data && result.data.error) || 'réglages refusés');
      renderSettings(result.data);
      setSettingsMessage(okMessage || 'enregistré', 'ok');
      return result.data;
    }).catch(function (error) {
      setSettingsMessage(error.message || 'échec', 'bad');
      return null;
    });
  }

  // ---------------------------------------------------------------- explorateur du home PAUL

  var browseDialog = document.getElementById('browse-dialog');
  var browsePath = '';
  var browseParent = null;
  var browseHasProject = false;

  function openProjectFromBrowse(relPath) {
    var message = document.getElementById('browse-message');
    openHomeFolder(relPath).then(function () {
      if (browseDialog && browseDialog.open) browseDialog.close();
    }).catch(function (error) {
      if (message) message.textContent = error.message || 'ouverture impossible';
    });
  }

  function browseFolder(path) {
    var list = document.getElementById('browse-list');
    var message = document.getElementById('browse-message');
    if (!list) return;
    if (message) message.textContent = 'lecture…';
    fetch('api/home/browse?path=' + encodeURIComponent(path || ''), { cache: 'no-store' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200) throw new Error((result.data && result.data.error) || 'lecture refusée');
        var data = result.data;
        var location = data.location || data.path || '';
        browsePath = location;
        browseParent = data.parent;
        browseHasProject = !!data.hasProject;
        document.getElementById('browse-home-path').textContent = data.home || '';
        document.getElementById('browse-current').textContent = location;
        document.getElementById('browse-up').disabled = data.parent === null;
        list.innerHTML = '';
        var count = 0;
        (data.entries || []).forEach(function (entry) {
          var entryPath = location.replace(/\/$/, '') + '/' + entry.name;
          var li = document.createElement('li');
          var button = document.createElement('button');
          button.type = 'button';
          button.className = 'browse-entry';
          button.textContent = (entry.project ? '📁 ' : '') + entry.name;
          if (entry.project) {
            var badge = document.createElement('span');
            badge.className = 'browse-badge';
            badge.textContent = 'projet PAUL';
            button.appendChild(badge);
            button.addEventListener('click', function () { openProjectFromBrowse(entryPath); });
          } else {
            button.addEventListener('click', function () { browseFolder(entryPath); });
          }
          li.appendChild(button);
          list.appendChild(li);
          count++;
          if (entry.project && entry.descriptor) {
            var fileLi = document.createElement('li');
            var fileButton = document.createElement('button');
            fileButton.type = 'button';
            fileButton.className = 'browse-entry browse-entry-file';
            fileButton.textContent = '📄 ' + entry.descriptor;
            fileButton.title = 'Ouvrir le projet par son descripteur';
            fileButton.addEventListener('click', function () { openProjectFromBrowse(entryPath); });
            fileLi.appendChild(fileButton);
            list.appendChild(fileLi);
            count++;
          }
        });
        (data.files || []).forEach(function (file) {
          if (!file.descriptor) return;
          var li = document.createElement('li');
          var button = document.createElement('button');
          button.type = 'button';
          button.className = 'browse-entry browse-entry-file';
          button.textContent = '📄 ' + file.name;
          button.title = 'Ouvrir le projet porté par ce dossier';
          button.addEventListener('click', function () { openProjectFromBrowse(location); });
          li.appendChild(button);
          list.appendChild(li);
          count++;
        });
        if (!count) list.innerHTML = '<li class="browse-empty">aucun dossier</li>';
        if (message) message.textContent = 'Cliquez sur un dossier « projet PAUL » ou sur son fichier .paul pour l’ouvrir. « ↑ Remonter » parcourt tout le système de fichiers.';
      })
      .catch(function (error) {
        if (message) message.textContent = error.message || 'lecture impossible';
      });
  }

  function openBrowseDialog() {
    if (!browseDialog) return;
    openDialog(browseDialog);
    loadSettings().then(function () { browseFolder(''); });
  }

  function openHomeFolder(relPath) {
    return fetch('api/home/folder?path=' + encodeURIComponent(relPath || ''), { cache: 'no-store' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200 || !result.data || !result.data.ok)
          throw new Error((result.data && result.data.error) || 'dossier illisible');
        var project = result.data.project;
        var key = 'home:' + (project.homePath || '');
        projectInfo[key] = {
          id: key,
          projectId: project.id,
          title: project.title,
          description: project.description,
          script: project.script,
          archived: false,
          local: true,
          homePath: project.homePath || '',
          files: project.files || [], directories: project.directories || [], links: project.links || []
        };
        currentProject = key;
        projectOpened = null;
        closeProjectFileTabs();
        clearProjectViewer();
        renderProject();
        activateTab('project');
        var scriptPresent = project.script && (project.files || []).some(function (file) { return file.name === project.script; });
        if (scriptPresent) {
          bindEditorFile(key, project.script);
          fetch(projectUrl(key, project.script))
            .then(function (response) { return response.text(); })
            .then(function (text) { loadSourceText(text, 'projet : ' + (project.title || project.id)); })
            .catch(function () { /* script illisible : le fichier reste listé */ });
          setStatus('projet ouvert : ' + (project.title || project.id));
        } else {
          emptyEditorForProject(projectInfo[key]);
        }
      });
  }

  // ---------------------------------------------------------------- événements

  source.addEventListener('input', function () {
    lastTabInfo = null;
    if (completionOpen) refreshCompletion();
    alignClosingLabel();
    render();
    save();
    updateSendState();
    updateSaveScriptButton();
  });
  source.addEventListener('scroll', function () {
    syncScroll();
    if (completionOpen) positionCompletion(completionActiveContext);
  });
  source.addEventListener('mousedown', function () {
    lastTabInfo = null;
    closeCompletion();
  });

  source.addEventListener('keydown', function (event) {
    if (completionOpen) {
      if (event.key === 'ArrowDown') {
        event.preventDefault();
        setCompletionActive(completionActiveIndex + 1);
        return;
      }
      if (event.key === 'ArrowUp') {
        event.preventDefault();
        setCompletionActive(completionActiveIndex - 1);
        return;
      }
      if (event.key === 'Enter' || (event.key === 'Tab' && !event.shiftKey)) {
        event.preventDefault();
        acceptCompletion(completionActiveIndex);
        return;
      }
      if (event.key === 'Escape' || (event.key === 'Tab' && event.shiftKey)) {
        event.preventDefault();
        closeCompletion();
        return;
      }
    }

    if ((event.ctrlKey || event.metaKey) && (event.key === ' ' || event.code === 'Space')) {
      event.preventDefault();
      lastTabInfo = null;
      openCompletion();
      return;
    }

    if (event.key !== 'Tab') lastTabInfo = null;

    if (event.key === 'Tab') {
      event.preventDefault();
      if (event.shiftKey) {
        lastTabInfo = null;
        var start = source.selectionStart;
        var end = source.selectionEnd;
        var lineStart = source.value.lastIndexOf('\n', start - 1) + 1;
        var prefix = source.value.slice(lineStart, start);
        var removed = prefix.match(/ {1,2}$/);
        if (removed) {
          source.value = source.value.slice(0, start - removed[0].length) +
            source.value.slice(end);
          source.selectionStart = source.selectionEnd = start - removed[0].length;
          render();
          save();
          updateSendState();
        }
      } else {
        var now = Date.now();
        var selStart = source.selectionStart;
        var selEnd = source.selectionEnd;
        if (selStart === selEnd && lastTabInfo &&
            now - lastTabInfo.at <= 350 &&
            lastTabInfo.before === selStart - 2 &&
            lastTabInfo.after === selStart &&
            source.value.slice(lastTabInfo.before, lastTabInfo.after) === '  ') {
          source.value = source.value.slice(0, lastTabInfo.before) +
            source.value.slice(lastTabInfo.after);
          source.selectionStart = source.selectionEnd = lastTabInfo.before;
          lastTabInfo = null;
          render();
          save();
          updateSendState();
          openCompletion();
          return;
        }
        var beforeContext = completionContext();
        var canComplete = !!(beforeContext && beforeContext.prefix.length > 0);
        var collapsed = selStart === selEnd;
        insertAtCursor('  ');
        lastTabInfo = collapsed && canComplete
          ? { at: now, before: selStart, after: selStart + 2 }
          : null;
      }
      return;
    }
    if (event.key === 'Enter' && !event.ctrlKey && !event.metaKey && !event.altKey) {
      event.preventDefault();
      var start = source.selectionStart;
      var end = source.selectionEnd;
      var lineStart = source.value.lastIndexOf('\n', start - 1) + 1;
      var lineText = source.value.slice(lineStart, start);
      var indentMatch = /^[ \t]*/.exec(lineText);
      var indent = indentMatch ? indentMatch[0] : '';
      var trimmed = lineText.trim();
      // Ouverture d'un label @nom : la ligne suivante est indentée d'un cran.
      var extra = /^@(?!end_)[A-Za-z_][A-Za-z0-9_]*$/.test(trimmed) ? '  ' : '';
      var insertion = '\n' + indent + extra;
      source.value = source.value.slice(0, start) + insertion + source.value.slice(end);
      source.selectionStart = source.selectionEnd = start + insertion.length;
      render();
      save();
      updateSendState();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && (event.key === 'o' || event.key === 'O')) {
      event.preventDefault();
      fileInput.click();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
      event.preventDefault();
      compile();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && (event.key === 's' || event.key === 'S')) {
      event.preventDefault();
      saveAs();
    }
  });

  // Un @end_nom complet se replace à l'indentation de son @nom d'ouverture.
  function alignClosingLabel() {
    var pos = source.selectionStart;
    if (pos !== source.selectionEnd) return;
    var value = source.value;
    var lineStart = value.lastIndexOf('\n', pos - 1) + 1;
    var lineEnd = value.indexOf('\n', pos);
    if (lineEnd < 0) lineEnd = value.length;
    if (pos !== lineEnd) return;
    var line = value.slice(lineStart, lineEnd);
    var match = /^([ \t]*)(@end_[A-Za-z_][A-Za-z0-9_]*)$/.exec(line);
    if (!match) return;
    var name = match[2].slice(5);
    var needle = '@' + name;
    var previous = value.slice(0, lineStart).split('\n');
    var expected = null;
    for (var i = previous.length - 1; i >= 0; i--) {
      var text = previous[i].trim();
      if (text === needle) {
        expected = /^[ \t]*/.exec(previous[i])[0];
        break;
      }
    }
    if (expected === null || expected === match[1]) return;
    source.value = value.slice(0, lineStart) + expected + match[2] + value.slice(lineEnd);
    source.selectionStart = source.selectionEnd = lineStart + expected.length + match[2].length;
  }

  function insertAtCursor(text) {
    var start = source.selectionStart;
    var end = source.selectionEnd;
    source.value = source.value.slice(0, start) + text + source.value.slice(end);
    source.selectionStart = source.selectionEnd = start + text.length;
    render();
    save();
    updateSendState();
  }

  // ---------------------------------------------------------------- autocomplétion

  var completionEl = document.getElementById('completion');
  var completionList = document.getElementById('completion-list');
  var completionBaseItems = null;
  var completionOpen = false;
  var completionActiveItems = [];
  var completionActiveContext = null;
  var completionActiveIndex = 0;
  var lastTabInfo = null;
  var completionCanvas = null;
  var completionFont = '';

  var COMPLETION_SECTIONS = [
    '# declare', '# variables', '# measures', '# geometries', '# exports',
    '# modifiers', '# model', '# process', '# systems', '# solvers', '# start'
  ];

  var COMPLETION_SNIPPETS = [
    'model "modele" description ""',
    'grid 50 50',
    'seed 42',
    'update parallel',
    'agent Cell [Lime]',
    'abstract Parent is Cell',
    'tag Active',
    'property mass 1',
    'field State [Gold] diff 0 life 0',
    'variable seuil double 0',
    'Birth: Cell spawns when finds 3 Cell',
    'Death: Cell dies when finds Cell < 2 or finds Cell > 3',
    'system "Nom" edp euler dt 0.1 substeps 2 on field Champ',
    'system "Nom" ode euler dt 0.1 on agent Cell',
    'system "Nom" formula euler dt 1 on field Champ',
    'system "Nom" kernel lenia dt 0.1 on field State radius 13 core polynomial rank 1 beta 1 mu 0.15 sigma 0.015',
    'initial Champ = 0',
    'd(Champ)/dt = 0.1 * laplacian(Champ)',
    'every 10 steps: add 5 Cell in square (2,2)-(5,5)',
    'when step > 10 everywhere: set(P, seuil, 1)',
    '100 Cell random'
  ];

  var COMPLETION_FUNCTIONS = [
    'abs', 'acos', 'age', 'ageAt', 'and', 'asNumeric', 'asin', 'atan', 'ceil',
    'chemotaxis', 'cos', 'count', 'det', 'extract', 'field', 'floor', 'get',
    'gradx', 'grady', 'hasAllOf', 'hasAnyOf', 'hasExactly', 'hasOnly', 'insert',
    'inverse', 'laplacian', 'length', 'ln', 'log', 'max', 'min', 'not', 'onAgent',
    'or', 'rand', 'round', 'set', 'sin', 'subStr', 'tan', 'transpose', 'xor'
  ];

  var COMPLETION_CONSTANTS = [
    'x', 'y', 'z', 'current', 'step', 'pi', 'e', 'true', 'false'
  ];

  var COMPLETION_KIND_ORDER = {
    'section': 0,
    'agent': 1,
    'champ': 1,
    'variable': 1,
    'tag': 1,
    'propriété': 1,
    'label': 1,
    'mot-clé': 2,
    'constante': 3,
    'extrait': 4,
    'fonction': 5
  };

  function getBaseCompletionItems() {
    if (completionBaseItems) return completionBaseItems;
    var items = [];
    var seen = {};

    function add(label, insert, kind, cursor) {
      var key = kind + '\u0000' + label;
      if (seen[key]) return;
      seen[key] = true;
      items.push({
        label: label,
        insert: insert,
        kind: kind,
        cursor: cursor == null ? insert.length : cursor,
        rank: COMPLETION_KIND_ORDER[kind] || 9
      });
    }

    COMPLETION_SECTIONS.forEach(function (section) { add(section, section, 'section'); });

    Object.keys(KEYWORDS).sort().forEach(function (keyword) {
      add(keyword, keyword, 'mot-clé');
    });

    COMPLETION_CONSTANTS.forEach(function (constant) {
      add(constant, constant, 'constante');
    });

    COMPLETION_SNIPPETS.forEach(function (snippet) {
      add(snippet, snippet, 'extrait');
    });

    COMPLETION_FUNCTIONS.forEach(function (fn) {
      add(fn + '()', fn + '()', 'fonction', fn.length + 1);
    });

    completionBaseItems = items;
    return items;
  }

  function extractDeclaredCompletions(text) {
    var items = [];
    var seen = {};
    var lines = text.split('\n');

    function add(name, kind) {
      var key = kind + '\u0000' + name;
      if (seen[key]) return;
      seen[key] = true;
      items.push({
        label: name,
        insert: name,
        kind: kind,
        cursor: name.length,
        rank: COMPLETION_KIND_ORDER[kind] || 1
      });
    }

    for (var i = 0; i < lines.length; i++) {
      var line = lines[i].replace(/\/\/.*$/, '').trim();
      if (!line) continue;
      line = line.replace(/^[-*]\s+/, '');
      var match;
      if ((match = /^agent\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'agent');
      if ((match = /^abstract\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'agent');
      else if ((match = /^field\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'champ');
      else if ((match = /^variable\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'variable');
      else if ((match = /^tag\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'tag');
      else if ((match = /^property\s+([\p{L}_][\p{L}\p{N}_]*)\b/u.exec(line)))
        add(match[1], 'propriété');
      else if ((match = /^@(?!end_)([\p{L}_][\p{L}\p{N}_]*)/u.exec(line)))
        add('@' + match[1], 'label');
    }
    return items;
  }

  function currentSectionBefore(pos) {
    var lines = source.value.slice(0, pos).split('\n');
    for (var i = lines.length - 1; i >= 0; i--) {
      var match = /^\s*#\s+([A-Za-z_][A-Za-z0-9_]*)/.exec(lines[i]);
      if (match) return match[1];
    }
    return '';
  }

  function completionContext() {
    if (!completionEl) return null;
    if (source.selectionStart !== source.selectionEnd) return null;
    var pos = source.selectionStart;
    var value = source.value;
    var lineStart = value.lastIndexOf('\n', pos - 1) + 1;
    var lineBefore = value.slice(lineStart, pos);
    if (lineBefore.indexOf('//') >= 0) return null;

    if (/^\s*#[\w -]*$/.test(lineBefore)) {
      var leading = /^\s*/.exec(lineBefore)[0].length;
      var trimmed = lineBefore.slice(leading);
      return {
        start: lineStart + leading,
        end: pos,
        prefix: trimmed,
        sectionsOnly: true,
        section: currentSectionBefore(lineStart)
      };
    }

    var match = /([\p{L}_][\p{L}\p{N}_]*)$/u.exec(lineBefore);
    if (match) {
      return {
        start: lineStart + match.index,
        end: pos,
        prefix: match[1],
        sectionsOnly: false,
        section: currentSectionBefore(pos)
      };
    }
    return {
      start: pos,
      end: pos,
      prefix: '',
      sectionsOnly: false,
      section: currentSectionBefore(pos)
    };
  }

  function completionCandidates(context) {
    var prefix = context.prefix.toLowerCase();
    var items = [];
    var seen = {};

    function push(item) {
      var key = item.kind + '\u0000' + item.label;
      if (seen[key]) return;
      seen[key] = true;
      items.push(item);
    }

    if (context.sectionsOnly) {
      getBaseCompletionItems().forEach(function (item) {
        if (item.kind !== 'section') return;
        if (prefix && item.label.toLowerCase().indexOf(prefix) !== 0) return;
        push(item);
      });
    } else {
      extractDeclaredCompletions(source.value).forEach(function (item) {
        if (prefix && item.label.toLowerCase().indexOf(prefix) !== 0) return;
        // Dans # declare, les noms déjà déclarés restent utiles ; ailleurs ils passent devant.
        if (context.section === 'declare' && prefix.length === 0) item.rank = 2;
        push(item);
      });
      getBaseCompletionItems().forEach(function (item) {
        if (item.kind === 'section') return;
        if (prefix && item.label.toLowerCase().indexOf(prefix) !== 0) return;
        push(item);
      });
    }

    items.sort(function (a, b) {
      if (a.rank !== b.rank) return a.rank - b.rank;
      if (a.label.length !== b.label.length) return a.label.length - b.label.length;
      return a.label.localeCompare(b.label);
    });
    return items.slice(0, 200);
  }

  function closeCompletion() {
    if (!completionEl) return;
    completionOpen = false;
    completionActiveItems = [];
    completionActiveContext = null;
    completionActiveIndex = 0;
    completionList.innerHTML = '';
    completionEl.hidden = true;
    completionEl.setAttribute('aria-hidden', 'true');
  }

  function setCompletionActive(index) {
    if (!completionActiveItems.length) return;
    var count = completionActiveItems.length;
    index = ((index % count) + count) % count;
    completionActiveIndex = index;
    var children = completionList.children;
    for (var i = 0; i < children.length; i++) {
      var active = i === index;
      children[i].classList.toggle('active', active);
      children[i].setAttribute('aria-selected', active ? 'true' : 'false');
    }
    if (children[index]) children[index].scrollIntoView({ block: 'nearest' });
  }

  function measureCompletionCharWidth() {
    var style = window.getComputedStyle(source);
    var font = style.fontSize + ' ' + style.fontFamily;
    if (!completionCanvas) completionCanvas = document.createElement('canvas');
    if (font !== completionFont) {
      completionFont = font;
      completionCanvas.font = font;
    }
    return completionCanvas.getContext('2d').measureText('MMMMMMMMMM').width / 10;
  }

  function positionCompletion(context) {
    if (!context || !completionEl) return;
    var style = window.getComputedStyle(source);
    var padLeft = parseFloat(style.paddingLeft) || 14;
    var padTop = parseFloat(style.paddingTop) || 10;
    var lineHeight = parseFloat(style.lineHeight) || 21;
    var before = source.value.slice(0, context.end);
    var lines = before.split('\n');
    var line = lines.length - 1;
    var col = lines[line].length;
    var charWidth = measureCompletionCharWidth();
    var x = padLeft + col * charWidth - source.scrollLeft;
    var y = padTop + (line + 1) * lineHeight - source.scrollTop;
    var host = source.parentNode;
    var maxX = Math.max(4, host.clientWidth - completionEl.offsetWidth - 4);
    var maxY = Math.max(4, host.clientHeight - completionEl.offsetHeight - 4);
    var top = y > maxY ? y - completionEl.offsetHeight - lineHeight : y;
    completionEl.style.left = Math.max(4, Math.min(x, maxX)) + 'px';
    completionEl.style.top = Math.max(4, Math.min(top, maxY)) + 'px';
  }

  function renderCompletion(context) {
    if (!completionEl) return;
    var items = completionCandidates(context);
    if (!items.length) { closeCompletion(); return; }
    completionActiveItems = items;
    completionActiveContext = context;
    completionActiveIndex = 0;
    completionList.innerHTML = '';
    for (var i = 0; i < items.length; i++) {
      (function (item, index) {
        var button = document.createElement('button');
        button.type = 'button';
        button.className = 'completion-item';
        button.setAttribute('role', 'option');
        button.setAttribute('data-index', String(index));
        var label = document.createElement('span');
        label.className = 'completion-label';
        label.textContent = item.label;
        var kind = document.createElement('span');
        kind.className = 'completion-kind';
        kind.textContent = item.kind;
        button.appendChild(label);
        button.appendChild(kind);
        button.addEventListener('mousedown', function (event) {
          event.preventDefault();
          acceptCompletion(index);
        });
        completionList.appendChild(button);
      })(items[i], i);
    }
    completionEl.hidden = false;
    completionEl.setAttribute('aria-hidden', 'false');
    completionOpen = true;
    setCompletionActive(0);
    positionCompletion(context);
  }

  function openCompletion() {
    var context = completionContext();
    if (!context) return;
    renderCompletion(context);
  }

  function refreshCompletion() {
    if (!completionOpen) return;
    var context = completionContext();
    if (!context) { closeCompletion(); return; }
    renderCompletion(context);
  }

  function acceptCompletion(index) {
    var item = completionActiveItems[index == null ? completionActiveIndex : index];
    if (!item) return;
    var context = completionContext();
    if (!context) { closeCompletion(); return; }
    var value = source.value;
    var replacement = item.insert;
    var caret = context.start + (item.cursor == null ? replacement.length : item.cursor);
    closeCompletion();
    lastTabInfo = null;
    source.value = value.slice(0, context.start) + replacement + value.slice(context.end);
    source.selectionStart = source.selectionEnd = caret;
    render();
    save();
    updateSendState();
    source.focus();
  }

  if (completionEl) {
    document.addEventListener('mousedown', function (event) {
      if (!completionOpen) return;
      if (completionEl.contains(event.target) || event.target === source) return;
      closeCompletion();
    });
    window.addEventListener('resize', function () { if (completionOpen) closeCompletion(); });
  }

    compileBtn.addEventListener('click', compile);
  downloadBtn.addEventListener('click', saveAs);
  loadBtn.addEventListener('click', function () { fileInput.click(); });
  fileInput.addEventListener('change', function () {
    var file = fileInput.files && fileInput.files[0];
    fileInput.value = '';
    loadLocalFile(file);
  });
  var openProjectBtn = document.getElementById('open-project');
  var folderInput = document.getElementById('folder-input');
  if (openProjectBtn && folderInput) {
    openProjectBtn.addEventListener('click', function () {
      if (staticMode) { folderInput.click(); return; }
      openBrowseDialog();
    });
    folderInput.addEventListener('change', function () {
      openProjectFolder(folderInput.files || []);
      folderInput.value = '';
    });
  }
  var browseUpBtn = document.getElementById('browse-up');
  if (browseUpBtn) browseUpBtn.addEventListener('click', function () {
    if (browseParent !== null) browseFolder(browseParent);
  });

  var settingsHomeSave = document.getElementById('settings-home-save');
  if (settingsHomeSave) settingsHomeSave.addEventListener('click', function () {
    postSettings({ home: document.getElementById('settings-home').value.trim() }, 'home enregistré');
  });
  var settingsHomeReset = document.getElementById('settings-home-reset');
  if (settingsHomeReset) settingsHomeReset.addEventListener('click', function () {
    postSettings({ home: '' }, 'home par défaut rétabli');
  });
  function mcpServerRow(config, expanded) {
    var row = document.createElement('div');
    row.className = 'mcp-row mcp-item' + (expanded === true ? '' : ' collapsed');
    var header = document.createElement('button');
    header.type = 'button';
    header.className = 'mcp-header';
    header.setAttribute('aria-expanded', expanded === true ? 'true' : 'false');
    var iconBadge = document.createElement('span');
    iconBadge.className = 'mcp-icon';
    var title = document.createElement('span');
    title.className = 'mcp-title';
    var chevron = document.createElement('span');
    chevron.className = 'mcp-chevron';
    header.appendChild(iconBadge);
    header.appendChild(title);
    header.appendChild(chevron);
    row.appendChild(header);

    var body = document.createElement('div');
    body.className = 'mcp-body';
    row.appendChild(body);
    function field(labelText, input) {
      var label = document.createElement('label');
      label.appendChild(document.createTextNode(labelText + ' '));
      label.appendChild(input);
      var p = document.createElement('p');
      p.appendChild(label);
      body.appendChild(p);
      return input;
    }
    var icon = document.createElement('input');
    icon.type = 'text'; icon.className = 'mcp-icon-input'; icon.maxLength = 8;
    icon.spellcheck = false; icon.placeholder = '🔌';
    icon.title = 'Emoji ou symbole affiché dans l\'en-tête replié (8 caractères au plus)';
    icon.value = (config && config.icon) || '🔌';
    field('Icône', icon);
    var name = document.createElement('input');
    name.type = 'text'; name.className = 'mcp-name'; name.spellcheck = false;
    name.placeholder = 'demo'; name.value = (config && config.name) || '';
    field('Nom', name);
    var command = document.createElement('input');
    command.type = 'text'; command.className = 'mcp-command'; command.spellcheck = false;
    command.placeholder = 'chemin absolu, ex. /home/gladen/.local/bin/uvx';
    command.value = (config && config.command) || '';
    field('Commande', command);
    var args = document.createElement('textarea');
    args.className = 'mcp-arguments'; args.rows = 2; args.spellcheck = false;
    args.placeholder = 'un argument par ligne, ex. arxiv-mcp-server';
    args.value = ((config && config.arguments) || []).join('\n');
    field('Arguments', args);
    var enabledLabel = document.createElement('label');
    var enabled = document.createElement('input');
    enabled.type = 'checkbox'; enabled.className = 'mcp-enabled';
    enabled.checked = !config || config.enabled !== false;
    enabledLabel.appendChild(enabled);
    enabledLabel.appendChild(document.createTextNode(' Activé'));
    body.appendChild(enabledLabel);
    var buttons = document.createElement('p');
    buttons.className = 'settings-buttons';
    var test = document.createElement('button');
    test.type = 'button'; test.className = 'mcp-test'; test.textContent = 'Tester';
    var remove = document.createElement('button');
    remove.type = 'button'; remove.className = 'mcp-remove'; remove.textContent = 'Retirer';
    buttons.appendChild(test); buttons.appendChild(remove);
    body.appendChild(buttons);
    var status = document.createElement('p');
    status.className = 'settings-hint mcp-status';
    body.appendChild(status);

    function syncHeader() {
      iconBadge.textContent = icon.value.trim() || '🔌';
      var label = name.value.trim() || 'Serveur MCP sans nom';
      if (!enabled.checked) label += ' (désactivé)';
      title.textContent = label;
      row.classList.toggle('mcp-disabled', !enabled.checked);
    }
    function setExpanded(value) {
      row.classList.toggle('collapsed', !value);
      header.setAttribute('aria-expanded', value ? 'true' : 'false');
      chevron.textContent = value ? '▾' : '▸';
    }
    header.addEventListener('click', function () {
      setExpanded(row.classList.contains('collapsed'));
    });
    icon.addEventListener('input', syncHeader);
    name.addEventListener('input', syncHeader);
    enabled.addEventListener('change', syncHeader);
    test.addEventListener('click', function () {
      if(!confirm('Tester ce programme local ? '+command.value+' '+args.value))return;
      test.disabled = true;
      status.textContent = 'démarrage du serveur MCP…';
      status.style.color = '';
      fetch('api/mcp/test', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          project:scope, name: name.value.trim(),
          icon: icon.value.trim(),
          command: command.value.trim(),
          arguments: args.value.split(/\r?\n/).map(function (s) { return s.trim(); }).filter(Boolean),
          enabled: enabled.checked
        })
      }).then(function (response) {
        return response.json().catch(function () { return { ok: false, error: 'HTTP ' + response.status }; });
      }).then(function (data) {
        if (!data || !data.ok) throw new Error((data && data.error) || 'test impossible');
        var names = (data.tools || []).map(function (tool) { return tool.name; });
        status.textContent = 'OK — ' + names.length + ' outil(s)' +
          (data.protocolVersion ? ' (MCP ' + data.protocolVersion + ')' : '') +
          (names.length ? ' : ' + names.join(', ') : '');
        status.style.color = '#2f8f46';
      }).catch(function (error) {
        status.textContent = 'échec : ' + (error.message || 'test impossible');
        status.style.color = '#b23b3b';
      }).finally(function () { test.disabled = false; });
    });
    remove.addEventListener('click', function () { row.remove(); });
    syncHeader();
    setExpanded(expanded === true);
    return row;
  }

  function renderMcpServers(servers) {
    var list = document.getElementById('settings-mcp-list');
    if (!list) return;
    list.innerHTML = '';
    (servers || []).forEach(function (server) { list.appendChild(mcpServerRow(server, false)); });
  }

  function collectMcpServers() {
    var list = document.getElementById('settings-mcp-list');
    if (!list) return [];
    var servers = [];
    var rows = list.querySelectorAll('.mcp-row');
    for (var i = 0; i < rows.length; i++) {
      var row = rows[i];
      var name = row.querySelector('.mcp-name').value.trim();
      var command = row.querySelector('.mcp-command').value.trim();
      if (!name && !command) continue;
      var argumentsList = row.querySelector('.mcp-arguments').value.split(/\r?\n/)
        .map(function (s) { return s.trim(); }).filter(function (s) { return s.length > 0; });
      servers.push({
        name: name,
        icon: row.querySelector('.mcp-icon-input').value.trim(),
        command: command,
        arguments: argumentsList,
        enabled: row.querySelector('.mcp-enabled').checked
      });
    }
    return servers;
  }

  var settingsAssistantSave = document.getElementById('settings-assistant-save');
  if (settingsAssistantSave) settingsAssistantSave.addEventListener('click', function () {
    var reasoning = document.getElementById('settings-assistant-reasoning');
    var maxTokensInput = document.getElementById('settings-assistant-max-tokens');
    var maxTokens = maxTokensInput ? parseInt(maxTokensInput.value, 10) : 4096;
    if (!isFinite(maxTokens) || maxTokens < 64) maxTokens = 0;
    var payload = {
      assistantUrl: document.getElementById('settings-assistant-url').value.trim(),
      assistantModel: document.getElementById('settings-assistant-model').value.trim(),
      assistantReasoningEffort: reasoning ? reasoning.value : '',
      assistantMaxTokens: maxTokens,
      mcpServers: collectMcpServers()
    };
    var key = document.getElementById('settings-assistant-key').value.trim();
    if (key) payload.assistantApiKey = key;
    postSettings(payload, 'assistant enregistré').then(function (data) { if (data) loadAssistantConfig(); });
  });
  var mcpPresets = {};
  function updateMcpPresetNote() {
    var select = document.getElementById('settings-mcp-preset');
    var note = document.getElementById('settings-mcp-preset-note');
    if (!select || !note) return;
    var preset = mcpPresets[select.value];
    if (!preset) {
      note.textContent = 'Choisissez un serveur dans la liste (arXiv, PubMed, fetch…) puis cliquez sur « Ajouter ce serveur MCP » : nom, icône, commande et arguments sont préremplis. « Personnalisé » crée un serveur vide à configurer à la main.';
      return;
    }
    note.textContent = (preset.description || '') +
      (preset.command ? ' Commande résolue : ' + preset.command : '');
  }
  function loadMcpPresets() {
    var select = document.getElementById('settings-mcp-preset');
    if (!select) return Promise.resolve();
    var previous = select.value || 'custom';
    select.innerHTML = '';
    var custom = document.createElement('option');
    custom.value = 'custom';
    custom.textContent = 'Personnalisé (configuration manuelle)';
    select.appendChild(custom);
    mcpPresets = {};
    return fetch('api/mcp/presets', { cache: 'no-store' })
      .then(function (response) { return response.json(); })
      .then(function (data) {
        if (!data || !data.ok) return;
        (data.presets || []).forEach(function (preset) {
          if (!preset || !preset.id) return;
          mcpPresets[preset.id] = preset;
          var option = document.createElement('option');
          option.value = preset.id;
          option.textContent = preset.label || preset.id;
          select.appendChild(option);
        });
        if (mcpPresets[previous]) select.value = previous;
        else select.value = 'custom';
        updateMcpPresetNote();
      }).catch(function () { /* catalogue indisponible : « Personnalisé » reste utilisable */ });
  }

  function uniqueMcpRowName(base) {
    var list = document.getElementById('settings-mcp-list');
    var taken = {};
    if (list) {
      var inputs = list.querySelectorAll('.mcp-name');
      for (var i = 0; i < inputs.length; i++)
        taken[inputs[i].value.trim().toLowerCase()] = true;
    }
    var name = (base || 'mcp').trim() || 'mcp';
    if (!taken[name.toLowerCase()]) return name;
    var n = 2;
    while (taken[(name + '-' + n).toLowerCase()]) n++;
    return name + '-' + n;
  }
  var settingsMcpPreset = document.getElementById('settings-mcp-preset');
  if (settingsMcpPreset) settingsMcpPreset.addEventListener('change', updateMcpPresetNote);
  var settingsMcpAdd = document.getElementById('settings-mcp-add');
  if (settingsMcpAdd) settingsMcpAdd.addEventListener('click', function () {
    var list = document.getElementById('settings-mcp-list');
    if (!list) return;
    var select = document.getElementById('settings-mcp-preset');
    var preset = select ? mcpPresets[select.value] : null;
    var config = preset ? {
      name: uniqueMcpRowName(preset.name || 'mcp'), icon: preset.icon, command: preset.command,
      arguments: preset.arguments || [], enabled: preset.enabled !== false
    } : null;
    var row = mcpServerRow(config, true);
    list.appendChild(row);
    if (typeof row.scrollIntoView === 'function') row.scrollIntoView({ block: 'nearest' });
    if (preset) {
      var test = row.querySelector('.mcp-test');
      if (test) test.focus();
    } else {
      var input = row.querySelector('.mcp-name');
      if (input) input.focus();
    }
  });
  var settingsAiHelpOpen = document.getElementById('settings-ai-help-open');
  if (settingsAiHelpOpen) settingsAiHelpOpen.addEventListener('click', function () {
    var dialog = document.getElementById('settings-ai-help-dialog');
    if (!dialog) return;
    if (dialog.open) dialog.close(); else dialog.showModal();
  });
  var settingsAssistantDetect = document.getElementById('settings-assistant-detect');
  if (settingsAssistantDetect) settingsAssistantDetect.addEventListener('click', function () { detectAssistantModels(); });
  var settingsAssistantTest = document.getElementById('settings-assistant-test');
  if (settingsAssistantTest) settingsAssistantTest.addEventListener('click', function () { testAssistantConnection(); });
  var settingsAssistantModel = document.getElementById('settings-assistant-model');
  if (settingsAssistantModel) settingsAssistantModel.addEventListener('change', function () { updateAssistantReasoningOptions(''); });
  var styleTheme = document.getElementById('style-theme');
  if (styleTheme) styleTheme.addEventListener('change', function () {
    styleSettings.theme = STYLE_THEMES.indexOf(styleTheme.value) >= 0 ? styleTheme.value : 'light';
    saveStyleSettings();
  });
  var styleSyntax = document.getElementById('style-syntax');
  if (styleSyntax) styleSyntax.addEventListener('change', function () {
    styleSettings.syntax = STYLE_SYNTAX.indexOf(styleSyntax.value) >= 0 ? styleSyntax.value : 'default';
    saveStyleSettings();
  });
  var styleFont = document.getElementById('style-font');
  if (styleFont) styleFont.addEventListener('change', function () {
    styleSettings.font = STYLE_FONTS[styleFont.value] ? styleFont.value : 'system';
    saveStyleSettings();
  });
  var styleSize = document.getElementById('style-size');
  if (styleSize) styleSize.addEventListener('change', function () {
    var size = parseInt(styleSize.value, 10);
    if (!isFinite(size)) size = STYLE_DEFAULTS.size;
    styleSettings.size = Math.max(9, Math.min(28, size));
    saveStyleSettings();
  });
  var styleReset = document.getElementById('style-reset');
  if (styleReset) styleReset.addEventListener('click', function () {
    styleSettings = Object.assign({}, STYLE_DEFAULTS);
    saveStyleSettings();
  });
  syncStyleControls();

  var settingsAssistantClear = document.getElementById('settings-assistant-clear-key');
  if (settingsAssistantClear) settingsAssistantClear.addEventListener('click', function () {
    postSettings({ clearAssistantApiKey: true }, 'clé effacée').then(function (data) { if (data) loadAssistantConfig(); });
  });

  var settingsTabButtons = document.querySelectorAll('#settings-tabs button');
  for (var st = 0; st < settingsTabButtons.length; st++) {
    settingsTabButtons[st].addEventListener('click', function () {
      if (this.disabled) return;
      switchSettingsTab(this.getAttribute('data-settings-tab'));
    });
  }
  function setFileTypesMessage(text, kind) {
    var el = document.getElementById('settings-filetypes-message');
    if (!el) return;
    el.textContent = text || '';
    el.className = 'settings-message' + (kind ? ' ' + kind : '');
  }
  var filetypesSaveBtn = document.getElementById('settings-filetypes-save');
  if (filetypesSaveBtn) filetypesSaveBtn.addEventListener('click', function () {
    var content = document.getElementById('settings-filetypes').value;
    filetypesSaveBtn.disabled = true;
    fetch('api/filetypes', { method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content: content }) })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200 || !result.data || !result.data.ok)
          throw new Error((result.data && result.data.error) || 'enregistrement refusé');
        fileTypesState = { path: result.data.path || '', isDefault: result.data.isDefault !== false,
          content: result.data.content || '' };
        fileTypes = parseFileTypesContent(fileTypesState.content);
        if (!fileTypes.length) fileTypes = defaultFileTypes();
        renderFileTypeControls();
        renderProject();
        setFileTypesMessage('types de fichiers enregistrés (' + fileTypes.length + ' types)', 'ok');
      })
      .catch(function (error) { setFileTypesMessage('échec : ' + error.message, 'bad'); })
      .finally(function () { filetypesSaveBtn.disabled = staticMode; });
  });
  var filetypesResetBtn = document.getElementById('settings-filetypes-reset');
  if (filetypesResetBtn) filetypesResetBtn.addEventListener('click', function () {
    fetch('api/filetypes', { method: 'DELETE' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200 || !result.data || !result.data.ok)
          throw new Error((result.data && result.data.error) || 'réinitialisation refusée');
        fileTypesState = { path: result.data.path || '', isDefault: result.data.isDefault !== false,
          content: result.data.content || '' };
        fileTypes = parseFileTypesContent(fileTypesState.content);
        if (!fileTypes.length) fileTypes = defaultFileTypes();
        renderFileTypeControls();
        renderProject();
        setFileTypesMessage('types par défaut rétablis', 'ok');
      })
      .catch(function (error) { setFileTypesMessage('échec : ' + error.message, 'bad'); });
  });

  // ---------------------------------------------------------------- création, dossier, déplacement

  var createPendingType = null;
  var createResourceBtn = document.getElementById('create-resource');
  var createDialog = document.getElementById('create-dialog');
  function populateCreateDialog() {
    var project = currentProject ? projectInfo[currentProject] : null;
    if (!project) return;
    var select = document.getElementById('create-type-select');
    select.innerHTML = '';
    var creatable = fileTypes.filter(function (type) { return type.editable; });
    if (!creatable.length) creatable = defaultFileTypes().filter(function (type) { return type.editable; });
    creatable = creatable.slice().sort(function (a, b) {
      return String(a.label || a.name || '').localeCompare(String(b.label || b.name || ''), 'fr', { sensitivity: 'base' });
    });
    createPendingType = creatable[0] || null;
    creatable.forEach(function (type, index) {
      var option = document.createElement('option');
      option.value = String(index);
      option.textContent = type.label;
      option.title = (type.template || '').split('\n')[0].slice(0, 80) || type.label;
      select.appendChild(option);
    });
    select.onchange = function () {
      createPendingType = creatable[parseInt(select.value, 10)] || creatable[0] || null;
      var nameInput = document.getElementById('create-name');
      if (!nameInput.value.trim() || nameInput.dataset.auto === '1') {
        nameInput.value = 'nouveau' + createPendingType.extensions[0];
        nameInput.dataset.auto = '1';
      }
    };
    var nameInput = document.getElementById('create-name');
    nameInput.value = createPendingType ? 'nouveau' + createPendingType.extensions[0] : '';
    nameInput.dataset.auto = '1';
    fillFolderSelect(document.getElementById('create-folder-select'), project.directories || [], null);
  }
  if (createResourceBtn && createDialog) {
    createResourceBtn.addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !writableMode(project)) { setStatus('création indisponible pour ce projet', 'bad'); return; }
      populateCreateDialog();
      openDialog(createDialog);
    });
    document.getElementById('create-name').addEventListener('input', function () { this.dataset.auto = '0'; });
    document.getElementById('create-confirm').addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !createPendingType) return;
      var name = document.getElementById('create-name').value.trim();
      if (!name) { setStatus('nom de fichier manquant', 'bad'); return; }
      if (!/\.[A-Za-z0-9]+$/.test(name)) name += createPendingType.extensions[0];
      var folder = document.getElementById('create-folder-select').value;
      var fullName = folder ? folder + '/' + name : name;
      var button = this;
      button.disabled = true;
      mutateProject(project, 'create', { name: fullName, content: createPendingType.template || '' })
        .then(function () {
          if (createDialog.open) createDialog.close();
          setStatus('fichier créé : ' + fullName, 'ok');
          openFileTab(fullName);
        })
        .catch(function (error) { setStatus('création impossible : ' + error.message, 'bad'); })
        .finally(function () { button.disabled = false; });
    });
  }

  var createFolderBtn = document.getElementById('create-folder');
  var folderDialog = document.getElementById('folder-dialog');
  if (createFolderBtn && folderDialog) {
    createFolderBtn.addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !writableMode(project)) { setStatus('création de dossier indisponible pour ce projet', 'bad'); return; }
      fillFolderSelect(document.getElementById('folder-parent-select'), project.directories || [], null);
      document.getElementById('folder-name-input').value = '';
      openDialog(folderDialog);
    });
    document.getElementById('folder-confirm').addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      var name = document.getElementById('folder-name-input').value.trim();
      if (!project || !name) { setStatus('nom de dossier manquant', 'bad'); return; }
      var parent = document.getElementById('folder-parent-select').value;
      var fullName = parent ? parent + '/' + name : name;
      var button = this;
      button.disabled = true;
      mutateProject(project, 'folder', { name: fullName })
        .then(function () {
          if (folderDialog.open) folderDialog.close();
          setStatus('dossier créé : ' + fullName, 'ok');
        })
        .catch(function (error) { setStatus('création du dossier impossible : ' + error.message, 'bad'); })
        .finally(function () { button.disabled = false; });
    });
  }

  var addChoiceDialog = document.getElementById('add-choice-dialog');
  var linkDialog = document.getElementById('link-dialog');
  var addFileDialog = document.getElementById('add-file-dialog');
  var addFileState = { home: '', path: '', parent: null, selected: null, selectedName: '' };

  function resetAddFileSelection() {
    addFileState.selected = null;
    addFileState.selectedName = '';
    var selected = document.getElementById('addfile-selected');
    if (selected) selected.textContent = 'Aucun fichier sélectionné.';
    var message = document.getElementById('addfile-message');
    if (message) message.textContent = '';
  }

  function addFileBrowse(path) {
    var list = document.getElementById('addfile-list');
    var message = document.getElementById('addfile-message');
    if (!list) return;
    resetAddFileSelection();
    if (message) message.textContent = 'lecture…';
    fetch('api/home/browse?path=' + encodeURIComponent(path || ''), { cache: 'no-store' })
      .then(function (response) {
        return response.json().then(function (data) { return { status: response.status, data: data }; });
      })
      .then(function (result) {
        if (result.status !== 200) throw new Error((result.data && result.data.error) || 'lecture refusée');
        var data = result.data;
        addFileState.home = data.home || '';
        addFileState.path = data.location || data.path || '';
        addFileState.parent = data.parent;
        document.getElementById('addfile-home-path').textContent = addFileState.home;
        document.getElementById('addfile-current').textContent = addFileState.path;
        document.getElementById('addfile-up').disabled = data.parent === null;
        list.innerHTML = '';
        var count = 0;
        (data.entries || []).forEach(function (entry) {
          var entryPath = addFileState.path.replace(/\/$/, '') + '/' + entry.name;
          var li = document.createElement('li');
          var button = document.createElement('button');
          button.type = 'button';
          button.className = 'browse-entry';
          button.textContent = '📁 ' + entry.name;
          button.addEventListener('click', function () { addFileBrowse(entryPath); });
          li.appendChild(button);
          list.appendChild(li);
          count++;
        });
        (data.files || []).forEach(function (file) {
          var li = document.createElement('li');
          var button = document.createElement('button');
          button.type = 'button';
          button.className = 'browse-entry browse-entry-file addfile-file';
          button.textContent = '📄 ' + file.name;
          button.title = file.name + ' · ' + Math.max(1, Math.round((file.size || 0) / 1024)) + ' Ko';
          button.addEventListener('click', function () {
            var active = list.querySelectorAll('.addfile-file.active');
            for (var i = 0; i < active.length; i++) active[i].classList.remove('active');
            button.classList.add('active');
            var fullPath = addFileState.path.replace(/\/$/, '') + '/' + file.name;
            addFileState.selected = fullPath;
            addFileState.selectedName = file.name;
            document.getElementById('addfile-selected').textContent = 'Fichier sélectionné : ' + fullPath;
          });
          li.appendChild(button);
          list.appendChild(li);
          count++;
        });
        if (!count) list.innerHTML = '<li class="browse-empty">dossier vide</li>';
        if (message) message.textContent = 'Cliquez sur un fichier pour le sélectionner puis sur « Ajouter le fichier sélectionné ».';
      })
      .catch(function (error) {
        if (message) message.textContent = error.message || 'lecture impossible';
      });
  }

  function openAddFileDialog() {
    if (!addFileDialog) return;
    var symlinkBox = document.getElementById('addfile-symlink');
    if (symlinkBox) symlinkBox.checked = false;
    resetAddFileSelection();
    openDialog(addFileDialog);
    addFileBrowse('');
  }

  if (addFileDialog) {
    document.getElementById('addfile-up').addEventListener('click', function () {
      if (addFileState.parent !== null) addFileBrowse(addFileState.parent);
    });
    document.getElementById('addfile-confirm').addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !writableMode(project)) { setStatus('ajout indisponible pour ce projet', 'bad'); return; }
      if (!addFileState.selected) {
        document.getElementById('addfile-message').textContent = 'Aucun fichier sélectionné : cliquez sur un fichier dans la liste, ou entrez dans un dossier.';
        return;
      }
      var symlink = document.getElementById('addfile-symlink').checked;
      var button = this;
      button.disabled = true;
      mutateProject(project, 'attach', {
        source: addFileState.selected,
        name: '',
        symlink: symlink
      }).then(function () {
        if (addFileDialog.open) addFileDialog.close();
        setStatus((symlink ? 'lien symbolique ajouté : ' : 'fichier ajouté : ') + addFileState.selectedName, 'ok');
      }).catch(function (error) {
        document.getElementById('addfile-message').textContent = 'ajout impossible : ' + error.message;
        setStatus('ajout impossible : ' + error.message, 'bad');
      }).finally(function () { button.disabled = false; });
    });
  }

  if (addChoiceDialog) {
    document.getElementById('add-choice-file').addEventListener('click', function () {
      if (addChoiceDialog.open) addChoiceDialog.close();
      openAddFileDialog();
    });
    document.getElementById('add-choice-url').addEventListener('click', function () {
      if (addChoiceDialog.open) addChoiceDialog.close();
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !writableMode(project)) { setStatus('ajout d’URL indisponible pour ce projet', 'bad'); return; }
      document.getElementById('link-name').value = '';
      document.getElementById('link-url').value = 'https://';
      openDialog(linkDialog);
    });
  }
  if (linkDialog) {
    document.getElementById('link-confirm').addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project) return;
      var name = document.getElementById('link-name').value.trim();
      var url = document.getElementById('link-url').value.trim();
      if (!name) { setStatus('titre du lien manquant', 'bad'); return; }
      if (!/^https?:\/\//i.test(url)) { setStatus('URL invalide : http:// ou https:// attendu', 'bad'); return; }
      var button = this;
      button.disabled = true;
      mutateProject(project, 'add-link', { name: name, url: url })
        .then(function () {
          if (linkDialog.open) linkDialog.close();
          setStatus('lien ajouté : ' + name, 'ok');
        })
        .catch(function (error) { setStatus('ajout du lien impossible : ' + error.message, 'bad'); })
        .finally(function () { button.disabled = false; });
    });
  }

  var moveDialog = document.getElementById('move-dialog');
  var moveConfirmBtn = document.getElementById('move-confirm');
  if (moveConfirmBtn && moveDialog) moveConfirmBtn.addEventListener('click', function () {
    var pending = moveDialog._pending;
    if (!pending) return;
    var target = document.getElementById('move-target-select').value;
    moveConfirmBtn.disabled = true;
    mutateProject(pending.project, 'move', { source: pending.source, target: target })
      .then(function () {
        if (moveDialog.open) moveDialog.close();
        setStatus('déplacé : ' + pending.source + ' → ' + (target || 'racine'), 'ok');
      })
      .catch(function (error) { setStatus('déplacement impossible : ' + error.message, 'bad'); })
      .finally(function () { moveConfirmBtn.disabled = false; });
  });

  var editorTabButton = document.getElementById('file-tab-editor');
  if (editorTabButton) editorTabButton.addEventListener('click', function () { activateFileTab('editor'); });
  var addResourceBtn = document.getElementById('add-resource');
  if (addResourceBtn) {
    addResourceBtn.addEventListener('click', function () {
      var project = currentProject ? projectInfo[currentProject] : null;
      if (!project || !writableMode(project)) { setStatus('ajout indisponible pour ce projet', 'bad'); return; }
      if (addChoiceDialog) openDialog(addChoiceDialog);
    });
  }
  var createProjectBtn = document.getElementById('create-project');
  if (createProjectBtn) createProjectBtn.addEventListener('click', function () {
    if (staticMode) { setStatus('création de projet indisponible en export statique', 'bad'); return; }
    var dialog = document.getElementById('project-dialog');
    if (!dialog) return;
    document.getElementById('project-id').value = '';
    document.getElementById('project-title').value = '';
    document.getElementById('project-description').value = '';
    var withScript = source.value.trim().length > 0;
    document.getElementById('project-dialog-message').innerHTML =
      'Nouveau projet PAUL : dossier <code>NetBioDyn_Models/Projects/&lt;Id&gt;</code> et descripteur ' +
      '<code>&lt;Id&gt;.paul</code>' +
      (withScript ? ' ; le script courant devient <code>&lt;Id&gt;.ni</code>.' : ' ; aucun script .ni (éditeur vide).');
    dialog._pending = null;
    openDialog(dialog);
  });

  var projectCreateBtn = document.getElementById('project-create');
  if (projectCreateBtn) projectCreateBtn.addEventListener('click', function () {
    var dialog = document.getElementById('project-dialog');
    var pending = dialog._pending || null;
    var id = document.getElementById('project-id').value.trim();
    var payload = {
      id: id,
      title: document.getElementById('project-title').value.trim(),
      description: document.getElementById('project-description').value.trim(),
      script: '',
      source: null
    };
    if (pending && pending.fileName) {
      payload.script = pending.fileName;
      payload.source = pending.text || '';
    } else if (source.value.trim().length > 0) {
      payload.script = id + '.ni';
      payload.source = source.value;
    }
    fetch('api/projects/create', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload)
    }).then(function (response) {
      return response.json().then(function (data) { return { status: response.status, data: data }; });
    }).then(function (result) {
      if (result.status !== 200 && result.status !== 201) {
        setStatus((result.data && result.data.error) || 'création refusée', 'bad');
        return;
      }
      dialog.close();
      dialog._pending = null;
      loadExamples();
      loadProjects().then(function () {
        setProject(payload.id);
        setStatus('projet créé : ' + payload.id, 'ok');
      });
    }).catch(function (error) { setStatus('création impossible : ' + error.message, 'bad'); });
  });
  if (sendBtn) sendBtn.addEventListener('click', sendToNetBioDyn);
  var saveScriptBtn = document.getElementById('save-script');
  if (saveScriptBtn) saveScriptBtn.addEventListener('click', function () {
    saveScriptToProject(false).catch(function () { /* signalé */ });
  });

  var tabButtons = document.querySelectorAll('.tabs button');
  for (var i = 0; i < tabButtons.length; i++) {
    tabButtons[i].addEventListener('click', function () {
      activateTab(this.getAttribute('data-tab'));
    });
  }

  // ---------------------------------------------------------------- persistance

  function save() {
    try {
      localStorage.setItem(draftKey(), source.value);
    } catch (error) { /* mode privé : on continue sans persistance */ }
  }

  function restore() {
    var saved = null;
    try { saved = localStorage.getItem(draftKey()); } catch (error) { saved = null; }
    if (linked) {
      // session liée sans source transmise : on part d'un éditeur vide, pas du brouillon autonome
      source.value = saved || '';
      return;
    }
    source.value = saved || [
      '// Bienvenue dans l\'atelier PAUL (langage NISMA).',
      '// Ctrl+Entrée compile, Ctrl+S enregistre le .nbd2.',
      '',
      '# declare',
      '- grid 50 50',
      '- seed 42',
      '- agent Cell [Lime] walls',
      '',
      '# model',
      '- Birth: Cell spawns when finds 3 Cell',
      '- Death: Cell dies when finds Cell < 2 or finds Cell > 3',
      '',
      '# start',
      '- 178 Cell random',
      ''
    ].join('\n');
  }

  /* ---- aide du langage -------------------------------------------------- */

  var helpNav = document.getElementById('help-nav');
  var helpBody = document.getElementById('help-body');
  var helpIndex = document.getElementById('help-index');
  var helpSearch = document.getElementById('help-search');
  var helpToggle = document.getElementById('help-toggle');
  var helpTopics = null;
  var helpChapters = [];
  var helpAllOpen = false;

  function normalize(text) {
    var lower = (text || '').toLowerCase();
    if (lower.normalize) lower = lower.normalize('NFD').replace(/[\u0300-\u036f]/g, '');
    return lower;
  }

  /* Le HTML rendu est plat : chaque titre est regroupé avec ce qui le suit dans un
     <details>. On obtient des sections repliables sans toucher au Markdown, et un
     sommaire qui connaît la hiérarchie des titres. */
  function structureHelp() {
    var nodes = Array.prototype.slice.call(helpBody.childNodes);
    helpBody.innerHTML = '';
    helpChapters = [];

    var stack = [{ level: 1, el: helpBody }];
    for (var i = 0; i < nodes.length; i++) {
      var node = nodes[i];
      if (!(node.nodeType === 1 && /^H[1-3]$/.test(node.tagName))) {
        stack[stack.length - 1].el.appendChild(node);
        continue;
      }

      var level = parseInt(node.tagName.charAt(1), 10);
      if (level === 1) {
        var title = document.createElement('h1');
        title.className = 'doc-title';
        title.textContent = node.textContent;
        helpBody.appendChild(title);
        stack = [{ level: 1, el: helpBody }];
        continue;
      }

      while (stack.length > 1 && stack[stack.length - 1].level >= level) stack.pop();

      var details = document.createElement('details');
      details.className = 'chapter lvl-' + level;
      var summary = document.createElement('summary');
      summary.textContent = node.textContent;
      details.appendChild(summary);
      var body = document.createElement('div');
      body.className = 'chapter-body';
      details.appendChild(body);
      stack[stack.length - 1].el.appendChild(details);
      stack.push({ level: level, el: body });

      helpChapters.push({
        level: level,
        text: node.textContent,
        key: normalize(node.textContent),
        details: details
      });
    }

    for (var c = 0; c < helpChapters.length; c++)
      helpChapters[c].body = normalize(helpChapters[c].details.textContent);
  }

  function buildHelpIndex() {
    helpIndex.innerHTML = '';
    for (var i = 0; i < helpChapters.length; i++) {
      (function (chapter, index) {
        var item = document.createElement('button');
        item.className = 'index-item lvl-' + chapter.level;
        item.textContent = chapter.text;
        item.setAttribute('data-i', String(index));
        item.title = chapter.text;
        item.addEventListener('click', function () { revealChapter(index); });
        helpIndex.appendChild(item);
      })(helpChapters[i], i);
    }
  }

  function revealChapter(index) {
    var chapter = helpChapters[index];
    if (!chapter) return;
    var node = chapter.details;
    while (node) {
      if (node.tagName === 'DETAILS') node.open = true;
      node = node.parentElement;
    }
    chapter.details.scrollIntoView({ block: 'start' });
    var items = helpIndex.querySelectorAll('.index-item');
    for (var i = 0; i < items.length; i++) items[i].classList.toggle('active', i === index);
  }

  /* Recherche : le sommaire se filtre sur le titre *et* sur le texte de la section. */
  function filterHelp() {
    var query = normalize(helpSearch.value).trim();
    var items = helpIndex.querySelectorAll('.index-item');
    var matches = [];
    for (var i = 0; i < items.length; i++) {
      var chapter = helpChapters[i];
      var match = !query || chapter.key.indexOf(query) >= 0 || chapter.body.indexOf(query) >= 0;
      items[i].classList.toggle('hidden', !match);
      if (match && query) matches.push(i);
    }
    if (matches.length === 1) revealChapter(matches[0]);
  }

  function setAllChapters(open) {
    helpAllOpen = open;
    var all = helpBody.querySelectorAll('details.chapter');
    for (var i = 0; i < all.length; i++) all[i].open = open;
    helpToggle.textContent = open ? 'Tout replier' : 'Tout déplier';
  }

  function showHelpTopic(index) {
    if (!helpTopics || !helpTopics[index]) return;
    helpBody.innerHTML = helpTopics[index].html;
    structureHelp();
    buildHelpIndex();
    helpSearch.value = '';
    setAllChapters(false);
    var chips = helpNav.querySelectorAll('button');
    for (var i = 0; i < chips.length; i++) chips[i].classList.toggle('active', i === index);
  }

  function useHelpData(data) {
    helpTopics = (data && data.topics) || [];
    helpNav.innerHTML = '';
    for (var i = 0; i < helpTopics.length; i++) {
      (function (topic, index) {
        var chip = document.createElement('button');
        chip.textContent = topic.title;
        chip.addEventListener('click', function () { showHelpTopic(index); });
        helpNav.appendChild(chip);
      })(helpTopics[i], i);
    }
    if (helpTopics.length) showHelpTopic(0);
  }

  function loadHelp() {
    if (helpTopics) return;
    helpTopics = [];
    function fromServer() {
      fetch(staticMode ? 'data/help.json' : 'api/help')
        .then(function (response) { return response.json(); })
        .then(useHelpData)
        .catch(function () {
          helpBody.innerHTML = '<p class="empty">Aide indisponible : le serveur ne répond pas.</p>';
        });
    }
    if (window.PAUL_I18N && window.PAUL_I18N.ready) {
      window.PAUL_I18N.ready.then(function (api) {
        var topics = api && api.helpTopics ? api.helpTopics() : null;
        if (topics && topics.length) useHelpData({ topics: topics });
        else fromServer();
      });
    } else {
      fromServer();
    }
  }

  if (helpSearch) helpSearch.addEventListener('input', filterHelp);
  if (helpToggle) helpToggle.addEventListener('click', function () { setAllChapters(!helpAllOpen); });

  /* ---- tutoriels -------------------------------------------------------- */

  var tutorialButton = document.getElementById('tutorials');
  var tutorialDialog = document.getElementById('tutorial-dialog');
  var tutorialList = document.getElementById('tutorial-list');
  var tutorialContent = document.getElementById('tutorial-content');
  var tutorialsAsked = false;

  function openDialog(dialog) {
    if (!dialog || dialog.open) return;
    if (typeof dialog.showModal === 'function') dialog.showModal();
    else dialog.setAttribute('open', 'open');
  }

  function useScript(code) {
    closeCompletion();
    source.value = code.replace(/\s+$/, '') + '\n';
    render();
    save();
    if (tutorialDialog && tutorialDialog.open) tutorialDialog.close();
    setStatus('script chargé dans l\'éditeur');
  }

  /* Un bouton sur chaque modèle complet : le tutoriel montre, l'éditeur essaie. */
  function addEditorButtons(root) {
    var blocks = root.querySelectorAll('pre[data-lang="ni"]');
    for (var i = 0; i < blocks.length; i++) {
      (function (pre) {
        var box = document.createElement('div');
        box.className = 'code-box';
        pre.parentNode.insertBefore(box, pre);
        box.appendChild(pre);
        var button = document.createElement('button');
        button.className = 'code-open';
        button.textContent = (window.PAUL_I18N && window.PAUL_I18N.t) ? window.PAUL_I18N.t("Ouvrir dans l'éditeur") : "Ouvrir dans l'éditeur";
        button.addEventListener('click', function () { useScript(pre.textContent); });
        box.appendChild(button);
      })(blocks[i]);
    }
  }

  function moduleTutorial(id) {
    var api = window.PAUL_I18N;
    var list = api && api.tutorials ? api.tutorials() : null;
    if (!list) return null;
    for (var i = 0; i < list.length; i++) if (list[i].id === id) return list[i];
    return null;
  }

  function showTutorial(id, item) {
    var items = tutorialList.querySelectorAll('button');
    for (var i = 0; i < items.length; i++) items[i].classList.toggle('active', items[i] === item);
    var fromModule = moduleTutorial(id);
    if (fromModule && fromModule.html) {
      tutorialContent.innerHTML = fromModule.html;
      tutorialContent.scrollTop = 0;
      addEditorButtons(tutorialContent);
      return;
    }
    tutorialContent.innerHTML = '<p class="empty">Chargement…</p>';
    fetch((staticMode ? 'data/tutorials/' : 'api/tutorials/') + encodeURIComponent(id) +
      (staticMode ? '.json' : ''))
      .then(function (response) { return response.json(); })
      .then(function (data) {
        tutorialContent.innerHTML = data.html;
        tutorialContent.scrollTop = 0;
        addEditorButtons(tutorialContent);
      })
      .catch(function () {
        tutorialContent.innerHTML = '<p class="empty">Tutoriel indisponible.</p>';
      });
  }

  function installTutorialList(list) {
    tutorialList.innerHTML = '';
    for (var i = 0; i < list.length; i++) {
      (function (tutoriel, first) {
        var item = document.createElement('button');
        item.className = 'tutorial-item';
        var title = document.createElement('strong');
        title.textContent = tutoriel.title;
        var summary = document.createElement('span');
        summary.textContent = tutoriel.summary;
        item.appendChild(title);
        item.appendChild(summary);
        item.addEventListener('click', function () { showTutorial(tutoriel.id, item); });
        tutorialList.appendChild(item);
        if (first) showTutorial(tutoriel.id, item);
      })(list[i], i === 0);
    }
    if (!list.length) tutorialList.innerHTML = '<p class="empty">Aucun tutoriel.</p>';
  }

  function loadTutorials() {
    if (tutorialsAsked) return;
    tutorialsAsked = true;
    function fromServer() {
      fetch(staticMode ? 'data/tutorials.json' : 'api/tutorials')
        .then(function (response) { return response.json(); })
        .then(function (data) { installTutorialList(data.tutorials || []); })
        .catch(function () { tutorialList.innerHTML = '<p class="empty">Liste indisponible.</p>'; });
    }
    if (window.PAUL_I18N && window.PAUL_I18N.ready) {
      window.PAUL_I18N.ready.then(function (api) {
        var list = api && api.tutorials ? api.tutorials() : null;
        if (list && list.length) installTutorialList(list);
        else fromServer();
      });
    } else {
      fromServer();
    }
  }

  if (tutorialButton) tutorialButton.addEventListener('click', function () {
    openDialog(tutorialDialog);
    loadTutorials();
  });

  /* ---- à propos ---------------------------------------------------------- */

  var aboutButton = document.getElementById('about');
  var aboutDialog = document.getElementById('about-dialog');
  var aboutAsked = false;

  function openAbout() {
    if (!aboutDialog) return;
    if (!aboutDialog.open) {
      if (typeof aboutDialog.showModal === 'function') aboutDialog.showModal();
      else aboutDialog.setAttribute('open', 'open');
    }
    if (aboutAsked) return;
    aboutAsked = true;
    fetch(staticMode ? 'data/about.json' : 'api/about')
      .then(function (response) { return response.json(); })
      .then(function (data) {
        document.getElementById('about-version').textContent = data.version || 'inconnue';
        document.getElementById('about-commit').textContent = data.commit || 'inconnu';
        var link = document.getElementById('about-repo');
        if (data.repository) link.href = data.repository;
      })
      .catch(function () {
        document.getElementById('about-version').textContent = 'indisponible';
        document.getElementById('about-commit').textContent = 'inconnu';
      });
  }

  if (aboutButton) aboutButton.addEventListener('click', openAbout);

  // ---------------------------------------------------------------- assistant IA

  var assistantTabButton = document.getElementById('assistant-tab-button');
  var assistantTab = document.getElementById('tab-assistant');
  var assistantLog = document.getElementById('assistant-log');
  var assistantForm = document.getElementById('assistant-form');
  var assistantInput = document.getElementById('assistant-input');
  var assistantStatus = document.getElementById('assistant-status');
  var assistantSendBtn = document.getElementById('assistant-send');
  var assistantPlugMcpBtn = document.getElementById('assistant-plug-mcp');
  var assistantMcpStatus = document.getElementById('assistant-mcp-status');
  if (assistantPlugMcpBtn) assistantPlugMcpBtn.addEventListener('click', async function () {
    var accepted = await confirmAssistantAction('Brancher tous les MCP ?',
      'Les serveurs activés lanceront leurs programmes sur cette machine et pourront utiliser Internet. Seuls leurs outils autorisés seront proposés à l’assistant.', 'Brancher');
    if (!accepted) return;
    assistantPlugMcpBtn.disabled = true;
    if (assistantMcpStatus) {
      assistantMcpStatus.textContent = 'branchement des serveurs MCP…';
      assistantMcpStatus.style.color = '';
    }
    fetch('api/mcp/connect', {
      method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Paul-Connect': 'confirmed' }, body: JSON.stringify({project:scope})
    }).then(function (response) {
      return response.json().catch(function () { return { ok: false, error: 'HTTP ' + response.status }; });
    }).then(function (data) {
      if (!data || !data.ok) throw new Error((data && data.error) || 'branchement impossible');
      recordEvent('Branchement des MCP');
      var servers = data.servers || [];
      var errors = data.errors || [];
      var message;
      if (!servers.length) message = 'aucun serveur MCP activé';
      else message = servers.length + ' serveur(s) MCP branché(s), ' + (data.tools || 0) + ' outil(s)' +
        (data.disabled ? ' — ' + data.disabled + ' désactivé(s)' : '');
      if (errors.length) message += ' ; erreurs : ' + errors.join(' ; ');
      if (assistantMcpStatus) {
        assistantMcpStatus.textContent = message;
        assistantMcpStatus.style.color = errors.length ? '#b23b3b' : '#2f8f46';
      }
      if (typeof appendAssistantBubble === 'function') appendAssistantBubble('tool', '🔌 ' + message);
    }).catch(function (error) {
      if (assistantMcpStatus) {
        assistantMcpStatus.textContent = 'échec : ' + (error.message || 'branchement impossible');
        assistantMcpStatus.style.color = '#b23b3b';
      }
    }).finally(function () { assistantPlugMcpBtn.disabled = false; });
  });
  var assistantClearBtn = document.getElementById('assistant-clear');
  var assistantAvailable = false;
  var assistantBusy = false;
  var assistantHistory = [];
  var assistantPlaceholder = assistantLog ? assistantLog.innerHTML : '';

  function showAssistant(config) {
    assistantAvailable = true;
    if (assistantTabButton) assistantTabButton.hidden = false;
    if (assistantTab) assistantTab.hidden = false;
    if (assistantStatus) {
      var status = config && config.model ? 'modèle : ' + config.model : '';
      if (config && config.reasoningEffort) status += (status ? ' · ' : '') + 'réflexion : ' + config.reasoningEffort;
      assistantStatus.textContent = status;
    }
  }

  function loadAssistantConfig() {
    if (staticMode || !assistantTabButton || !assistantTab) return;
    fetch('api/assistant/config', { cache: 'no-store' })
      .then(function (response) {
        if (!response.ok) throw new Error('absent');
        return response.json();
      })
      .then(function (config) {
        if (!config || !config.available) return;
        syncSpace();
        showAssistant(config);
      })
      .catch(function () { /* construction publique ou assistant désactivé */ });
  }

  function appendAssistantBubble(kind, text) {
    if (!assistantLog) return;
    var empty = assistantLog.querySelector('.empty');
    if (empty) empty.remove();
    var bubble = document.createElement('div');
    bubble.className = 'assistant-msg ' + kind;
    bubble.textContent = text;
    assistantLog.appendChild(bubble);
    assistantLog.scrollTop = assistantLog.scrollHeight;
  }

  var ASSISTANT_MAX_FILE_CHARS = 60000;
  var ASSISTANT_MAX_TOTAL_CHARS = 180000;
  var ASSISTANT_BINARY_EXTENSIONS = ['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp', 'ico', 'pdf', 'zip', 'gz',
    'tgz', '7z', 'rar', 'mp3', 'mp4', 'wav', 'ogg', 'woff', 'woff2', 'ttf', 'eot'];

  function isAssistantTextFile(file) {
    var name = String((file && file.name) || '').toLowerCase();
    var kind = String((file && file.kind) || '').toLowerCase();
    if (kind && ['image', 'pdf', 'binary', 'archive', 'audio', 'video'].indexOf(kind) >= 0) return false;
    var ext = name.indexOf('.') >= 0 ? name.split('.').pop() : '';
    return ext.length > 0 && ASSISTANT_BINARY_EXTENSIONS.indexOf(ext) < 0;
  }

  // Rassemble tous les fichiers déclarés du projet courant pour l'assistant : le contenu texte
  // est lu dans la source du projet (serveur, home ou dossier local), plafonné par fichier et au
  // total ; les fichiers binaires restent listés dans le manifeste sans contenu.
  var assistantSteerQueue = [];
  var assistantToolRoundLimit = 8;
  var assistantMaxToolResultChars = 20000;
  var assistantMaxConversationChars = 120000;
  var assistantTruncation = '\n[tronqué]';

  // Les limites de Program.cs comptent les unités UTF-16, mention comprise.
  function assistantToolExcerpt(text, limit) {
    if (text.length <= limit) return text;
    var end = limit - assistantTruncation.length;
    if (end <= 0) return assistantTruncation;
    var last = text.charCodeAt(end - 1);
    if (last >= 0xD800 && last <= 0xDBFF) end--;
    return text.slice(0, end) + assistantTruncation;
  }

  function assistantJson(data) { return JSON.stringify(data); }

  function assistantToolFailure(message) {
    return assistantJson({ ok: false, error: String(message || 'échec') });
  }

  function assistantProjectOrThrow() {
    if (!currentProject || !projectInfo[currentProject])
      throw new Error('aucun projet PAUL ouvert');
    return projectInfo[currentProject];
  }

  function assistantRequireWritable(project) {
    var mode = writableMode(project);
    if (!mode) throw new Error('modification indisponible (export statique ou dossier local)');
    return mode;
  }

  function assistantNormalizeName(raw) {
    var name = String(raw || '').trim();
    if (!name || name.charAt(0) === '/' || name.indexOf('\\') >= 0)
      throw new Error('nom de fichier invalide');
    var parts = name.split('/');
    for (var i = 0; i < parts.length; i++) {
      if (!parts[i] || parts[i] === '.' || parts[i] === '..')
        throw new Error('nom de fichier invalide');
    }
    return name;
  }

  function assistantHasFile(project, name) {
    return (project.files || []).some(function (file) { return file && file.name === name; });
  }

  function assistantProjectUrl(project, name) {
    return projectUrl(currentProject || project.id, name);
  }

  function assistantDocsRequest(url, payload) {
    var options = payload === undefined
      ? { cache: 'no-store' }
      : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) };
    return fetch(url, options).then(function (response) {
      return response.text().then(function (text) {
        var data;
        try { data = JSON.parse(text); }
        catch (error) { return assistantToolFailure('réponse documentation illisible (HTTP ' + response.status + ')'); }
        if (!response.ok || !data || !data.ok)
          return assistantToolFailure((data && data.error) || ('HTTP ' + response.status));
        return assistantJson(data);
      });
    }).catch(function (error) { return assistantToolFailure(error.message); });
  }

  function assistantReadText(project, name) {
    var url = assistantProjectUrl(project, name);
    if (!url) return Promise.reject(new Error('fichier introuvable : ' + name));
    return fetch(url, { cache: 'no-store' }).then(function (response) {
      if (!response.ok) throw new Error('fichier illisible (HTTP ' + response.status + ')');
      return response.text();
    });
  }

  function assistantApplyTextEdit(current, args) {
    if (typeof args.content === 'string') return args.content;
    if (typeof args.old === 'string') {
      if (args.old.length === 0) throw new Error('old ne peut pas être vide');
      var replacement = typeof args.new === 'string' ? args.new : '';
      var occurrences = current.split(args.old).length - 1;
      if (occurrences === 0) throw new Error('texte introuvable dans le fichier');
      if (occurrences > 1 && !args.replace_all)
        throw new Error('texte présent ' + occurrences + ' fois : donner un texte unique ou replace_all=true');
      if (args.replace_all) return current.split(args.old).join(replacement);
      return current.replace(args.old, function () { return replacement; });
    }
    throw new Error('fournir content, ou old et new');
  }

  function confirmAssistantAction(title, message, label) {
    return new Promise(function (resolve) {
      var dialog = document.getElementById('confirm-dialog');
      if (!dialog) { resolve(window.confirm(message)); return; }
      document.getElementById('confirm-title').textContent = title;
      document.getElementById('confirm-message').textContent = message;
      var ok = document.getElementById('confirm-ok');
      ok.textContent = label || 'Confirmer';
      dialog.returnValue = 'cancel';
      var settled = false;
      function finish(value) {
        if (settled) return;
        settled = true;
        dialog.removeEventListener('close', onClose);
        resolve(value);
      }
      function onClose() { finish(dialog.returnValue === 'ok'); }
      ok.onclick = function () {
        dialog.returnValue = 'ok';
        if (dialog.open) dialog.close();
        else finish(true);
      };
      dialog.addEventListener('close', onClose);
      openDialog(dialog);
    });
  }

  function assistantOpenFile(project, name) {
    var file = name;
    if (!assistantHasFile(project, file)) throw new Error('fichier inconnu dans le projet : ' + file);
    if (/\.ni$/i.test(file) && !isLinkedFile(project, file)) {
      return assistantReadText(project, file).then(function (text) {
        projectOpened = file;
        markProjectFileActive();
        openNismaInEditor(file, text);
        activateTab('project');
        return assistantJson({ ok: true, opened: file, editor: true });
      });
    }
    projectOpened = file;
    markProjectFileActive();
    openProjectFile(file);
    activateTab('project');
    return Promise.resolve(assistantJson({ ok: true, opened: file, editor: false }));
  }

  function assistantCreateFile(project, args) {
    assistantRequireWritable(project);
    var name = assistantNormalizeName(args.name);
    if (assistantHasFile(project, name)) throw new Error('fichier déjà présent : ' + name);
    var content = typeof args.content === 'string' ? args.content : '';
    return mutateProject(project, 'create', { name: name, content: content }).then(function () {
      var open = args.open === true;
      if (open) {
        return assistantOpenFile(project, name).then(function (opened) {
          var parsed = JSON.parse(opened);
          parsed.created = name;
          parsed.characters = content.length;
          return assistantJson(parsed);
        });
      }
      return assistantJson({ ok: true, created: name, characters: content.length });
    });
  }

  function assistantEditFile(project, args) {
    assistantRequireWritable(project);
    var name = assistantNormalizeName(args.name);
    if (!assistantHasFile(project, name)) throw new Error('fichier inconnu dans le projet : ' + name);
    if (isLinkedFile(project, name)) throw new Error('fichier lié symboliquement : non modifiable');
    if (!isEditableFile(name)) throw new Error('fichier non éditable dans PAUL (les .nbd2 ne sont jamais modifiés à la main)');
    var key = (currentProject || '') + '::' + name;
    var bound = !!(editorBinding && editorBinding.projectKey === (currentProject || '') && editorBinding.name === name);
    if (bound && source.value !== editorSavedValue)
      throw new Error('le fichier est ouvert avec des modifications non enregistrées : utilisez edit_editor ou enregistrez-le d\'abord');
    return (bound ? Promise.resolve(source.value) : assistantReadText(project, name)).then(async function (current) {
      var next = assistantApplyTextEdit(current, args);
      if (next === current) return assistantJson({ ok: true, name: name, changed: false });
      const item={name,before:current,after:next};
      const variant=await reviewChange(item);
      if(variant)return assistantJson({ok:true,variant,originalChanged:false});
      if(await assistantReadText(project,name)!==current)throw Error('Fichier modifié entre-temps.');
      return saveTextFile(project, name, next).then(function () {
        reviewed(item,async()=>{
          if((bound&&source.value!==next)||await assistantReadText(project,name)!==next)throw Error('Fichier modifié entre-temps.');
          await saveTextFile(project,name,current);
          if(bound&&editorBinding?.name===name)loadSourceText(current,'Modification annulée');
          else if(openFileTabs[fileTabKey(name)]){closeFileTab(fileTabKey(name));openFileTab(name);}
        });
        if (bound) {
          loadSourceText(next, 'modifié par l\'assistant : ' + name);
          activateFileTab('editor');
        } else {
          var tabKey = fileTabKey(name);
          var wasOpen = !!openFileTabs[tabKey];
          if (wasOpen) { closeFileTab(tabKey); openFileTab(name); }
        }
        return assistantJson({ ok: true, name: name, changed: true, characters: next.length });
      });
    });
  }

  async function assistantEditEditor(args) {
    var current = source.value;
    var next = assistantApplyTextEdit(current, args);
    if (next === current) return assistantJson({ ok: true, changed: false });
    const item={name:editorBinding?.name,before:current,after:next};
    const variant=await reviewChange(item);
    if(variant)return assistantJson({ok:true,variant,originalChanged:false});
    if(source.value!==current)throw Error('Script modifié entre-temps.');
    reviewed(item,async()=>{
      if(source.value!==next||editorBinding?.name!==item.name)throw Error('Script modifié entre-temps.');
      const saved=editorSavedValue;
      loadSourceText(current,'Modification annulée');editorSavedValue=saved;updateSaveScriptButton();
    });
    var previousSaved = editorSavedValue;
    var wasBound = !!(editorBinding && editorBinding.name);
    loadSourceText(next, 'modifié par l\'assistant');
    if (wasBound) {
      editorSavedValue = previousSaved;
      updateSaveScriptButton();
    }
    activateFileTab('editor');
    return assistantJson({ ok: true, changed: true, characters: next.length, dirty: wasBound });
  }

  function assistantDeleteFile(project, args) {
    assistantRequireWritable(project);
    var name = assistantNormalizeName(args.name);
    if (!assistantHasFile(project, name)) throw new Error('fichier inconnu dans le projet : ' + name);
    return mutateProject(project, 'delete-file', { name: name }).then(function () {
      closeTabsForPrefix(name);
      if (editorBinding && editorBinding.projectKey === (currentProject || '') && editorBinding.name === name) {
        bindEditorFile(null, null);
        loadSourceText('', 'fichier enlevé du projet : ' + name);
      }
      return assistantJson({ ok: true, removed: name, note: 'fichier conservé sur le disque' });
    });
  }

  var accessSettings = { write: false, confirmation: 'critical' };
  function renderAccess(config, busy, feedback) {
    if (config) accessSettings = { write: !!config.write, confirmation: config.confirmation || 'critical' };
    document.querySelectorAll('.paul-access').forEach(function (box) {
      var toggle = box.querySelector('input');
      var select = box.querySelector('select');
      toggle.disabled = select.disabled = !!busy;
      toggle.checked = accessSettings.write;
      box.querySelector('.paul-mode').textContent = toggle.checked ? 'Lecture / écriture' : 'Lecture seule';
      select.value = accessSettings.confirmation;
      box.querySelector('.paul-feedback').textContent = feedback || '';
    });
  }

  async function assistantPost(path, payload) {
    var response = await fetch('api/' + path, { method: 'POST',
      headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) });
    var data = await response.json();
    if (!response.ok || !data.ok) throw new Error(data.error || 'Action refusée');
    return data;
  }

  // Réglages du projet actif. Les conversations ne suivent jamais un changement de contexte.
  const ws = id => document.getElementById(id);
  const eachWS = (selector,fn) => document.querySelectorAll(selector).forEach(fn);
  let batchEdits=[], acceptBatch=false, scope, workspaceData, pendingSpace, revision=0, lastReview, undoChange, browserRepo, browserFolder;
  const profiles=['Élève','Enseignant','Chercheur','Expert'];
  const keys=['student','teacher','research','expert'];
  const labels={chat:'Discussion',read:'Lecture',suggest:'Propositions',write:'Écriture',compile:'Compilation',
    simulate:'Calcul / simulation',literature:'Bibliographie',download:'Téléchargement web',references:'Références',terminal:'Terminal',
    mcp:'Branchement MCP',system:'Hors projet',localModel:'IA locale',git:'Git',remove:'Suppression',web:'Web'};
  const level = key => Number(workspaceData.options.overrides[key] ??
    workspaceData.rules[key][keys.indexOf(workspaceData.options.profile)]);
  function element(tag,text,parent) {
    const node=document.createElement(tag);
    if(text!=null) node.textContent=text;
    parent.append(node); return node;
  }
  function checkRow(parent,label,value,checked,change) {
    const row=element('label',null,parent), input=element('input',null,row);
    input.type='checkbox'; input.value=value; input.checked=checked;
    input.onchange=()=>change(input.checked);
    row.append(document.createTextNode(label)); return input;
  }
  function logKey(){return 'paul.events.'+JSON.stringify([workspaceData?.homeId,scope]);}
  function events(){
    try{return JSON.parse(localStorage.getItem(logKey())||'[]');}catch(e){return [];}
  }
  function recordEvent(name,state='ok'){
    const list=[new Date().toLocaleString()+' · '+name+' · '+state,...events()].slice(0,200);
    try {localStorage.setItem(logKey(),JSON.stringify(list));}catch(e){}
    ws('ws-events').textContent=list.join('\n');
  }
  function resetContext(){
    revision++;
    assistantHistory=[]; assistantSteerQueue=[];
    if(assistantLog) assistantLog.innerHTML=assistantPlaceholder;
  }
  function syncSpace() {
    if(staticMode||!sessionConfig?.terminal) return;
    let project;
    try{project=assistantScope()||null;}catch(e){project=null;}
    if(scope===project && pendingSpace) return pendingSpace;
    if(!ws('terminal-host').hidden)ws('terminal-close').click();
    scope=project;
    resetContext();
    workspaceData=null; undoChange=null; lastReview=null;
    ws('ws-undo').disabled=ws('ws-last').disabled=true;
    ws('ws-output').textContent=ws('ws-input').value='';
    eachWS('.ws-dialog[open]',node=>node.close('reject'));
    return updateSpace();
  }
  function updateSpace(options,rules,browse=ws('ws-picker').open) {
    const project=scope;
    eachWS('#ws-context,.ws-controls input,.ws-controls select,.ws-terminal,#ws-tree input,#ws-rules select',n=>n.disabled=true);
    renderAccess(null,true,'Chargement…');
    const req=assistantPost('workspace',{project,options,rules,browse});
    pendingSpace=req;
    return req.then(data=>{
      if(project!==scope||pendingSpace!==req)return;
      workspaceData=data;
      eachWS('#ws-context,.ws-controls input,.ws-controls select,.ws-terminal',n=>n.disabled=false);
      drawSpace(browse);
      if(options||rules)recordEvent('Permissions et contexte');
    }).catch(error=>{
      if(project!==scope)return;
      pendingSpace=null;
      if(workspaceData)drawSpace(browse);
      renderAccess(workspaceData?.options,!workspaceData,error.message);
      ws('ws-error').textContent=ws('ws-feedback').textContent=error.message;
    });
  }
  function changeSpace(patch) {
    if(!workspaceData)return;
    const o={...workspaceData.options,...patch};
    if(patch.context||patch.references||patch.documents||patch.profile||patch.overrides||patch.disabledMcp) resetContext();
    return updateSpace(o);
  }
  function drawSpace(browse) {
    const o=workspaceData.options;
    renderAccess(o);
    eachWS('.ws-profile',n=>n.value=o.profile);
    eachWS('.ws-system',n=>{n.checked=o.systemShell;n.disabled=!scope||!level('system')||!level('terminal');});
    eachWS('.ws-range',n=>n.textContent=o.systemShell?'Commandes système':'Commandes du projet');
    eachWS('.ws-terminal',n=>n.value=o.terminal);
    ws('ws-context').value=o.context;
    ws('ws-current').textContent=(scope||'Sans projet')+' · '+profiles[keys.indexOf(o.profile)];
    ws('ws-feedback').textContent=ws('ws-error').textContent='';
    const summary= !level('read') ? 'Message seul' : o.context==='files'
      ? (o.documents.length ? o.documents.join(', ') : 'Aucun fichier joint')
      : o.context==='selection'?'Sélection de l’éditeur':'Script de l’éditeur';
    eachWS('.ws-summary',n=>n.textContent='Envoi · '+summary+' · '+o.references.length+' référence(s)');
    ws('ws-shared').textContent='Envoi · '+summary;
    const canShell=o.terminal==='expert' && o.systemShell && level('system') && level('terminal') && scope;
    if(!canShell && !ws('terminal-host').hidden)ws('terminal-close').click();
    ws('ws-pty').hidden=!canShell;
    const disabled=o.terminal==='teaching'||!level('terminal')||!scope;
    ws('ws-input').disabled=ws('ws-command').querySelector('button').disabled=disabled;
    ws('terminal-status').textContent=disabled?'Inactif':o.systemShell?'Système':'Projet isolé';
    ws('terminal-project-label').textContent=scope||'';
    drawRules();
    if(browse)drawTree();
  }
  function drawTree(){
    const {projects,options:o,files}=workspaceData;
    const tree=ws('ws-tree'); tree.replaceChildren();
    for(const dir of new Set([scope,...o.references,...projects].filter(Boolean))){
      const active=dir===scope, checked=active||o.references.includes(dir);
      checkRow(tree,dir+(active?' · actif':''),dir,checked,on=>{
        changeSpace({references:on?[...o.references,dir]:o.references.filter(x=>x!==dir),
          documents:on?o.documents:o.documents.filter(x=>!x.startsWith(dir+'/'))});
      }).disabled=active||!level('references')||!scope;
      if(!checked)continue;
      const section=element('details',null,tree);
      element('summary','Fichiers ('+(files?.[dir]||[]).length+')',section);
      section.open=o.context==='files';
      for(const path of files?.[dir]||[]) {
        checkRow(section,path.slice(dir.length+1),path,o.documents.includes(path),on=>
          changeSpace({context:'files',documents:on?[...o.documents,path]:o.documents.filter(x=>x!==path)})).disabled=!level('read')||(!active&&!level('references'));
      }
    }
    if(!scope)element('p','Ouvrez un projet du Home pour ajouter des références.',tree);
  }
  function drawRules(){
    const {options:o,rules}=workspaceData;
    const mcp=ws('ws-mcps');
    mcp.replaceChildren();
    for(const name of workspaceData.servers||[])
      checkRow(mcp,name,name,!o.disabledMcp.includes(name),allowed=>changeSpace({
        disabledMcp:allowed?o.disabledMcp.filter(x=>x!==name):[...o.disabledMcp,name]
      })).disabled=!level('mcp');
    if(!mcp.children.length)mcp.textContent='Ajoutez des serveurs dans Assistant IA.';
    const table=ws('ws-rules');table.replaceChildren();
    const header=element('tr',null,table);
    ['Action',...profiles,'Projet'].forEach(x=>element('th',x,header));
    for (const [key,row] of Object.entries(rules)){
      const tr=element('tr',null,table); element('th',labels[key]||key,tr);
      for(let i=0;i<5;i++){
        const select=element('select',null,element('td',null,tr));
        select.setAttribute('aria-label',(labels[key]||key)+' · '+(profiles[i]||'Projet'));
        if(i===4)select.add(new Option('Hériter',''));
        ['Interdit','Confirmer','Autorisé'].forEach((label,j)=>select.add(new Option(label,j)));
        select.value=i===4?o.overrides[key]??'':row[i];
        select.onchange=()=>{
          if(i===4){
            const overrides={...o.overrides};
            if(select.value==='')delete overrides[key];else overrides[key]=select.value;
            changeSpace({overrides});
          }else{
            resetContext();
            updateSpace(null,{...rules,[key]:row.slice(0,i)+select.value+row.slice(i+1)});
          }
        };
      }
    }
  }
  ws('ws-reset').onclick=()=>{if(confirm('Rétablir les quatre profils pour tous les projets ?'))updateSpace(null,workspaceData.defaults);};
  eachWS('.ws-open',n=>n.onclick=()=>{ws('ws-picker').showModal();updateSpace(null,null,true);});
  eachWS('.ws-dialog [data-close]',n=>n.onclick=()=>n.closest('dialog').close());
  eachWS('.ws-profile',n=>n.onchange=()=>changeSpace({profile:n.value,systemShell:false,
    terminal:['student','teacher'].includes(n.value)?'teaching':'scientific'}));
  eachWS('.ws-system',n=>n.onchange=()=>{
    if(n.checked&&!confirm('Activer le mode expert et le shell système pour ce projet ? Les commandes auront les droits de votre compte sur cette machine.')){n.checked=false;return;}
    changeSpace(n.checked?{systemShell:true,terminal:'expert'}:{systemShell:false});
  });
  eachWS('.ws-terminal',n=>n.onchange=()=>changeSpace({terminal:n.value,systemShell:false}));
  eachWS('.paul-access',n=>n.onchange=e=>changeSpace(e.target.tagName==='SELECT'?{confirmation:e.target.value}:{write:e.target.checked}));
  eachWS('.ws-journal',n=>n.onclick=()=>{ws('ws-events').textContent=events().join('\n')||'Aucune action.';ws('ws-history').showModal();});
  ws('ws-clear').onclick=()=>{localStorage.removeItem(logKey());ws('ws-events').textContent='';};
  ws('ws-context').onchange=e=>changeSpace({context:e.target.value});
  async function assistantContext(){
    await syncSpace();
    if(!workspaceData)throw Error('Espace non disponible.');
    if(editorBinding?.projectKey && editorBinding.projectKey!==currentProject && workspaceData.options.context!=='files')
      throw Error('L’éditeur appartient à un autre projet. Rouvrez le script actif.');
    const {context,documents}=workspaceData.options;
    const projectFiles=[];
    if(level('read') && context==='files'){
      const rev=revision;
      for(const path of documents){
        if(rev!==revision)throw Error('Contexte modifié.');
        const {result}=await assistantPost('assistant/action',{name:'read_home',project:scope,path,confirmed:true});
        projectFiles.push({name:path,kind:'texte',content:result.text,truncated:result.truncated});
      }
    }
    return {projectFiles,projectId:scope||'',context:level('read')?context:'files'};
  }
  function showDiff(item,preview){
    const dialog=ws('ws-review'), pre=ws('ws-diff');
    ws('ws-title').textContent=item.name||'Script de l’éditeur';
    pre.replaceChildren();
    const parts=Diff.diffLines(item.before,item.after,{timeout:600})||
      [{removed:true,value:item.before},{added:true,value:item.after}];
    for(const p of parts){
      const prefix=p.added?'+ ':p.removed?'− ':'  ';
      const span=element('span',p.value.replace(/^/gm,prefix).replace(/\n  $/,'\n'),pre);
      span.className=p.added?'ws-add':p.removed?'ws-del':'';
    }
    dialog.querySelector('[value=apply]').hidden=preview;
    dialog.querySelector('[value=batch]').hidden=preview||batchEdits.length<2||workspaceData.options.confirmation==='all';
    if(!dialog.querySelector('[value=batch]').hidden){
      element('strong','Autres éditions du lot · vérifiez les arguments avant d’accepter ensemble',pre);
      for(const call of batchEdits.slice(1))element('div',call.name+' '+call.arguments,pre);
    }
    dialog.querySelector('[value=variant]').hidden=preview||!scope;
    dialog.querySelector('[value=reject]').textContent=preview?'Fermer':'Refuser';
    dialog.returnValue='reject';dialog.showModal();
    return new Promise(resolve=>dialog.addEventListener('close',()=>resolve(dialog.returnValue),{once:true}));
  }
  async function reviewChange(item) {
    const rev=revision;
    const choice=workspaceData.options.confirmation==='none'||acceptBatch?'apply':await showDiff(item,false);
    if(choice==='batch')acceptBatch=true;
    if(rev!==revision||choice==='reject')throw Error('Modification refusée. Ne pas réessayer.');
    if(choice==='variant'){
      const name=(item.name||'modele.ni').replace(/(\.[^./]+)?$/,(_,ext)=>'-variante-'+Date.now()+(ext||'.ni'));
      await mutateProject(assistantProjectOrThrow(),'create',{name,content:item.after});
      recordEvent('Variante · '+name);
      return name;
    }
  }
  function reviewed(item,undo){
    lastReview=item;undoChange=undo;ws('ws-last').disabled=ws('ws-undo').disabled=false;
  }
  ws('ws-last').onclick=()=>showDiff(lastReview,true);
  ws('ws-undo').onclick=async()=>{
    try{
      await undoChange();
      ws('ws-undo').disabled=true;undoChange=null;recordEvent('Annulation');
    }catch(error){alert(error.message);}
  };
  async function projectOperation(op,value,files,assistant=false,confirmed=false){
    const payload={project:scope,op,value,files,assistant,confirmed};
    if(!assistant&&op==='commit'){
      payload.author=ws('git-author').value.trim();payload.email=ws('git-email').value.trim();
    }
    if(staticMode)return browserRepo(payload);
    return (await assistantPost('workspace/run',payload)).result;
  }
  async function gitAction(op){
    const state=ws('git-state'),project=currentProject;
    await syncSpace();
    ws('git-project').textContent=staticMode?(browserFolder||'Dépôt sur cet appareil'):scope||'Git';
    ws('git-folder').hidden=!staticMode;
    ws('git-identity').open=staticMode;
    ws('git-init').hidden=ws('git-repo').hidden=true;
    if(!staticMode&&!sessionConfig?.terminal){state.textContent='Git disponible dans PAUL complet ou via l’export statique.';return;}
    if(staticMode&&!browserRepo){
      state.textContent=window.showDirectoryPicker?'Choisissez une copie locale du projet. Les commits restent dans ce dossier.':'Accès aux dossiers indisponible. Utilisez un navigateur compatible en HTTPS ou PAUL local.';
      ws('git-folder').disabled=!window.showDirectoryPicker;return;
    }
    if(!staticMode&&!scope){state.textContent='Ouvrez un projet du Home.';return;}
    state.textContent='Lecture du dépôt…';
    try {
      const value=ws(op==='switch'?'git-branches':op==='branch'?'git-name':'git-msg').value.trim();
      const files=Array.from(ws('git-files').querySelectorAll('input:checked'),x=>x.value);
      if(op==='switch'&&!staticMode&&(source.value!==editorSavedValue||Object.keys(openFileTabs).length||assistantBusy))
        throw Error('Enregistrez le script, fermez les fichiers annexes et attendez la fin des actions IA avant de basculer.');
      const info=await projectOperation(op,value,files);
      if(project!==currentProject)return;
      if(op!=='status')recordEvent('Git · '+op);
      if(!info.initialized){state.textContent='Aucun dépôt dans ce dossier.';ws('git-init').hidden=false;return;}
      if(op==='commit')ws('git-msg').value='';
      if(op==='branch')ws('git-name').value='';
      state.textContent='Branche active · '+(info.branch||'HEAD détachée');
      ws('git-repo').hidden=false;
      const branches=ws('git-branches');branches.replaceChildren();
      for(const b of info.branches)branches.add(new Option(b,b,false,b===info.branch));
      ws('git-switch').disabled=!info.branches.length;
      const list=ws('git-files');list.replaceChildren();
      for(const {file,status} of info.changes) checkRow(list,status+'  '+file,file,false,()=>{});
      if(!info.changes.length)list.textContent='Aucune modification à valider.';
      ws('git-log').textContent=info.log||'Aucun commit';
      if(op==='switch'&&!staticMode){
        resetContext();ws('ws-undo').disabled=true;
        const opened=projectInfo[currentProject];
        if(opened?.homePath)await openHomeFolder(opened.homePath);
        else if(opened){
          await loadProjects();
          const name=projectScriptFile(projectInfo[project]);
          if(name){
            const fresh=await assistantReadText(projectInfo[project],name);
            bindEditorFile(project,name);loadSourceText(fresh,'Branche · '+value);
          }else emptyEditorForProject(projectInfo[project]);
        }
      }
    }catch(e){ state.textContent=e.message+' · Actualisez pour réessayer.';recordEvent('Git · '+op,'échec'); }
  }
  for(const op of ['init','commit','switch','branch','refresh'])ws('git-'+op).onclick=()=>gitAction(op==='refresh'?'status':op);
  ws('git-folder').onclick=async()=>{
    try{const dir=await window.showDirectoryPicker({mode:'readwrite'});browserRepo=window.paulGit(dir);browserFolder=dir.name;gitAction('status');}
    catch(e){if(e.name!=='AbortError')ws('git-state').textContent=e.message;}
  };
  eachWS('.ws-preview',node=>node.onclick=async()=>{
    try {
      const ctx=await assistantContext();
      const selection=source.value.slice(source.selectionStart,source.selectionEnd);
      ws('ws-payload').textContent=JSON.stringify({
        projet:scope,références:level('references')?workspaceData.options.references:[],
        historique:assistantMessagesForRequest(),question:assistantInput.value,
        script:ctx.context==='script'?source.value:undefined,sélection:ctx.context==='selection'?selection:undefined,
        erreur:ctx.context==='script'?lastErrorMessage:undefined,documents:ctx.projectFiles
      },null,2);
      ws('ws-preview').showModal();
    }catch(error){alert(error.message);}
  });
  ws('ws-pty').onclick=()=>{
    if(!workspaceData.options.systemShell)return;
    if(!ws('terminal-host').hidden){ws('terminal-close').click();return;}
    ws('terminal-host').hidden=false;ws('ws-output').hidden=ws('ws-command').hidden=true;
    ws('ws-pty').textContent='Mode commande';
    recordEvent('Terminal interactif · système');
    connectTerminal().then(()=>setTimeout(fitTerminal,60));
  };
  ws('ws-command').onsubmit=async e=>{
    e.preventDefault();
    const input=ws('ws-input'),out=ws('ws-output'),key=currentProject,command=input.value.trim();
    if(!command)return;
    const o=workspaceData.options;
    if(o.confirmation!=='none'&&(o.systemShell||level('terminal')===1||o.confirmation==='all')&&!confirm('Exécuter · '+command+' ?'))return;
    input.value='';out.textContent+='\n$ '+command+'\n';
    try{
      const data=await projectOperation('command',command,null,false,true);
      if(key!==currentProject)return;
      out.textContent+=typeof data.output==='string'?data.output:data.output.text;
      recordEvent('Terminal · '+(o.systemShell?'système':'projet'));
    }catch(err){out.textContent+=err.message;recordEvent('Terminal','échec');}
    out.textContent=out.textContent.slice(-120000);out.scrollTop=out.scrollHeight;
  };


  function assistantScope() {
    var p = currentProject && projectInfo[currentProject];
    if (!p) return null;
    if (typeof p.homePath === 'string') return p.homePath;
    if (p.local) throw new Error('Ouvrez ce projet depuis le Home pour utiliser les outils.');
    return (p.archived ? 'Old_Models/' : 'Projects/') + p.id;
  }

  async function executeAssistantTool(call) {
    try {
      await syncSpace();
      var key = currentProject;
      var args = JSON.parse(call.arguments || '{}');
      var home = call.name === 'list_home' || call.name === 'read_home';
      var mcp = call.name.indexOf('mcp__') === 0;
      var action = { name: call.name, project: assistantScope(),
        path: home ? (args.path || '') : (mcp ? '' : (args.name || '')), confirmed: false };
      if (call.name === 'compile_script' && key) {
        if (editorBinding && editorBinding.projectKey !== key) throw new Error('Script lié à un autre projet.');
        action.files = [defaultModelName(projectInfo[key])];
        if (editorBinding && editorBinding.name) action.files.push(editorBinding.name);
      }
      if (!home && !mcp && action.path) {
        var p = assistantProjectOrThrow();
        if (isLinkedFile(p, action.path)) throw new Error('Lien symbolique exclu.');
      }
      var permission = await assistantPost('assistant/action', action);
      const toolRevision=revision;
      if (permission.confirm) {
        var titles = { delete_file: 'Retirer du projet (fichier conservé sur le disque)',
          edit_file: 'Modifier un fichier', edit_editor: 'Modifier le script', compile_script: 'Compiler',
          list_home: 'Lister un dossier du Home', read_home: 'Lire un fichier du Home',
          create_file: 'Créer un fichier', create_folder: 'Créer un dossier', list_files: 'Lister les fichiers',
          open_file: 'Ouvrir un script', read_file: 'Lire un fichier' };
        var detail = (action.project ? 'Projet : ' + action.project + '\n' : '') +
          (mcp ? 'Outil externe : ' + call.name + '\n' : '') + JSON.stringify(args, null, 2);
        action.confirmed = ['edit_file','edit_editor'].includes(call.name) ||
          await confirmAssistantAction(titles[call.name] || call.name, detail, 'Autoriser');
        if (!action.confirmed) return assistantToolFailure('Action refusée. Ne pas réessayer.');
        if (key !== currentProject) throw new Error('Contexte modifié.');
        permission = await assistantPost('assistant/action', action);
      }
      if (key !== currentProject || toolRevision!==revision || permission.confirm)
        throw new Error('Contexte ou autorisations modifiés.');
      if (home) return assistantJson(permission.result);
      if(call.name==='suggest_editor'){
        const proposed={name:editorBinding?.name||'Proposition',before:source.value,after:assistantApplyTextEdit(source.value,args)};
        lastReview=proposed;ws('ws-last').disabled=false;
        await showDiff(proposed,true);
        return assistantJson({ok:true,changed:false,note:'Comparaison affichée uniquement.'});
      }
      if (['terminal_run','git_status','git_commit'].includes(call.name)) {
        const op={terminal_run:'command',git_status:'status',git_commit:'commit'}[call.name];
        return assistantJson(await projectOperation(op,args.command||args.message,args.files,true,action.confirmed));
      }
      if (call.name === 'compile_script' && !permission.write) {
        var check = await compileRequest(source.value);
        return assistantJson({ ok: check.ok, summary: check.summary, error: check.error, saved: false });
      }
      return await executeAllowedTool(call, action.confirmed);
    } catch (error) { return assistantToolFailure(error.message); }
  }

  function executeAllowedTool(call, confirmed) {
    var rawArgs = call && call.arguments ? call.arguments : '{}';
    var args;
    try {
      args = typeof rawArgs === 'string' ? JSON.parse(rawArgs || '{}') : rawArgs;
      if (!args || typeof args !== 'object' || Array.isArray(args))
        throw new Error('objet JSON attendu');
    } catch (error) {
      return Promise.resolve(assistantToolFailure('arguments JSON invalides : ' + error.message));
    }
    var tool = call && call.name;
    if (tool && tool.indexOf('mcp__') === 0) {
      return fetch('api/mcp/call', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: tool, project: scope, arguments: JSON.stringify(args), confirmed: confirmed })
      }).then(function (response) {
        return response.text().then(function (text) {
          var data;
          try { data = JSON.parse(text); }
          catch (error) { return assistantToolFailure('réponse MCP illisible (HTTP ' + response.status + ')'); }
          if (!response.ok || !data || !data.ok)
            return assistantToolFailure((data && data.error) || ('HTTP ' + response.status));
          return assistantJson({ ok: !data.isError, content: data.content, isError: !!data.isError,
            error: data.isError ? data.content : undefined });
        });
      }).catch(function (error) { return assistantToolFailure(error.message); });
    }
    if (tool === 'list_docs') return assistantDocsRequest('api/docs');
    if (tool === 'search_docs') return assistantDocsRequest('api/docs/search', {
      query: typeof args.query === 'string' ? args.query : '',
      source: typeof args.source === 'string' ? args.source : undefined,
      limit: typeof args.limit === 'number' ? args.limit : undefined
    });
    if (tool === 'read_doc') return assistantDocsRequest('api/docs/read', {
      id: typeof args.id === 'string' ? args.id : '',
      offset: typeof args.offset === 'number' ? args.offset : undefined,
      limit: typeof args.limit === 'number' ? args.limit : undefined
    });
    if (tool === 'compile_script') {
      return compile({ keepTab: true }).then(function (data) {
        if (!data) return assistantToolFailure('compilation sans réponse');
        if (data.ok) {
          return assistantJson({ ok: true, summary: data.summary, notes: data.notes || [] });
        }
        return assistantJson({ ok: false, error: data.error || { message: 'compilation échouée' } });
      });
    }
    if (tool === 'edit_editor') {
      try { return Promise.resolve(assistantEditEditor(args)); }
      catch (error) { return Promise.resolve(assistantToolFailure(error.message)); }
    }
    var project;
    try { project = assistantProjectOrThrow(); }
    catch (error) { return Promise.resolve(assistantToolFailure(error.message)); }
    try {
      if (tool === 'list_files') {
        return Promise.resolve(assistantJson({
          ok: true,
          project: {
            id: project.projectId || project.id || currentProject || '',
            title: project.title || '',
            script: project.script || ''
          },
          files: (project.files || []).map(function (file) {
            return { name: file.name, kind: file.kind || '', editable: isEditableFile(file.name), linked: !!file.linked };
          }),
          directories: project.directories || [],
          links: project.links || []
        }));
      }
      if (tool === 'read_file') {
        var readName = assistantNormalizeName(args.name);
        if (!assistantHasFile(project, readName)) throw new Error('fichier inconnu dans le projet : ' + readName);
        return assistantReadText(project, readName).then(function (text) {
          var truncated = text.length > ASSISTANT_MAX_FILE_CHARS;
          return assistantJson({
            ok: true, name: readName,
            content: truncated ? text.slice(0, ASSISTANT_MAX_FILE_CHARS) : text,
            truncated: truncated, size: text.length
          });
        });
      }
      if (tool === 'open_file') {
        return assistantOpenFile(project, assistantNormalizeName(args.name));
      }
      if (tool === 'create_file') {
        return assistantCreateFile(project, args);
      }
      if (tool === 'create_folder') {
        assistantRequireWritable(project);
        var folderName = assistantNormalizeName(args.name);
        return mutateProject(project, 'folder', { name: folderName }).then(function () {
          return assistantJson({ ok: true, created: folderName, folder: true });
        });
      }
      if (tool === 'edit_file') {
        return assistantEditFile(project, args);
      }
      if (tool === 'delete_file') {
        return assistantDeleteFile(project, args);
      }
      return Promise.resolve(assistantToolFailure('outil inconnu : ' + tool));
    } catch (error) {
      return Promise.resolve(assistantToolFailure(error.message));
    }
  }

  function assistantToolDisplay(call, resultText) {
    var detail = '';
    try {
      var args = JSON.parse((call && call.arguments) || '{}');
      if (args && args.name) detail = ' — ' + args.name;
      else if (args && typeof args.id === 'string') detail = ' — ' + args.id;
      else if (args && typeof args.query === 'string') detail = ' — ' + args.query;
      else if (args && typeof args.old === 'string') detail = ' — remplacement ciblé';
    } catch (error) { /* arguments illisibles : déjà signalé par le résultat */ }
    var summary = 'ok';
    try {
      var parsed = JSON.parse(resultText);
      if (parsed.ok === false) summary = 'échec : ' + (parsed.error || 'inconnu');
      else if (parsed.changed === false) summary = 'inchangé';
      else if (call.name === 'compile_script' && parsed.summary)
        summary = 'ok (' + parsed.summary.agents + ' agents, ' + parsed.summary.behaviours + ' comportements)';
      else if (call.name === 'list_files') summary = 'ok (' + (parsed.files || []).length + ' fichiers)';
      else if (call.name === 'list_docs') summary = 'ok (' + (parsed.docs || []).length + ' documents)';
      else if (call.name === 'search_docs') summary = 'ok (' + (parsed.matches || []).length + ' résultat(s))';
      else if (call.name === 'read_doc') summary = 'ok (' + (parsed.content || '').length + ' caractères' +
        (parsed.nextOffset != null ? ', suite à ' + parsed.nextOffset : '') + ')';
    } catch (error) {
      summary = String(resultText || '').slice(0, 120);
    }
    return '🔧 ' + (call ? call.name : 'outil') + detail + ' → ' + summary;
  }

  function executeAssistantTools(calls) {
    const rev=revision;
    acceptBatch=false;
    batchEdits=calls.filter(call=>['edit_editor','edit_file'].includes(call.name));
    var results = [];
    var chain = Promise.resolve();
    calls.forEach(function (call) {
      chain = chain.then(function () {
        if(rev!==revision)throw Error('Contexte modifié.');
        if (assistantStatus) assistantStatus.textContent = 'outil : ' + call.name + '…';
        return executeAssistantTool(call).then(function (content) {
          if(rev!==revision)throw Error('Contexte modifié.');
          if(batchEdits[0]===call)batchEdits.shift();
          recordEvent(call.name,/"ok":\s*false/.test(content)?'refus ou erreur':'ok');
          var excerpt = assistantToolExcerpt(content, assistantMaxToolResultChars);
          results.push({ id: call.id, name: call.name, content: excerpt });
          appendAssistantBubble('tool', assistantToolDisplay(call, content) +
            (excerpt !== content ? ' · résultat tronqué' : ''));
        });
      });
    });
    return chain.then(function () { return results; });
  }

  function assistantMessagesForRequest() {
    var messages = assistantHistory.slice(-30);
    while (messages.length && messages[0].role === 'tool') messages.shift();
    // Garder les échanges et les identifiants d'appel. Réduire d'abord les
    // anciens résultats, uniquement dans la copie destinée au serveur.
    var remaining = assistantMaxConversationChars;
    messages.forEach(function (message) {
      if (message.role === 'tool') {
        remaining -= Math.min(message.content.length, assistantTruncation.length);
        return;
      }
      remaining -= (message.content || '').trim().length;
      (message.toolCalls || []).forEach(function (call) {
        remaining -= (call.arguments || '{}').length;
      });
    });
    for (var i = messages.length - 1; i >= 0; i--) {
      var message = messages[i];
      if (message.role !== 'tool') continue;
      var reserved = Math.min(message.content.length, assistantTruncation.length);
      var limit = Math.min(assistantMaxToolResultChars, reserved + Math.max(0, remaining));
      var content = assistantToolExcerpt(message.content, limit);
      remaining -= content.length - reserved;
      if (content !== message.content) messages[i] = Object.assign({}, message, { content: content });
    }
    return messages;
  }

  function drainAssistantSteer() {
    while (assistantSteerQueue.length) {
      var steer = assistantSteerQueue.shift();
      assistantHistory.push({ role: 'user', content: steer });
      appendAssistantBubble('steer', '↪ steer : ' + steer);
    }
  }

  function runAssistantTurn() {
    var rounds = 0;
    syncSpace();
    var turnRevision=revision, turnProject = currentProject;
    function step() {
      if (rounds++ >= assistantToolRoundLimit) {
        appendAssistantBubble('error', 'Assistant : trop d\'appels d\'outils successifs, arrêt.');
        return Promise.resolve();
      }
      drainAssistantSteer();
      var selection = '';
      if (source.selectionStart !== source.selectionEnd)
        selection = source.value.slice(source.selectionStart, source.selectionEnd);
      if(turnRevision!==revision)return Promise.resolve();
      var contextCount = 0;
      return Promise.resolve()
        .then(function () { return assistantContext(); })
        .then(function (projectContext) {
          if(turnRevision!==revision)throw Error("Contexte modifié.");
          contextCount = (projectContext.projectFiles || []).length;
          var payload = {
            messages: assistantMessagesForRequest(),
            script: projectContext.context==='script' ? source.value : '',
            project: scope,
            selection: projectContext.context==='selection' ? selection : '',
            compileError: projectContext.context==='script' ? (lastErrorMessage || '') : '',
            projectId: projectContext.projectId || '',
            projectTitle: projectContext.projectTitle || '',
            projectDescription: projectContext.projectDescription || '',
            projectFiles: projectContext.projectFiles || []
          };
          return fetch('api/assistant', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
          });
        })
        .then(function (response) {
          return response.json().catch(function () {
            return { ok: false, error: 'HTTP ' + response.status };
          });
        })
        .then(function (data) {
          if (!data || !data.ok) throw new Error((data && data.error) || 'erreur');
          if(turnRevision!==revision)return;
          recordEvent('Message · '+contextCount+' fichier(s)');
          var reply = data.reply || '';
          var toolCalls = data.toolCalls || [];
          if (data.warning) appendAssistantBubble('tool', '⚠ ' + data.warning);
          if (reply) appendAssistantBubble('assistant', reply);
          if (assistantStatus) {
            var status = data.model ? 'modèle : ' + data.model : '';
            if (data.reasoningEffort) status += (status ? ' · ' : '') + 'réflexion : ' + data.reasoningEffort;
            if (contextCount) status += (status ? ' · ' : '') + 'projet : ' + contextCount + ' fichier(s)';
            if (toolCalls.length) status += (status ? ' · ' : '') + 'outils en cours…';
            assistantStatus.textContent = status;
          }
          if (toolCalls.length) {
            if (turnProject !== currentProject || turnRevision!==revision)
              throw new Error('Projet ou autorisations modifiés. Relancez la demande.');
            assistantHistory.push({ role: 'assistant', content: reply, toolCalls: toolCalls });
            return executeAssistantTools(toolCalls).then(function (results) {
              if(turnRevision!==revision)return;
              results.forEach(function (result) {
                assistantHistory.push({
                  role: 'tool', toolCallId: result.id, name: result.name, content: result.content
                });
              });
              return step();
            });
          }
          assistantHistory.push({ role: 'assistant', content: reply });
          if (assistantSteerQueue.length) return step();
          return Promise.resolve();
        })
        .catch(function (error) {
          appendAssistantBubble('error', 'Échec : ' + error.message);
          if (assistantStatus) assistantStatus.textContent = 'échec';
        });
    }
    return step().finally(function () { assistantBusy = false; });
  }

  function sendAssistant() {
    if (!assistantAvailable || !assistantInput) return;
    if(workspaceData && level('chat')===1 && workspaceData.options.confirmation!=='none' && !confirm('Envoyer cette requête et le contexte affiché ?'))return;
    var raw = assistantInput.value.trim();
    if (!raw) return;
    if (assistantBusy) {
      var steerMatch = raw.match(/^\/steer(?:\s+([\s\S]*))?$/i);
      if (steerMatch) {
        var steerText = (steerMatch[1] || '').trim();
        if (!steerText) {
          if (assistantStatus) assistantStatus.textContent = 'usage : /steer message';
          return;
        }
        assistantSteerQueue.push(steerText);
        assistantInput.value = '';
        appendAssistantBubble('steer', '↪ steer : ' + steerText);
        if (assistantStatus) assistantStatus.textContent = 'steer ajouté : il sera transmis au prochain pas de l\'assistant';
        return;
      }
      if (assistantStatus) assistantStatus.textContent = 'assistant occupé : utilisez « /steer message » pour ajouter une demande';
      return;
    }
    var text = raw;
    var idleSteer = text.match(/^\/steer\s+([\s\S]+)$/i);
    if (idleSteer) text = idleSteer[1].trim();
    if (!text) return;
    assistantInput.value = '';
    assistantBusy = true;
    if (assistantStatus) assistantStatus.textContent = 'réflexion…';
    appendAssistantBubble('user', text);
    assistantHistory.push({ role: 'user', content: text });
    runAssistantTurn();
  }
  if (assistantForm) assistantForm.addEventListener('submit', function (event) {
    event.preventDefault();
    sendAssistant();
  });
  if (assistantInput) assistantInput.addEventListener('keydown', function (event) {
    if (event.key !== 'Enter' || event.isComposing || event.shiftKey) return;
    event.preventDefault();
    sendAssistant();
  });
  if (assistantClearBtn) assistantClearBtn.addEventListener('click', function () {
    assistantHistory = [];
    assistantSteerQueue = [];
    if (assistantLog) assistantLog.innerHTML = assistantPlaceholder;
    if (assistantStatus) assistantStatus.textContent = '';
    if (assistantInput) assistantInput.focus();
  });

  // ---------------------------------------------------------------- terminal local (backend)
  // Terminal PTY dans le dossier du projet. Le panneau peut être masqué sans fermer la
  // session (la WebSocket reste ouverte et xterm conserve son tampon). Alt+R envoie la
  // sélection de l'éditeur, Alt+Shift+R tout le fichier, avec une ligne vide finale pour
  // les interpréteurs (R, Python, Julia, shell).

  var terminalAvailable = false;
  var terminalInstance = null;
  var terminalFitAddon = null;
  var terminalSocket = null;
  var terminalSocketProject = null;
  var terminalPending = [];
  var terminalXtermPromise = null;
  var terminalHeight = 260;
  var terminalResizeObserver = null;
  var terminalPanel = document.getElementById('terminal-panel');
  var terminalSplitter = document.getElementById('terminal-splitter');
  var terminalHost = document.getElementById('terminal-host');
  var terminalStatusEl = document.getElementById('terminal-status');
  var terminalProjectLabel = document.getElementById('terminal-project-label');
  var terminalToggleBtn = document.getElementById('toggle-terminal');

  (function initTerminalHeight() {
    try {
      var saved = parseInt(localStorage.getItem('paul.terminalHeight'), 10);
      if (isFinite(saved) && saved >= 90 && saved <= 1200) terminalHeight = saved;
    } catch (error) { /* stockage indisponible */ }
  })();

  function terminalProjectInfo() {
    if (typeof projectInfo !== 'undefined' && projectInfo && currentProject && projectInfo[currentProject]) {
      return projectInfo[currentProject];
    }
    return null;
  }

  function terminalProjectId() {
    var info = terminalProjectInfo();
    if (info && info.projectId) return info.projectId;
    if (info && info.id && typeof info.id === 'string' &&
        info.id.indexOf('local:') !== 0 && info.id.indexOf('home:') !== 0) {
      return info.id;
    }
    if (typeof currentProject === 'string' && currentProject &&
        currentProject.indexOf('local:') !== 0 && currentProject.indexOf('home:') !== 0) {
      return currentProject;
    }
    return '';
  }

  function terminalProjectPath() {
    var info = terminalProjectInfo();
    if (info && typeof info.homePath === 'string') return info.homePath;
    return '';
  }

  function terminalProjectTitle() {
    try {
      if (typeof projectInfo !== 'undefined' && projectInfo && currentProject && projectInfo[currentProject]) {
        return projectInfo[currentProject].title || currentProject;
      }
    } catch (error) { /* ignore */ }
    return currentProject || 'home PAUL';
  }

  function setTerminalStatus(text, bad) {
    if (!terminalStatusEl) return;
    terminalStatusEl.textContent = text || '';
    terminalStatusEl.style.color = bad ? '#fca5a5' : '';
  }

  function applyTerminalStyle() {
    var panel = document.getElementById('terminal-panel');
    var host = document.getElementById('terminal-host');
    var bg = styleSettings.terminalBg || STYLE_DEFAULTS.terminalBg;
    var fg = styleSettings.terminalFg || STYLE_DEFAULTS.terminalFg;
    if (panel) panel.style.backgroundColor = bg;
    if (host) host.style.backgroundColor = bg;
    if (terminalInstance) {
      terminalInstance.options.theme = {
        background: bg,
        foreground: fg,
        cursor: fg,
        cursorAccent: bg,
        selectionBackground: 'rgba(96, 165, 250, .35)'
      };
      terminalInstance.options.fontFamily = STYLE_FONTS[styleSettings.terminalFont] || STYLE_FONTS.system;
      terminalInstance.options.fontSize = styleSettings.terminalSize || 13;
      scheduleTerminalFit();
    }
  }

  function bindTerminalStyleControls() {
    var bg = document.getElementById('style-terminal-bg');
    if (bg) bg.addEventListener('input', function () {
      if (/^#[0-9a-fA-F]{6}$/.test(bg.value)) { styleSettings.terminalBg = bg.value; saveStyleSettings(); }
    });
    var fg = document.getElementById('style-terminal-fg');
    if (fg) fg.addEventListener('input', function () {
      if (/^#[0-9a-fA-F]{6}$/.test(fg.value)) { styleSettings.terminalFg = fg.value; saveStyleSettings(); }
    });
    var font = document.getElementById('style-terminal-font');
    if (font) font.addEventListener('change', function () {
      if (STYLE_FONTS[font.value]) { styleSettings.terminalFont = font.value; saveStyleSettings(); }
    });
    var size = document.getElementById('style-terminal-size');
    if (size) size.addEventListener('change', function () {
      var value = parseInt(size.value, 10);
      if (!isFinite(value)) value = STYLE_DEFAULTS.terminalSize;
      styleSettings.terminalSize = Math.max(8, Math.min(28, value));
      saveStyleSettings();
    });
  }
  bindTerminalStyleControls();

  function ensureXtermLoaded() {
    if (window.Terminal && window.FitAddon) return Promise.resolve();
    if (terminalXtermPromise) return terminalXtermPromise;
    terminalXtermPromise = new Promise(function (resolve, reject) {
      var css = document.createElement('link');
      css.rel = 'stylesheet';
      css.href = 'vendor/xterm/xterm.min.css';
      document.head.appendChild(css);
      var script = document.createElement('script');
      script.src = 'vendor/xterm/xterm.min.js';
      script.onload = function () {
        var fit = document.createElement('script');
        fit.src = 'vendor/xterm/addon-fit.min.js';
        fit.onload = function () { resolve(); };
        fit.onerror = function () { reject(new Error('module xterm addon-fit introuvable')); };
        document.head.appendChild(fit);
      };
      script.onerror = function () { reject(new Error('module xterm introuvable')); };
      document.head.appendChild(script);
    });
    return terminalXtermPromise;
  }

  function scheduleTerminalFit() {
    if (terminalFitTimer) clearTimeout(terminalFitTimer);
    terminalFitTimer = setTimeout(fitTerminal, 50);
  }
  var terminalFitTimer = null;

  function fitTerminal() {
    if (!terminalInstance || !terminalFitAddon || !terminalPanel || terminalPanel.hidden) return;
    if (!terminalHost) return;
    var rect = terminalHost.getBoundingClientRect();
    if (rect.width < 30 || rect.height < 20) return;
    try { terminalFitAddon.fit(); } catch (error) { /* terminal masqué */ }
    if (terminalInstance.cols && terminalInstance.rows)
      terminalSend({ type: 'resize', cols: terminalInstance.cols, rows: terminalInstance.rows });
  }

  function initTerminal() {
    if (terminalInstance) return Promise.resolve();
    return ensureXtermLoaded().then(function () {
      if (terminalInstance) return;
      if (!window.Terminal || !window.FitAddon) throw new Error('xterm indisponible');
      terminalInstance = new window.Terminal({
        cursorBlink: true,
        convertEol: false,
        scrollback: 5000,
        allowTransparency: false,
        fontFamily: STYLE_FONTS[styleSettings.terminalFont] || STYLE_FONTS.system,
        fontSize: styleSettings.terminalSize || 13,
        theme: {
          background: styleSettings.terminalBg || STYLE_DEFAULTS.terminalBg,
          foreground: styleSettings.terminalFg || STYLE_DEFAULTS.terminalFg,
          cursor: styleSettings.terminalFg || STYLE_DEFAULTS.terminalFg,
          cursorAccent: styleSettings.terminalBg || STYLE_DEFAULTS.terminalBg,
          selectionBackground: 'rgba(96, 165, 250, .35)'
        }
      });
      terminalFitAddon = new window.FitAddon.FitAddon();
      terminalInstance.loadAddon(terminalFitAddon);
      terminalInstance.open(terminalHost);
      applyTerminalStyle();
      terminalInstance.onData(function (data) { terminalSend({ type: 'input', data: data }); });
      if (window.ResizeObserver && terminalHost) {
        terminalResizeObserver = new ResizeObserver(function () { scheduleTerminalFit(); });
        terminalResizeObserver.observe(terminalHost);
      }
    });
  }

  function terminalSend(message) {
    var payload = JSON.stringify(message);
    if (terminalSocket && terminalSocket.readyState === 1) {
      terminalSocket.send(payload);
    } else if (message.type === 'input') {
      terminalPending.push(payload);
    }
  }

  function terminalName() {
    var id = terminalProjectId();
    if (id) return id;
    var path = terminalProjectPath();
    if (path) return 'path:' + path;
    return 'home';
  }

  function connectTerminal() {
    if(!workspaceData?.options.systemShell || ws('terminal-host').hidden)return Promise.resolve();
    return initTerminal().then(function () {
      var key = terminalName();
      if (terminalSocket && terminalSocketProject === key &&
          (terminalSocket.readyState === 0 || terminalSocket.readyState === 1)) {
        return Promise.resolve();
      }
      if (terminalSocket) {
        var old = terminalSocket;
        terminalSocket = null;
        try { old.close(); } catch (error) { /* déjà fermé */ }
      }
      terminalSocketProject = key;
      if (terminalProjectLabel) terminalProjectLabel.textContent = '— ' + terminalProjectTitle();
      var proto = window.location.protocol === 'https:' ? 'wss:' : 'ws:';
      var cols = terminalInstance ? (terminalInstance.cols || 120) : 120;
      var rows = terminalInstance ? (terminalInstance.rows || 30) : 30;
      var url = proto + '//' + window.location.host + '/api/terminal/ws?project=' +
        encodeURIComponent(terminalProjectId()) + '&path=' + encodeURIComponent(terminalProjectPath()) +
        '&cols=' + cols + '&rows=' + rows;
      setTerminalStatus('connexion…');
      return new Promise(function (resolve) {
        var ws;
        try { ws = new WebSocket(url); } catch (error) {
          setTerminalStatus('terminal indisponible', true);
          resolve();
          return;
        }
        ws.binaryType = 'arraybuffer';
        terminalSocket = ws;
        ws.onopen = function () {
          if (terminalSocket !== ws) return;
          setTerminalStatus('prêt');
          var pending = terminalPending.slice();
          terminalPending = [];
          pending.forEach(function (item) { try { ws.send(item); } catch (error) { /* ignore */ } });
          fitTerminal();
          resolve();
        };
        ws.onmessage = function (event) {
          if (terminalSocket !== ws || !terminalInstance) return;
          if (typeof event.data === 'string') {
            try {
              var message = JSON.parse(event.data);
              if (message.type === 'exit') {
                terminalInstance.write('\r\n[terminal terminé — code ' + message.code + ']\r\n');
                setTerminalStatus('terminé');
              }
            } catch (error) { /* texte ignoré */ }
          } else if (event.data) {
            try {
              terminalInstance.write(new Uint8Array(event.data));
            } catch (error) {
              setTerminalStatus('erreur d\'affichage : ' + error.message, true);
            }
          }
        };
        ws.onclose = function () {
          if (terminalSocket === ws) {
            terminalSocket = null;
            setTerminalStatus('déconnecté');
          }
          resolve();
        };
        ws.onerror = function () {
          if (terminalSocket === ws) setTerminalStatus('erreur de connexion', true);
          resolve();
        };
      });
    });
  }

  function refreshTerminalProject() {
    if (!terminalAvailable || !terminalPanel || terminalPanel.hidden) return;
    if (typeof terminalInstance !== 'undefined' && terminalInstance) terminalInstance.clear();
    terminalPending = [];
    connectTerminal().then(function () { setTimeout(fitTerminal, 50); });
  }

  function clampTerminalHeight(px) {
    var workspace = document.getElementById('workspace');
    var max = workspace ? Math.max(140, workspace.clientHeight - 160) : 900;
    return Math.max(90, Math.min(max, Math.round(px)));
  }

  function applyTerminalHeight() {
    if (!terminalPanel) return;
    terminalHeight = clampTerminalHeight(terminalHeight);
    terminalPanel.style.height = terminalHeight + 'px';
  }

  function setTerminalVisible(visible) {
    if (!terminalPanel || !terminalSplitter || !terminalAvailable) return;
    terminalPanel.hidden = !visible;
    terminalSplitter.hidden = !visible;
    if (terminalToggleBtn) terminalToggleBtn.classList.toggle('active', visible);
    if (visible) {
      applyTerminalHeight();
      connectTerminal().then(function () { setTimeout(fitTerminal, 60); });
    }
  }

  if (terminalToggleBtn) terminalToggleBtn.addEventListener('click', function () {
    setTerminalVisible(terminalPanel.hidden);
  });
  var terminalHideBtn = document.getElementById('terminal-hide');
  if (terminalHideBtn) terminalHideBtn.addEventListener('click', function () { setTerminalVisible(false); });
  var terminalClearBtn = document.getElementById('terminal-clear');
  if (terminalClearBtn) terminalClearBtn.addEventListener('click', function () {
    ws('ws-output').textContent='';
    if (terminalInstance) terminalInstance.clear();
  });
  var terminalCloseBtn = document.getElementById('terminal-close');
  if (terminalCloseBtn) terminalCloseBtn.addEventListener('click', function () {
    if(ws('terminal-host').hidden){setTerminalVisible(false);return;}
    ws('terminal-host').hidden=true;ws('ws-output').hidden=ws('ws-command').hidden=false;
    ws('ws-pty').textContent='Session interactive';
    var key = terminalName();
    if (terminalSocket) { try { terminalSocket.close(); } catch (error) { /* ignore */ } terminalSocket = null; }
    terminalPending = [];
    if (terminalInstance) terminalInstance.clear();
    fetch('api/terminal/close', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ project: terminalProjectId(), path: terminalProjectPath() })
    }).catch(function () { /* ignore */ });
    setTerminalStatus('arrêté');
  });

  if (terminalSplitter) {
    terminalSplitter.addEventListener('mousedown', function (event) {
      if (!terminalPanel || terminalPanel.hidden) return;
      event.preventDefault();
      var startY = event.clientY;
      var startHeight = terminalPanel.getBoundingClientRect().height;
      terminalSplitter.classList.add('dragging');
      document.body.style.userSelect = 'none';
      document.body.style.cursor = 'ns-resize';
      function move(moveEvent) {
        terminalHeight = clampTerminalHeight(startHeight + (startY - moveEvent.clientY));
        terminalPanel.style.height = terminalHeight + 'px';
        scheduleTerminalFit();
      }
      function up() {
        document.removeEventListener('mousemove', move);
        document.removeEventListener('mouseup', up);
        terminalSplitter.classList.remove('dragging');
        document.body.style.userSelect = '';
        document.body.style.cursor = '';
        try { localStorage.setItem('paul.terminalHeight', String(terminalHeight)); } catch (error) { /* ignore */ }
        fitTerminal();
      }
      document.addEventListener('mousemove', move);
      document.addEventListener('mouseup', up);
    });
  }
  window.addEventListener('resize', scheduleTerminalFit);

  function activeEditorTextarea() {
    var focused = document.activeElement;
    if (focused && focused.tagName === 'TEXTAREA' && focused.closest && focused.closest('#file-panes')) return focused;
    var pane = document.querySelector('#file-panes .file-pane.active');
    if (pane) {
      var areas = pane.querySelectorAll('textarea');
      if (areas.length) return areas[0];
    }
    return document.getElementById('source');
  }

  function sendEditorToTerminal(whole) {
    if (!terminalAvailable) { setStatus('terminal indisponible dans cette version', 'bad'); return; }
    var area = activeEditorTextarea();
    if (!area) return;
    var text;
    if (whole) text = area.value;
    else if (area.selectionStart !== area.selectionEnd) text = area.value.slice(area.selectionStart, area.selectionEnd);
    else { setStatus('aucune sélection à envoyer au terminal', 'bad'); return; }
    if (!text || !text.trim()) { setStatus('rien à envoyer au terminal', 'bad'); return; }
    if(ws('terminal-host').hidden){
      setTerminalVisible(true); ws('ws-input').value=text; ws('ws-input').focus();return;
    }
    var payload = text.replace(/\s+$/, '') + '\n\n';
    setTerminalVisible(true);
    connectTerminal().then(function () {
      terminalSend({ type: 'input', data: payload });
      if (terminalInstance) terminalInstance.focus();
      setStatus('envoyé au terminal', 'ok');
    }).catch(function (error) {
      setStatus('terminal : ' + (error.message || 'échec'), 'bad');
    });
  }

  document.addEventListener('keydown', function (event) {
    if (!event.altKey || event.ctrlKey || event.metaKey || event.code !== 'KeyR') return;
    var target = event.target;
    if (target && target.closest && target.closest('#terminal-panel')) return;
    if (target && target.closest && target.closest('.panel')) return;
    if (target && (target.tagName === 'INPUT' || target.tagName === 'SELECT' || target.isContentEditable)) return;
    if (target && target.tagName === 'TEXTAREA' && !(target.closest && target.closest('#file-panes'))) return;
    event.preventDefault();
    sendEditorToTerminal(!!event.shiftKey);
  });

  function loadSessionConfig() {
    // Export statique : nisma-config.json est posé à côté de index.html. Service : api/session-config.
    return fetch('nisma-config.json', { cache: 'no-store' })
      .then(function (response) {
        if (!response.ok) throw new Error('configuration statique absente');
        return response.json();
      })
      .then(function (config) {
        if (!config || config.mode !== 'static') throw new Error('configuration inconnue');
        staticMode = true;
        staticCompilerReady = import('./nisma-wasm.js').then(function () {
          if (!window.nismaStaticCompile) throw new Error('compilateur statique indisponible');
        });
        staticCompilerReady.catch(function () { /* revu au moment de compiler */ });
        return config;
      })
      .catch(function () {
        return fetch('api/session-config', { cache: 'no-store' })
          .then(function (response) { return response.json(); });
      });
  }

  restoreSaveHandle();
  loadSessionConfig()
    .then(function (config) {
      sessionConfig = config;
      terminalAvailable = !!config?.terminal && !staticMode;
      if (terminalToggleBtn) terminalToggleBtn.hidden = !terminalAvailable;
    })
    .catch(function () {
      sessionConfig = { mode: 'service', allowedReturnOrigins: [] };
      terminalAvailable = false;
      if (terminalToggleBtn) terminalToggleBtn.hidden = true;
    })
    .then(function () { if(sessionConfig?.terminal&&!staticMode)syncSpace();startSession(); loadAssistantConfig(); loadFileTypes(); });
})();
