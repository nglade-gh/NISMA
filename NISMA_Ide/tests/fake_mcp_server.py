#!/usr/bin/env python3
"""Faux serveur MCP stdio pour les tests de PAUL (initialize, tools/list, tools/call)."""
import json
import os
import sys

pid_file = None
args = sys.argv[1:]
if "--pid-file" in args:
    pid_file = args[args.index("--pid-file") + 1]
if pid_file:
    try:
        with open(pid_file, "w") as handle:
            handle.write(str(os.getpid()))
    except OSError:
        pass

TOOLS = [
    {"name": "echo", "description": "Répète un texte",
     "inputSchema": {"type": "object", "properties": {"text": {"type": "string"}},
                     "required": ["text"]}},
    {"name": "fail", "description": "Renvoie une erreur d'outil",
     "inputSchema": {"type": "object", "properties": {}}},
]


def send(payload):
    sys.stdout.write(json.dumps(payload, ensure_ascii=False) + "\n")
    sys.stdout.flush()


for line in sys.stdin:
    line = line.strip()
    if not line:
        continue
    try:
        message = json.loads(line)
    except json.JSONDecodeError:
        continue
    method = message.get("method")
    request_id = message.get("id")
    if method == "initialize":
        send({"jsonrpc": "2.0", "id": request_id, "result": {
            "protocolVersion": "2025-11-25",
            "capabilities": {"tools": {}},
            "serverInfo": {"name": "fake-mcp", "version": "1.0"},
        }})
    elif method == "notifications/initialized":
        continue
    elif method == "ping":
        send({"jsonrpc": "2.0", "id": request_id, "result": {}})
    elif method == "tools/list":
        send({"jsonrpc": "2.0", "id": request_id, "result": {"tools": TOOLS}})
    elif method == "tools/call":
        params = message.get("params") or {}
        name = params.get("name")
        arguments = params.get("arguments") or {}
        if name == "echo":
            send({"jsonrpc": "2.0", "id": request_id, "result": {
                "content": [{"type": "text", "text": "echo: " + str(arguments.get("text", ""))}],
                "isError": False,
            }})
        elif name == "fail":
            send({"jsonrpc": "2.0", "id": request_id, "result": {
                "content": [{"type": "text", "text": "boom"}], "isError": True}})
        else:
            send({"jsonrpc": "2.0", "id": request_id,
                  "error": {"code": -32602, "message": "outil inconnu : " + str(name)}})
    elif request_id is not None:
        send({"jsonrpc": "2.0", "id": request_id,
              "error": {"code": -32601, "message": "méthode inconnue : " + str(method)}})
