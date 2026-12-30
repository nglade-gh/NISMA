#!/usr/bin/env python3
"""Contrôles du fichier de configuration PAUL (--apply-config / --validate-config)."""
import json
import os
import pathlib
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"
DOTNET = os.environ.get("DOTNET", "/workspace/dotnet/dotnet")
FAKE = ROOT / "NISMA_Ide" / "tests" / "fake_mcp_server.py"
checks = []
failures = []


def check(condition, label):
    checks.append(label)
    if condition:
        print("  ok  " + label)
    else:
        failures.append(label)
        print("  FAIL " + label)


def run(mode, config_path, settings_path, extra_env=None):
    env = os.environ.copy()
    env.update({
        "PAUL_SETTINGS_FILE": str(settings_path),
        "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT": "1",
    })
    if extra_env:
        env.update(extra_env)
    return subprocess.run([DOTNET, str(DLL), mode, str(config_path)],
                          cwd=str(ROOT / "NISMA_Ide"), env=env,
                          capture_output=True, text=True, timeout=40)


with tempfile.TemporaryDirectory(prefix="paul-config-import-") as temp:
    temp = pathlib.Path(temp)
    settings = temp / "settings.json"
    key_file = temp / "api.key"
    key_file.write_text("sk-key-from-file\n")
    os.chmod(key_file, 0o600)
    config = temp / "paul.config.json"
    valid = {
        "version": 1,
        "assistant": {
            "url": "http://127.0.0.1:11434/v1",
            "model": "modele-test",
            "apiKey": "${PAUL_TEST_CONFIG_KEY}",
            "enabled": True,
            "reasoningEffort": "medium",
            "maxTokens": 8192,
        },
        "mcpServers": [
            {"name": "demo", "icon": "🔬", "command": sys.executable,
             "arguments": [str(FAKE)], "enabled": True},
        ],
    }
    config.write_text(json.dumps(valid, ensure_ascii=False))

    result = run("--validate-config", config, settings, {"PAUL_TEST_CONFIG_KEY": "sk-test-key"})
    check(result.returncode == 0 and "valide" in result.stdout and not settings.exists(),
          f"validation sans écriture des réglages ({result.returncode})")

    result = run("--apply-config", config, settings, {"PAUL_TEST_CONFIG_KEY": "sk-test-key"})
    check(result.returncode == 0 and "appliquée" in result.stdout,
          f"application de la configuration ({result.returncode}, {result.stderr.strip()})")
    check(settings.exists() and (settings.stat().st_mode & 0o777) == 0o600,
          "réglages écrits en permissions 600")
    saved = json.loads(settings.read_text())
    check(saved.get("assistantUrl") == "http://127.0.0.1:11434/v1" and
          saved.get("assistantModel") == "modele-test" and
          saved.get("assistantApiKey") == "sk-test-key" and
          saved.get("assistantEnabled") is True and
          saved.get("assistantReasoningEffort") == "medium" and
          saved.get("assistantMaxTokens") == 8192,
          "assistant appliqué (URL, modèle, clé, enabled, réflexion, plafond)")
    check("sk-test-key" not in result.stdout and "sk-test-key" not in result.stderr,
          "clé API jamais affichée dans la sortie")
    servers = saved.get("mcpServers") or []
    check(len(servers) == 1 and servers[0]["name"] == "demo" and servers[0]["icon"] == "🔬" and
          servers[0]["command"] == sys.executable and servers[0]["enabled"] is True,
          "serveurs MCP appliqués")

    # Les champs omis restent inchangés.
    partial = temp / "partial.json"
    partial.write_text(json.dumps({"assistant": {"model": "modele-2"}}))
    result = run("--apply-config", partial, settings,
                 {"PAUL_TEST_CONFIG_KEY": "sk-test-key"})
    saved2 = json.loads(settings.read_text())
    check(result.returncode == 0 and saved2.get("assistantModel") == "modele-2" and
          saved2.get("assistantUrl") == saved.get("assistantUrl") and
          saved2.get("assistantApiKey") == "sk-test-key" and
          saved2.get("mcpServers") == saved.get("mcpServers"),
          "champs omis conservés (assistant partiel)")

    # Clé lue depuis un fichier relatif au fichier de configuration.
    key_config = temp / "keyfile.json"
    key_config.write_text(json.dumps({"assistant": {"apiKeyFile": "api.key"}}))
    result = run("--apply-config", key_config, settings)
    saved3 = json.loads(settings.read_text())
    check(result.returncode == 0 and saved3.get("assistantApiKey") == "sk-key-from-file",
          "apiKeyFile relatif au fichier de configuration")

    # Chaîne vide explicite : efface la clé.
    clear_config = temp / "clear.json"
    clear_config.write_text(json.dumps({"assistant": {"apiKey": ""}}))
    result = run("--apply-config", clear_config, settings)
    saved4 = json.loads(settings.read_text())
    check(result.returncode == 0 and not saved4.get("assistantApiKey"),
          "apiKey vide efface la clé")

    # Erreurs : réglages intacts.
    before = settings.read_text()
    invalid_configs = {
        "url": {"assistant": {"url": "ftp://exemple.invalide"}},
        "maxTokens": {"assistant": {"maxTokens": 999999}},
        "mcp_duplicate": {"mcpServers": [
            {"name": "x", "command": "/bin/true"}, {"name": "x", "command": "/bin/true"}]},
        "version": {"version": 2},
        "missing_env": {"assistant": {"apiKey": "${PAUL_VAR_ABSENTE}"}},
        "missing_keyfile": {"assistant": {"apiKeyFile": "absent.key"}},
        "both_keys": {"assistant": {"apiKey": "x", "apiKeyFile": "api.key"}},
    }
    for name, payload in invalid_configs.items():
        bad = temp / f"bad-{name}.json"
        bad.write_text(json.dumps(payload))
        result = run("--apply-config", bad, settings)
        check(result.returncode != 0 and settings.read_text() == before,
              f"configuration invalide refusée sans écrire ({name})")

    # Mise à jour répétée sans changement : succès.
    result = run("--apply-config", clear_config, settings)
    check(result.returncode == 0, "application répétée idempotente")

print(f"OK CONFIG : {len(checks)} contrôles")
if failures:
    print("ÉCHECS : " + " ; ".join(failures))
    sys.exit(1)
