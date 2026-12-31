#!/usr/bin/env python3
"""Vérifie le terminal local de PAUL : exécution PTY ponctuelle et WebSocket interactif.

Usage : python3 NISMA_Ide/tests/verify_terminal.py [chemin/nisma-ide.dll]
"""
import base64
import json
import os
import pathlib
import shutil
import socket
import struct
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]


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


def recv_exact(sock, count):
    data = b""
    while len(data) < count:
        chunk = sock.recv(count - len(data))
        if not chunk:
            raise EOFError("socket fermée")
        data += chunk
    return data


def ws_connect(host, port, path):
    sock = socket.create_connection((host, port), timeout=10)
    key = base64.b64encode(os.urandom(16)).decode()
    request = (
        f"GET {path} HTTP/1.1\r\nHost: {host}:{port}\r\nUpgrade: websocket\r\n"
        f"Connection: Upgrade\r\nSec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n\r\n"
    ).encode()
    sock.sendall(request)
    response = b""
    while b"\r\n\r\n" not in response:
        response += sock.recv(4096)
    if b" 101 " not in response.split(b"\r\n", 1)[0]:
        raise RuntimeError("handshake WebSocket refusé : " + response[:200].decode("latin1", "replace"))
    return sock


def ws_send_text(sock, text):
    payload = text.encode("utf-8")
    mask = os.urandom(4)
    header = bytearray([0x81])
    if len(payload) < 126:
        header.append(0x80 | len(payload))
    elif len(payload) < 65536:
        header.append(0x80 | 126)
        header += struct.pack("!H", len(payload))
    else:
        header.append(0x80 | 127)
        header += struct.pack("!Q", len(payload))
    header += mask
    masked = bytes(byte ^ mask[i % 4] for i, byte in enumerate(payload))
    sock.sendall(bytes(header) + masked)


def ws_read_frame(sock):
    first = recv_exact(sock, 2)
    opcode = first[0] & 0x0F
    masked = bool(first[1] & 0x80)
    length = first[1] & 0x7F
    if length == 126:
        length = struct.unpack("!H", recv_exact(sock, 2))[0]
    elif length == 127:
        length = struct.unpack("!Q", recv_exact(sock, 8))[0]
    mask = recv_exact(sock, 4) if masked else None
    payload = recv_exact(sock, length) if length else b""
    if mask:
        payload = bytes(byte ^ mask[i % 4] for i, byte in enumerate(payload))
    return opcode, payload


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else (
        ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll")
    if not dll.exists():
        raise SystemExit(f"dll introuvable : {dll}")
    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-terminal-"))
    sock = socket.socket()
    sock.bind(("127.0.0.1", 0))
    port = sock.getsockname()[1]
    sock.close()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(temp / "settings.json")
    for key in ("NISMA_ASSISTANT_URL", "NISMA_ASSISTANT_MODEL", "NISMA_ASSISTANT_API_KEY",
                "NISMA_ASSISTANT_ENABLED"):
        env.pop(key, None)
    log = tempfile.NamedTemporaryFile(prefix="nisma-terminal-", suffix=".log", delete=False)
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
                       headers={"Content-Type": "application/json","Origin":base})

    def terminal_json(path, payload):
        status, body = post_json(path, payload)
        return status, json.loads(body)

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                if request("/api/health")[0] == 200:
                    break
            except Exception:
                time.sleep(0.2)
        else:
            raise SystemExit("PAUL n'a pas démarré : " + open(log.name).read()[-2000:])

        status, body = request("/api/session-config")
        config = json.loads(body)
        check(status == 200 and config.get("terminal") is True,
              "session-config annonce le terminal local")

        home = temp / "models"
        folder = home / "Projects" / "Demo"
        folder.mkdir(parents=True)
        (folder / "Demo.paul").write_text("<project/>")
        post_json("/api/settings",{"home":str(home)})
        project="Projects/Demo"
        status, result = terminal_json("/api/terminal/run", {"command":"pwd","path":project})
        check(status == 403,"pas de shell par défaut")
        status, result = terminal_json("/api/workspace",{"project":project,"options":{"terminal":"expert","systemShell":True}})
        check(status==200 and result["options"]["systemShell"], "activation explicite")
        status, result = terminal_json("/api/terminal/run", {"command": "pwd","path":project})
        check(status == 200 and result.get("ok") is True and result.get("exitCode") == 0 and
              os.path.realpath(result.get("output", "").strip()) == os.path.realpath(folder),
              f"commande exécutée dans le dossier PAUL courant ({result})")
        status, result = terminal_json("/api/terminal/run", {
            "path":project, "command": "python3 -c \"print('bonjour-terminal')\""})
        check(status == 200 and result.get("ok") is True and "bonjour-terminal" in result.get("output", ""),
              f"sortie Python via PTY ({result})")
        projects_dir = pathlib.Path(home) / "Projects"
        project_path = None
        if projects_dir.is_dir():
            for child in sorted(projects_dir.iterdir()):
                if child.is_dir() and any(child.glob("*.paul")):
                    project_path = "Projects/" + child.name
                    break
        if project_path:
            status, result = terminal_json("/api/terminal/run", {
                "path": project_path, "command": "pwd"})
            expected = pathlib.Path(home) / project_path
            check(status == 200 and result.get("ok") is True and
                  os.path.realpath(result.get("output", "").strip()) == os.path.realpath(str(expected)),
                  f"chemin d'un projet PAUL du home respecté ({project_path}, {result})")

        status, result = terminal_json("/api/terminal/run", {"path":project,"command": "exit 3"})
        check(status == 200 and result.get("ok") is True and result.get("exitCode") == 3,
              f"code de sortie conservé ({result})")
        status, result = terminal_json("/api/terminal/run", {"command": ""})
        check(status == 400 and result.get("ok") is False, "commande vide refusée")

        ws = ws_connect("127.0.0.1", port, "/api/terminal/ws?path=Projects/Demo&cols=100&rows=30")
        ws.settimeout(0.5)
        send = json.dumps({"type": "input", "data": "echo WS_TERM_OK\n"})
        ws_send_text(ws, json.dumps({"type": "input", "data": "echo WS_TERM_OK\n"}))
        collected = b""
        finish = time.time() + 12
        found = False
        while time.time() < finish:
            try:
                opcode, payload = ws_read_frame(ws)
            except socket.timeout:
                continue
            if opcode == 8:
                break
            if opcode in (1, 2):
                collected += payload
                if b"WS_TERM_OK" in collected:
                    found = True
                    break
        check(found, "terminal WebSocket interactif : entrée et sortie PTY")
        ws_send_text(ws, json.dumps({"type": "resize", "cols": 120, "rows": 35}))
        time.sleep(0.2)
        try:
            ws.close()
        except Exception:
            pass

        print(f"OK terminal : {checks} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
        log.close()


if __name__ == "__main__":
    main()
