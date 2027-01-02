#!/usr/bin/env python3
"""Contrôle statique des modules de langue PAUL (interface + aide)."""
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WWW = ROOT / "wwwroot"
LANG = WWW / "langues"
checks = 0

def check(cond, message):
    global checks
    if not cond:
        print("ECHEC:", message)
        sys.exit(1)
    checks += 1

i18n = WWW / "i18n.js"
index = WWW / "index.html"
check(i18n.is_file(), "i18n.js présent")
check(index.is_file(), "index.html présent")
check((LANG / "index.json").is_file(), "langues/index.json présent")
js = i18n.read_text(encoding="utf-8")
html = index.read_text(encoding="utf-8")
idx = json.loads((LANG / "index.json").read_text(encoding="utf-8"))
langs = idx.get("languages", [])
codes = {l["code"] for l in langs}
expected = {
    "fr-FR", "en-US", "it-IT", "de-DE", "es-ES", "pt-PT", "ar-SA", "zh-CN", "ja-JP", "ko-KR",
    "vi-VN", "id-ID", "sw-KE", "hi-IN", "bn-BD", "th-TH", "ur-PK", "ha-NG", "am-ET",
    "tr-TR", "fa-IR", "pl-PL", "uk-UA", "ro-RO", "wo-SN", "rw-RW", "qu-PE", "gn-PY",
}
check(codes == expected, "les 10 langues sont déclarées dans index.json")
flags = {l["flag"] for l in langs}
check(flags == {"🇫🇷", "🇬🇧", "🇮🇹", "🇩🇪", "🇪🇸", "🇵🇹", "🇸🇦", "🇨🇳", "🇯🇵", "🇰🇷",
                "🇻🇳", "🇮🇩", "🇰🇪", "🇮🇳", "🇧🇩", "🇹🇭", "🇵🇰", "🇳🇬", "🇪🇹", "🇹🇷",
                "🇮🇷", "🇵🇱", "🇺🇦", "🇷🇴", "🇸🇳", "🇷🇼", "🇵🇪", "🇵🇾"}, "les 28 drapeaux sont présents")
check(all(any(l["direction"] == "rtl" for l in langs if l["code"] == code) for code in ("ar-SA", "fa-IR", "ur-PK")), "langues RTL déclarées")
check('id="paul-language"' in html and 'id="language-template"' in html, "sélecteur et lien modèle dans index.html")
check('id="language-template"' in html and 'download' in html, "modèle de langue téléchargeable")
check('data-settings-tab="language"' in html and 'settings-lang-core' in html and 'settings-lang-terms' in html and 'settings-lang-commands' in html and 'settings-lang-alphabet' in html, "réglages linguistiques dans les Settings")
check("paulLanguageSettings" in js and "displayModule" in js and "terminology" in js, "i18n.js applique les niveaux optionnels")
check("readLanguageSettings" in (WWW / "app.js").read_text(encoding="utf-8"), "app.js lit les réglages linguistiques")
check('src="i18n.js"' in html and html.index('src="i18n.js"') < html.index('src="app.js"'), "i18n.js chargé avant app.js")
check("paulLanguage" in js, "clé localStorage")
check("langues/index.json" in js and "langues/' + current.code" in js, "i18n.js charge les modules JSON")
check("setAttribute('dir', 'ltr')" in js, "interface reste LTR")
check("setAttribute('dir', 'rtl')" not in js, "pas de direction RTL globale")
check("unicode-bidi: plaintext" in (WWW / "app.css").read_text(encoding="utf-8"), "direction du texte arabe seulement")
check("dir', 'auto'" in js, "champs de saisie en dir=auto")
check("helpTopics" in js and "tutorials" in js, "i18n.js expose l'aide et les tutoriels du module")
fr_mod = json.loads((LANG / "fr-FR.json").read_text(encoding="utf-8"))
fr_titles = {t.get("id"): t.get("title") for t in fr_mod.get("tutorials", [])}
for code in sorted(expected):
    path = LANG / f"{code}.json"
    check(path.is_file(), f"module {code} présent")
    mod = json.loads(path.read_text(encoding="utf-8"))
    check(mod.get("kind") == "paul-language" and mod.get("code") == code, f"module {code} valide")
    iface = mod.get("interface", {})
    check(isinstance(iface, dict) and len(iface) >= 500, f"{code}: interface complète ({len(iface)})")
    topics = mod.get("help", {}).get("topics", [])
    check(len(topics) >= 3 and all(t.get("html") and t.get("title") for t in topics), f"{code}: aide complète ({len(topics)} sujets)")
    tuts = mod.get("tutorials", [])
    check(len(tuts) == 6 and all(t.get("html") and t.get("title") and t.get("summary") for t in tuts), f"{code}: tutoriels complets ({len(tuts)})")
    check(isinstance(mod.get("terminology"), dict) and len(mod["terminology"]) >= 50, f"{code}: terminologie scientifique")
    check(isinstance(mod.get("commands"), dict) and len(mod["commands"]) >= 30, f"{code}: table des commandes")
    if code != "fr-FR":
        check(any(v != k for k, v in iface.items()), f"{code}: interface traduite")
        check(any("Créer" not in t.get("title", "") for t in topics), f"{code}: titres d'aide traduits")
        check(all(t.get("title") != fr_titles.get(t.get("id")) for t in tuts), f"{code}: titres de tutoriels traduits")
tmpl = json.loads((LANG / "_template.json").read_text(encoding="utf-8"))
check(tmpl.get("code") == "xx-XX" and len(tmpl.get("interface", {})) >= 500 and len(tmpl.get("help", {}).get("topics", [])) >= 3 and len(tmpl.get("tutorials", [])) == 6 and len(tmpl.get("terminology", {})) >= 50 and len(tmpl.get("commands", {})) >= 30, "modèle de langue complet")
try:
    subprocess.run(["node", "--check", str(i18n)], check=True, capture_output=True)
    checks += 1
except Exception as exc:
    print("ECHEC: node --check i18n.js:", exc)
    sys.exit(1)

print(f"OK i18n: {checks} contrôles")
