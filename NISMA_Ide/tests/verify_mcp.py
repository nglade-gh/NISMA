#!/usr/bin/env python3
"""Vérifie le client MCP stdio de PAUL : réglages, test, appel d'outil et exposition au modèle.

Usage : python3 NISMA_Ide/tests/verify_mcp.py [chemin/nisma-ide.dll]
"""
import json
import os
import pathlib
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.error
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = pathlib.Path(__file__).resolve().parents[2]
TESTS = pathlib.Path(__file__).resolve().parent
FAKE = TESTS / "fake_mcp_server.py"


def find_dotnet():
    env = os.environ.get("DOTNET_ROOT")
    candidates = [shutil.which("dotnet")]
    if env:
        candidates.append(os.path.join(env, "dotnet"))
    candidates.extend(["/workspace/dotnet/dotnet", "/usr/bin/dotnet", "/usr/local/bin/dotnet"])
    for candidate in candidates:
        if candidate and os.path.exists(candidate):
            return candidate
    raise SystemExit("dotnet introuvable")


class UpstreamHandler(BaseHTTPRequestHandler):
    captured = []

    def log_message(self, *args):
        pass

    def do_POST(self):
        length = int(self.headers.get("Content-Length", "0"))
        try:
            payload = json.loads(self.rfile.read(length).decode("utf-8"))
        except Exception:
            payload = {}
        UpstreamHandler.captured.append({"path": self.path, "json": payload})
        reply = "réponse de test"
        body = json.dumps({"choices": [{"message": {"role": "assistant", "content": reply},
                                        "finish_reason": "stop"}]}).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else (
        ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll")
    if not dll.exists():
        raise SystemExit(f"dll introuvable : {dll}")

    upstream = ThreadingHTTPServer(("127.0.0.1", 0), UpstreamHandler)
    upstream_port = upstream.server_address[1]
    threading.Thread(target=upstream.serve_forever, daemon=True).start()
    mock_url = f"http://127.0.0.1:{upstream_port}/v1"

    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-mcp-"))
    settings_file = temp / "settings.json"
    pid_file = temp / "fake.pid"
    sock = socket.socket()
    sock.bind(("127.0.0.1", 0))
    port = sock.getsockname()[1]
    sock.close()
    base = f"http://127.0.0.1:{port}"

    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(settings_file)
    for key in ("NISMA_ASSISTANT_URL", "NISMA_ASSISTANT_MODEL", "NISMA_ASSISTANT_API_KEY",
                "NISMA_ASSISTANT_ENABLED"):
        env.pop(key, None)
    log = tempfile.NamedTemporaryFile(prefix="nisma-mcp-", suffix=".log", delete=False)
    # Lancé depuis la racine NISMA, comme le recommande PAUL-ESPACES.md : les scripts
    # livrés (assistant_mcp.py, schéma Codex) doivent être résolus sans dépendre du cwd.
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT), env=env,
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
                       headers={"Content-Type": "application/json", "Origin": base})

    demo = {"name": "demo", "icon": "🔬", "command": sys.executable,
            "arguments": [str(FAKE), "--pid-file", str(pid_file)], "enabled": True}

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                status, _ = request("/api/health")
                if status == 200:
                    break
            except Exception:
                time.sleep(0.2)
        else:
            raise SystemExit("PAUL n'a pas démarré : " + open(log.name).read()[-2000:])

        status, body = request("/api/mcp/presets")
        catalog = json.loads(body)
        presets = {preset["id"]: preset for preset in (catalog.get("presets") or [])}
        check(status == 200 and catalog.get("ok") is True and
              all(key in presets for key in ("fetch", "arxiv", "pubmed", "ddg", "semantic-scholar", "brave-search")),
              f"catalogue de serveurs MCP prêts à l'emploi ({sorted(presets)})")
        check(presets.get("arxiv", {}).get("arguments") == ["arxiv-mcp-server"] and
              presets.get("pubmed", {}).get("arguments") == ["pubmed-access-mcp"] and
              presets.get("arxiv", {}).get("icon") == "📄" and
              "--brave-api-key-file" in (presets.get("brave-search", {}).get("arguments") or []),
              "modèles arXiv, PubMed et Brave correctement préremplis")
        python_preset = presets.get("python") or {}
        python_args = python_preset.get("arguments") or []
        check(len(python_args) >= 3 and pathlib.Path(python_args[2]).is_file(),
              f"script assistant_mcp.py résolu depuis la racine NISMA ({python_args})")

        status, body = request("/api/settings")
        settings = json.loads(body)
        check(status == 200 and settings["assistant"].get("mcpServers") == [],
              "aucun serveur MCP par défaut")

        status, body = post_json("/api/settings", {
            "assistantUrl": mock_url,
            "assistantModel": "mcp-model",
            "mcpServers": [demo],
        })
        payload = json.loads(body)
        check(status == 200 and payload.get("ok") is True, f"serveur MCP enregistré ({status})")
        saved = payload["assistant"].get("mcpServers") or []
        check(len(saved) == 1 and saved[0]["name"] == "demo" and saved[0].get("icon") == "🔬" and
              saved[0]["command"] == sys.executable and saved[0]["enabled"] is True and
              "--pid-file" in (saved[0].get("arguments") or []),
              f"serveur MCP exposé dans les réglages avec son icône ({saved})")
        status, body = request("/api/mcp/presets")
        custom_preset = {p["id"]: p for p in (json.loads(body).get("presets") or [])}.get("saved:demo")
        check(status == 200 and custom_preset is not None and
              custom_preset.get("name") == "demo" and custom_preset.get("icon") == "🔬" and
              custom_preset.get("command") == sys.executable,
              f"serveur MCP personnalisé ajouté aux préréglages ({custom_preset})")
        status, body = post_json("/api/mcp/connect", {})
        check(status == 403, "branchement sans confirmation refusé")
        status, body = request("/api/mcp/connect", method="POST", data=b"{}",
            headers={"Origin":base, "X-Paul-Connect":"confirmed", "Content-Type":"application/json"})
        connected = json.loads(body)
        check(status == 200 and connected.get("ok") is True and connected.get("tools", 0) >= 2 and
              any(server.get("name") == "demo" and server.get("tools", 0) >= 2
                  for server in (connected.get("servers") or [])),
              f"bouton Brancher tous les MCP ({connected})")

        status, body = post_json("/api/settings", {
            "mcpServers": [{"name": "a__b", "command": sys.executable, "arguments": []}]})
        check(status == 400 and "nom" in json.loads(body).get("error", "").lower(),
              f"nom de serveur MCP invalide refusé ({status})")
        status, body = post_json("/api/settings", {
            "mcpServers": [{"name": "demo", "command": sys.executable, "arguments": []},
                           {"name": "demo", "command": sys.executable, "arguments": []}]})
        check(status == 400 and "double" in json.loads(body).get("error", "").lower(),
              f"nom de serveur MCP en double refusé ({status})")
        status, body = post_json("/api/settings", {
            "mcpServers": [{"name": "demo", "icon": "123456789", "command": sys.executable,
                            "arguments": []}]})
        check(status == 400 and "icône" in json.loads(body).get("error", "").lower(),
              f"icône trop longue refusée ({status})")

        status, body = post_json("/api/mcp/test", {
            "name": "essaidemo", "command": sys.executable,
            "arguments": [str(FAKE)], "enabled": True})
        result = json.loads(body)
        names = [tool["name"] for tool in (result.get("tools") or [])]
        check(status == 200 and result.get("ok") is True and
              result.get("protocolVersion") == "2025-11-25" and
              result.get("serverName") == "fake-mcp" and "echo" in names and "fail" in names,
              f"test d'un serveur MCP stdio ({result})")
        status, body = post_json("/api/mcp/test", {
            "name": "casse", "command": "/nonexistent-mcp-server-paul", "arguments": []})
        check(status == 400 and json.loads(body).get("error"),
              f"commande MCP inexistante refusée ({status})")

        status, body = post_json("/api/mcp/call", {
            "name": "mcp__demo__echo", "arguments": json.dumps({"text": "bonjour"})})
        check(status == 403, "outil MCP personnalisé : confirmation requise")
        status, body = post_json("/api/mcp/call", {
            "name": "mcp__demo__echo", "arguments": json.dumps({"text": "bonjour"}),
            "confirmed": True})
        result = json.loads(body)
        check(status == 200 and result.get("ok") is True and result.get("content") == "echo: bonjour" and
              result.get("isError") is False, f"outil MCP personnalisé réautorisé ({result})")
        status, body = post_json("/api/mcp/call", {
            "name": "mcp__demo__fail", "arguments": "{}", "confirmed": True})
        result = json.loads(body)
        check(status == 200 and result.get("ok") is True and result.get("content") == "boom" and
              result.get("isError") is True, f"isError d'un outil personnalisé conservé ({result})")
        status, body = post_json("/api/mcp/call", {
            "name": "mcp__demo__inconnu", "arguments": "{}", "confirmed": True})
        check(status in (400, 403), f"outil MCP personnalisé inconnu refusé ({status})")

        UpstreamHandler.captured.clear()
        post_json("/api/assistant", {"messages": [{"role": "user", "content": "bonjour"}],
                                     "projectFiles": []})
        captured = [entry for entry in UpstreamHandler.captured
                    if entry["path"].endswith("/chat/completions")]
        custom_tools = (captured[-1]["json"].get("tools") or []) if captured else []
        custom_names = {tool.get("function", {}).get("name") for tool in custom_tools}
        check("mcp__demo__echo" in custom_names and "mcp__demo__fail" in custom_names,
              f"outils MCP personnalisés exposés au modèle ({sorted(custom_names)[:8]})")

        status, body = post_json("/api/settings", {"mcpServers":[presets["crossref"]]})
        check(status == 200, "préréglage Crossref")
        status, body = request("/api/mcp/connect", method="POST", data=b"{}",
            headers={"Origin":base, "X-Paul-Connect":"confirmed", "Content-Type":"application/json"})
        check(status == 200 and json.loads(body)["tools"] == 1, "outil bibliographique branché")
        call = {"name":"mcp__crossref__search", "arguments":json.dumps({"query":""})}
        status, body = post_json("/api/mcp/call", call)
        check(status == 403, "appel externe sans accord refusé")
        status, body = post_json("/api/mcp/call", dict(call, confirmed=True))
        check(status == 200 and json.loads(body)["isError"], "erreur de recherche transmise")

        UpstreamHandler.captured.clear()
        status, body = post_json("/api/assistant", {
            "messages": [{"role": "user", "content": "bonjour"}],
            "projectFiles": [],
        })
        data = json.loads(body)
        check(status == 200 and data.get("reply") == "réponse de test",
              f"assistant répond avec serveur MCP actif ({data})")
        captured = [entry for entry in UpstreamHandler.captured
                    if entry["path"].endswith("/chat/completions")]
        tools = (captured[-1]["json"].get("tools") or []) if captured else []
        by_name = {tool.get("function", {}).get("name"): tool for tool in tools}
        check("mcp__crossref__search" in by_name and "compile_script" in by_name,
              f"outils MCP exposés avec les outils PAUL ({sorted(by_name)[:8]})")
        schema = (by_name.get("mcp__crossref__search") or {}).get("function", {}).get("parameters", {})
        check(schema.get("properties", {}).get("query", {}).get("type") == "string",
              "inputSchema MCP recopié")

        status, body = post_json("/api/settings", {
            "mcpServers": [dict(demo, enabled=False)]})
        check(status == 200 and json.loads(body)["assistant"]["mcpServers"][0]["enabled"] is False,
              "serveur MCP désactivable")
        UpstreamHandler.captured.clear()
        post_json("/api/assistant", {"messages": [{"role": "user", "content": "bonjour"}],
                                     "projectFiles": []})
        captured = [entry for entry in UpstreamHandler.captured
                    if entry["path"].endswith("/chat/completions")]
        tools = (captured[-1]["json"].get("tools") or []) if captured else []
        names = [tool.get("function", {}).get("name") for tool in tools]
        check("mcp__crossref__search" not in names, "serveur MCP désactivé absent des outils")

        print(f"OK MCP : {checks} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
        upstream.shutdown()
        log.close()
        # Vérifie que le processus MCP n'est pas resté orphelin après l'arrêt de PAUL.
        try:
            if pid_file.exists():
                pid = int(pid_file.read_text().strip())
                deadline = time.time() + 3
                while time.time() < deadline:
                    try:
                        os.kill(pid, 0)
                    except ProcessLookupError:
                        break
                    time.sleep(0.1)
        except Exception:
            pass


if __name__ == "__main__":
    main()
