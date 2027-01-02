#!/usr/bin/env python3
"""Vérifie le contexte projet et les réglages de l'assistant IA de PAUL.

Démarre un faux service compatible OpenAI (modèles avec métadonnées de réflexion, chat
completions) et l'atelier local avec PAUL_SETTINGS_FILE temporaire :

- /api/settings enregistre le niveau de réflexion (valeurs invalides refusées) ;
- /api/assistant/models détecte les modèles, leurs niveaux de réflexion (métadonnées,
  métadonnées provider, estimation par nom) ;
- /api/assistant/test accepte une clé valide, refuse une clé refusée, et bascule sur
  Chat Completions quand /models n'existe pas ;
- /api/assistant transmet les niveaux de réflexion, omet temperature, et joint le contexte
  complet du projet (manifeste + contenus, binaires listés sans contenu).

Usage : python3 NISMA_Ide/tests/verify_assistant.py <chemin/nisma-ide.dll>
"""
import json
import os
import pathlib
import shutil
import socket
import stat
import subprocess
import sys
import tempfile
import threading
import time
import urllib.error
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEFAULT_DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"
REQUESTS = []


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def find_dotnet():
    for candidate in (os.environ.get("DOTNET"), "/workspace/dotnet/dotnet", shutil.which("dotnet")):
        if candidate and pathlib.Path(candidate).is_file():
            return candidate
    sys.exit("ECHEC : dotnet introuvable")


class MockHandler(BaseHTTPRequestHandler):
    """Faux service compatible OpenAI, avec un préfixe /nomodels sans GET /models."""

    def log_message(self, fmt, *args):
        pass

    def _send(self, status, payload):
        body = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def _authorized(self):
        return self.headers.get("Authorization") == "Bearer test-key"

    def do_GET(self):
        if self.path.endswith("/models"):
            if self.path.startswith("/nomodels/"):
                self._send(404, {"error": "not found"})
                return
            if not self._authorized():
                self._send(401, {"error": "unauthorized"})
                return
            self._send(200, {"object": "list", "data": [
                {"id": "reasoner-x", "object": "model", "reasoning": {
                    "supported_efforts": ["high", "medium", "low"], "default_effort": "medium",
                    "default_enabled": True, "mandatory": False, "supports_max_tokens": False}},
                {"id": "plain-x", "object": "model", "supported_parameters": []},
                {"id": "gpt-5-test", "object": "model"},
                {"id": "provider-flag", "object": "model", "supported_parameters": ["reasoning"]},
            ]})
            return
        self._send(404, {"error": "not found"})

    def do_POST(self):
        length = int(self.headers.get("Content-Length", 0))
        raw = self.rfile.read(length)
        try:
            payload = json.loads(raw.decode("utf-8"))
        except Exception:
            payload = None
        REQUESTS.append({"path": self.path, "auth": self.headers.get("Authorization"), "json": payload})
        if self.path.endswith("/chat/completions"):
            if not self._authorized():
                self._send(401, {"error": "unauthorized"})
                return
            messages = (payload or {}).get("messages") or []
            # En mode test (/nomodels), un simple ping suffit ; sinon réponse de chat normale.
            if payload and payload.get("max_tokens") == 1:
                self._send(200, {"choices": [{"message": {"role": "assistant", "content": "pong"}}]})
                return
            has_tool_result = any(m.get("role") == "tool" for m in messages)
            last_user = ""
            for message in reversed(messages):
                if message.get("role") == "user":
                    last_user = message.get("content") or ""
                    break
            if "raisonnement vide" in last_user and (payload or {}).get("max_tokens", 0) < 8192:
                self._send(200, {"choices": [{"message": {
                    "role": "assistant", "content": None, "reasoning_content": "réflexion longue"},
                    "finish_reason": "length"}]})
                return
            if "outils refuses" in last_user and (payload or {}).get("tools"):
                self._send(400, {"error": {"message": "tools are not supported"}})
                return
            if not has_tool_result and "utilise l'outil" in last_user:
                self._send(200, {"choices": [{"message": {
                    "role": "assistant", "content": None,
                    "tool_calls": [{"id": "call_test", "type": "function",
                                    "function": {"name": "compile_script", "arguments": "{}"}}]}}]})
                return
            if "outils refuses" in last_user:
                reply = "sans outils"
            elif has_tool_result:
                reply = "outil terminé"
            else:
                reply = "réponse de test"
            self._send(200, {"choices": [{"message": {"role": "assistant", "content": reply}}]})
            return
        self._send(404, {"error": "not found"})


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DLL
    if not dll.is_file():
        sys.exit(f"ECHEC : binaire standalone introuvable : {dll}")
    REQUESTS.clear()
    mock_port = free_port()
    mock = ThreadingHTTPServer(("127.0.0.1", mock_port), MockHandler)
    thread = threading.Thread(target=mock.serve_forever, daemon=True)
    thread.start()
    mock_base = f"http://127.0.0.1:{mock_port}"

    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-assistant-"))
    settings_file = temp / "settings.json"
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(settings_file)
    for key in ("NISMA_ASSISTANT_URL", "NISMA_ASSISTANT_MODEL", "NISMA_ASSISTANT_API_KEY",
                "NISMA_ASSISTANT_ENABLED", "NISMA_ASSISTANT_REASONING_EFFORT",
                "NISMA_ALLOWED_RETURN_ORIGINS", "Nisma__AllowedReturnOrigins__0",
                "Nisma__AllowedReturnOrigins__1"):
        env.pop(key, None)
    log = tempfile.NamedTemporaryFile(prefix="nisma-assistant-", suffix=".log", delete=False)
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
                            stdout=log, stderr=subprocess.STDOUT)
    checks = 0

    def check(condition, message):
        nonlocal checks
        checks += 1
        if not condition:
            print("ECHEC :", message)
            raise SystemExit(1)

    def request(path, method="GET", data=None, headers=None):
        req = urllib.request.Request(base + path, data=data, method=method, headers=headers or {})
        try:
            with urllib.request.urlopen(req, timeout=20) as response:
                return response.status, response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.read()

    def post_json(path, payload):
        return request(path, method="POST", data=json.dumps(payload).encode(),
                       headers={"Content-Type": "application/json"})

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                if request("/api/health")[0] == 200:
                    break
            except Exception:
                time.sleep(0.2)

        status, body = request("/api/session-config")
        local_origins = set(json.loads(body).get("allowedReturnOrigins", []))
        check(status == 200 and
              {"http://localhost:8081", "http://127.0.0.1:8081"} <= local_origins,
              f"origines locales NetBioDyn par défaut ({sorted(local_origins)})")

        status, body = request("/api/settings")
        settings = json.loads(body)
        check(status == 200 and settings["standalone"] is True, "standalone=true")
        check(settings["assistant"].get("reasoningEffort") in (None, ""),
              "aucun niveau de réflexion au départ")

        secret = "test-key"
        status, body = post_json("/api/settings", {
            "assistantUrl": mock_base + "/v1",
            "assistantModel": "reasoner-x",
            "assistantApiKey": secret,
            "assistantReasoningEffort": "high",
        })
        payload = json.loads(body)
        check(status == 200 and payload.get("ok") is True, f"assistant enregistré ({status})")
        check(secret.encode() not in body, "la clé n'est jamais renvoyée")
        check(payload["assistant"]["reasoningEffort"] == "high",
              "niveau de réflexion enregistré")
        check(payload["assistant"].get("maxTokens") == 4096,
              f"plafond de tokens par défaut 4096 (reçu {payload['assistant'].get('maxTokens')})")
        status, body = post_json("/api/settings", {"assistantMaxTokens": 2048})
        check(status == 200 and json.loads(body)["assistant"].get("maxTokens") == 2048,
              "plafond de tokens personnalisé enregistré")
        status, body = post_json("/api/settings", {"assistantMaxTokens": 200000})
        check(status == 400 and "plafond" in json.loads(body).get("error", "").lower(),
              "plafond hors limite refusé")
        status, body = post_json("/api/settings", {"assistantMaxTokens": 4096})
        check(status == 200 and json.loads(body)["assistant"].get("maxTokens") == 4096,
              "plafond de tokens restauré")
        if os.name != "nt":
            check(stat.S_IMODE(settings_file.stat().st_mode) == 0o600, "réglages en 600")

        status, body = post_json("/api/settings", {"assistantReasoningEffort": "ultra"})
        check(status == 400 and "réflexion" in json.loads(body).get("error", ""),
              f"niveau de réflexion invalide refusé ({status})")

        def access(path, payload):
            return request("/api/" + path, method="POST", data=json.dumps(payload).encode(),
                           headers={"Origin": base, "Content-Type": "application/json"})

        fixture = temp / "models"
        fixture.mkdir()
        (fixture / "A.ni").write_text("# model")
        (fixture / "link").symlink_to(temp, target_is_directory=True)
        status, body = access("settings", {"home": str(fixture)})
        check(status == 200 and not json.loads(body)["assistant"]["write"], "lecture seule au démarrage")
        for path in ["..", "link", str(temp), ".hidden"]:
            status, body = access("assistant/action", {"name":"list_home","path":path,"confirmed":True})
            check(status == 403, "accès extérieur refusé")
        project = "Demo"
        (fixture / project).mkdir()
        (fixture / project / "A.ni").write_text("# model")
        op = {"name":"read_home","project":project,"path":"Demo/A.ni"}
        status, body = access("assistant/action", op)
        check(json.loads(body).get("confirm"), "accord pour un accès au Home")
        status, body = access("assistant/action", dict(op,confirmed=True))
        check(json.loads(body)["result"]["text"] == "# model", "lecture relative")
        status, body = access("assistant/action", dict(op,path="A.ni",confirmed=True))
        check(status == 403, "autre dossier non coché")
        def options(**kw):
            return access("workspace", {"project":project,"options":kw})
        status, body = options(confirmation="none")
        check(status == 200, "autorisation sans confirmation")
        status, body = access("assistant/action", {"name":"edit_file","project":project,"path":"A.ni","confirmed":True})
        check(status == 403, "lecture seule prioritaire")
        status, body = options(write=True,confirmation="all")
        check(status == 200, "lecture et écriture activées")
        status, body = access("assistant/action", {"name":"list_files","project":project})
        check(json.loads(body).get("confirm"), "confirmation de chaque exécution")
        status, body = options(write=False,confirmation="critical")
        check(status == 200, "retour aux réglages initiaux")

        # Détection des modèles et niveaux de réflexion.
        status, body = post_json("/api/assistant/models", {"url": mock_base + "/v1", "apiKey": "", "model": ""})
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True, f"modèles détectés ({status})")
        models = {item["id"]: item["reasoning"] for item in data.get("models", [])}
        check(set(models) == {"reasoner-x", "plain-x", "gpt-5-test", "provider-flag"},
              f"liste des modèles ({list(models)})")
        check(models["reasoner-x"]["source"] == "metadata" and
              models["reasoner-x"]["supportedEfforts"] == ["high", "medium", "low"] and
              models["reasoner-x"]["defaultEffort"] == "medium",
              "métadonnées OpenRouter reprises")
        check(models["gpt-5-test"]["source"] == "heuristic" and
              "xhigh" in models["gpt-5-test"]["supportedEfforts"],
              "estimation par nom pour un modèle OpenAI")
        check(models["provider-flag"]["source"] == "provider",
              "supported_parameters reconnu")
        check(models["plain-x"]["source"] == "none", "modèle sans réflexion")

        # Test de connexion : clé valide, puis clé refusée.
        status, body = post_json("/api/assistant/test", {
            "url": mock_base + "/v1", "apiKey": "", "model": "reasoner-x"})
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and data.get("modelPresent") is True,
              f"test de connexion OK ({data.get('error')})")
        status, body = post_json("/api/assistant/test", {
            "url": mock_base + "/v1", "apiKey": "bad-key", "model": "reasoner-x"})
        data = json.loads(body)
        check(status == 200 and data.get("ok") is False and "401" in (data.get("error") or ""),
              f"clé refusée signalée ({data.get('error')})")
        check(b"bad-key" not in body, "la mauvaise clé n'est pas répercutée")

        # Repli sur Chat Completions quand /models répond 404.
        status, body = post_json("/api/assistant/test", {
            "url": mock_base + "/nomodels/v1", "apiKey": "test-key", "model": "modele-local"})
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and "Chat Completions" in (data.get("message") or ""),
              f"repli Chat Completions pour le test ({data.get('error') or data.get('message')})")

        # Envoi d'un message avec le projet complet joint.
        REQUESTS.clear()
        project_files = [
            {"name": "ProjetTest.paul", "kind": "project",
             "content": "<project id=\"ProjetTest\" title=\"Projet Test\"><files/></project>"},
            {"name": "test.ni", "kind": "script", "content": "# model\nAgent -> Agent"},
            {"name": "notes.md", "kind": "doc", "content": "Documentation du projet\n" + ("ligne\n" * 30)},
            {"name": "photo.png", "kind": "image", "content": None},
        ]
        status, body = post_json("/api/assistant", {
            "messages": [{"role": "user", "content": "Analyse le projet courant."}],
            "script": "// éditeur courant",
            "selection": "",
            "compileError": "",
            "projectId": "ProjetTest",
            "projectTitle": "Projet Test",
            "projectDescription": "Description du projet test",
            "projectFiles": project_files,
        })
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and data.get("reply") == "réponse de test",
              f"réponse de l'assistant ({status})")
        check(data.get("reasoningEffort") == "high", "niveau de réflexion renvoyé")
        captured = [r for r in REQUESTS if r["path"].endswith("/chat/completions")]
        check(len(captured) == 1, "un seul appel Chat Completions")
        upstream = captured[0]["json"]
        check(upstream.get("reasoning_effort") == "high", "reasoning_effort transmis")
        check("temperature" not in upstream, "temperature omise avec la réflexion")
        check(upstream.get("model") == "reasoner-x" and upstream.get("max_tokens") == 4096,
              "modèle et max_tokens transmis")
        tool_names = {tool["function"]["name"] for tool in upstream.get("tools", [])}
        check({"compile_script", "list_files", "read_file", "open_file", "list_home", "read_home","list_docs","search_docs","read_doc"} <= tool_names,
              "outils de consultation déclarés")
        check(not tool_names.intersection({"edit_file", "create_file", "terminal_run", "edit_editor",
                                           "delete_file", "create_folder"}), "lecture seule par défaut")
        system_texts = [m["content"] for m in upstream["messages"] if m["role"] == "system"]
        context = "\n".join(system_texts)
        check("list_docs" in context and "NetBioDyn" in context,
              "prompt système annonce la documentation NISMA et NetBioDyn")
        check("Projet courant : Projet Test [ProjetTest]" in context, "en-tête du projet joint")
        check("// éditeur courant" in context, "script actif joint")
        for marker in ("notes.md","photo.png","Documentation du projet","<project id="):
            check(marker not in context, "aucun document non coché")

        # Boucle d'appels d'outils : le modèle demande compile_script, le client renvoie le résultat.
        status, body = post_json("/api/assistant", {
            "messages": [{"role": "user", "content": "utilise l'outil pour compiler"}],
            "projectId": "ProjetTest", "projectTitle": "Projet Test", "projectFiles": [],
        })
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and len(data.get("toolCalls", [])) == 1,
              f"appel d'outil renvoyé ({data})")
        call = data["toolCalls"][0]
        check(call["id"] == "call_test" and call["name"] == "compile_script" and call["arguments"] == "{}",
              "appel d'outil normalisé")
        REQUESTS.clear()
        status, body = post_json("/api/assistant", {
            "messages": [
                {"role": "user", "content": "utilise l'outil pour compiler"},
                {"role": "assistant", "content": "", "toolCalls": [call]},
                {"role": "tool", "toolCallId": "call_test", "name": "compile_script", "content": "{\"ok\":true}"},
            ],
            "projectId": "ProjetTest", "projectTitle": "Projet Test", "projectFiles": [],
        })
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and data.get("reply") == "outil terminé",
              f"réponse après outil ({status}, {data})")
        captured = [r for r in REQUESTS if r["path"].endswith("/chat/completions")]
        upstream = captured[-1]["json"]
        assistant_calls = [m for m in upstream["messages"] if m.get("role") == "assistant" and m.get("tool_calls")]
        check(len(assistant_calls) == 1 and
              assistant_calls[0]["tool_calls"][0]["function"]["name"] == "compile_script" and
              assistant_calls[0]["tool_calls"][0]["function"]["arguments"] == "{}",
              "tool_calls transmis au fournisseur")
        tool_messages = [m for m in upstream["messages"] if m.get("role") == "tool"]
        check(len(tool_messages) == 1 and tool_messages[0]["tool_call_id"] == "call_test" and
              tool_messages[0]["content"] == "{\"ok\":true}",
              "résultat d'outil transmis au fournisseur")

        # Réponse vide à cause du raisonnement (finish_reason=length) : nouvel essai avec un
        # plafond de tokens plus élevé, en conservant les outils.
        REQUESTS.clear()
        status, body = post_json("/api/assistant", {
            "messages": [{"role": "user", "content": "raisonnement vide"}],
            "projectId": "ProjetTest", "projectTitle": "Projet Test", "projectFiles": [],
        })
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and data.get("reply") == "réponse de test",
              f"réessai après réponse vide de raisonnement ({data})")
        captured = [r for r in REQUESTS if r["path"].endswith("/chat/completions")]
        check(len(captured) == 2 and captured[0]["json"].get("max_tokens") == 4096 and
              captured[1]["json"].get("max_tokens") == 8192 and "tools" in captured[1]["json"],
              "deuxième essai à 8192 tokens avec outils")
        check(data.get("toolsAvailable") is True, "outils toujours disponibles")

        # Le fournisseur refuse les outils (HTTP 400) : repli texte sans outils.
        REQUESTS.clear()
        status, body = post_json("/api/assistant", {
            "messages": [{"role": "user", "content": "outils refuses"}],
            "projectId": "ProjetTest", "projectTitle": "Projet Test", "projectFiles": [],
        })
        data = json.loads(body)
        check(status == 200 and data.get("ok") is True and data.get("reply") == "sans outils",
              f"repli sans outils ({data})")
        check(data.get("toolsAvailable") is False and data.get("warning"),
              "repli signalé")
        captured = [r for r in REQUESTS if r["path"].endswith("/chat/completions")]
        check(len(captured) == 2 and "tools" in captured[0]["json"] and "tools" not in captured[1]["json"],
              "deuxième essai sans outils")

        print(f"OK assistant IA : {checks} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except Exception:
            proc.kill()
        log.close()
        mock.shutdown()
        mock.server_close()
        shutil.rmtree(temp, ignore_errors=True)


if __name__ == "__main__":
    main()
