/* NISMA — atelier. Aucune dépendance : le surlignage est lexical, la compilation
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
    '|([A-Za-z_\\u00C0-\\u024F][\\w\\u00C0-\\u024F]*)' + // 6 mot
    '|(->|&&|\\|\\||>=|<=|==|!=|\\u2208|[><=!%])' +      // 7 opérateur
    '|([()\\[\\],;:.])',                      // 8 ponctuation
    'g'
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
  var summaryEl = document.getElementById('tab-summary');
  var problemsEl = document.getElementById('problems');
  var problemCount = document.getElementById('problemCount');
  var sendBtn = document.getElementById('send');
  var sessionBanner = document.getElementById('session-banner');

  var errorLine = 0;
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
    if (name === 'help') loadHelp();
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

  function compile() {
    if (busy) return;
    setBusy(true);
    setStatus('compilation…');

    compileRequest(source.value)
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
          render();
          showProblems([]);
          showSummary(data.summary, data.notes);
          jsonEl.textContent = data.nbd2;
          setStatus(data.summary.agents + ' agents · ' + data.summary.behaviours +
            ' comportements · ' + (data.summary.variables || 0) + ' variables · ' +
            data.summary.cells + ' cellules', 'ok');
          activateTab('summary');
        } else {
          lastNbd2 = null;
          compiledSource = null;
          lastSummary = null;
          lastNotes = null;
          updateSendState();
          downloadBtn.disabled = true;
          errorLine = data.error.line || 0;
          render();
          showProblems([{ line: data.error.line || 0, message: data.error.message }]);
          setStatus('erreur ligne ' + (data.error.line || '?'), 'bad');
          activateTab('problems');
        }
      })
      .catch(function (error) {
        setStatus(staticMode ? 'compilateur statique indisponible' : 'serveur injoignable', 'bad');
        showProblems([{ line: 0, message: String(error) }]);
        activateTab('problems');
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
    loadExamples();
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
      // pas de serveur en statique : seul postMessage peut renvoyer le modèle
      setStatus('envoi impossible en mode statique : rouvrez NISMA depuis NetBioDyn', 'bad');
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
    source.value = text;
    errorLine = 0;
    lastNbd2 = null;
    compiledSource = null;
    lastSummary = null;
    lastNotes = null;
    downloadBtn.disabled = true;
    jsonEl.textContent = '';
    summaryEl.innerHTML = '<p class="empty">Compilez le script pour voir ce qu\'il produit.</p>';
    showProblems([]);
    render();
    save();
    updateSendState();
    setStatus(label, '');
    activateTab('summary');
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
      loadSourceText(text, 'chargé : ' + file.name);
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
  });

  // ---------------------------------------------------------------- événements

  source.addEventListener('input', function () {
    alignClosingLabel();
    render();
    save();
    updateSendState();
  });
  source.addEventListener('scroll', syncScroll);

  source.addEventListener('keydown', function (event) {
    if (event.key === 'Tab') {
      event.preventDefault();
      if (event.shiftKey) {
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
        }
      } else {
        insertAtCursor('  ');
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
  }

  compileBtn.addEventListener('click', compile);
  downloadBtn.addEventListener('click', saveAs);
  loadBtn.addEventListener('click', function () { fileInput.click(); });
  fileInput.addEventListener('change', function () {
    var file = fileInput.files && fileInput.files[0];
    fileInput.value = '';
    loadLocalFile(file);
  });
  if (sendBtn) sendBtn.addEventListener('click', sendToNetBioDyn);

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
      '// Bienvenue dans l\'atelier NISMA.',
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

  function loadHelp() {
    if (helpTopics) return;
    helpTopics = [];
    fetch(staticMode ? 'data/help.json' : 'api/help')
      .then(function (response) { return response.json(); })
      .then(function (data) {
        helpTopics = data.topics || [];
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
      })
      .catch(function () {
        helpBody.innerHTML = '<p class="empty">Aide indisponible : le serveur ne répond pas.</p>';
      });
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
        button.textContent = 'Ouvrir dans l\'éditeur';
        button.addEventListener('click', function () { useScript(pre.textContent); });
        box.appendChild(button);
      })(blocks[i]);
    }
  }

  function showTutorial(id, item) {
    var items = tutorialList.querySelectorAll('button');
    for (var i = 0; i < items.length; i++) items[i].classList.toggle('active', items[i] === item);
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

  function loadTutorials() {
    if (tutorialsAsked) return;
    tutorialsAsked = true;
    fetch(staticMode ? 'data/tutorials.json' : 'api/tutorials')
      .then(function (response) { return response.json(); })
      .then(function (data) {
        var list = data.tutorials || [];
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
      })
      .catch(function () { tutorialList.innerHTML = '<p class="empty">Liste indisponible.</p>'; });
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
    .then(function (config) { sessionConfig = config; })
    .catch(function () { sessionConfig = { mode: 'service', allowedReturnOrigins: [] }; })
    .then(function () { startSession(); });
})();
