#!/usr/bin/env python3
"""Pont PTY minimal pour PAUL : lance un shell (ou une commande) dans un vrai TTY.

Sortie brute du pseudo-terminal sur stdout. Entrée de contrôle en lignes JSON sur stdin :
  {"type":"input","data":"<base64>"}       octets à écrire dans le terminal
  {"type":"resize","cols":120,"rows":30}   redimensionnement
"""
import argparse
import base64
import fcntl
import json
import os
import pty
import select
import signal
import struct
import sys
import termios
import time


def set_winsize(fd, rows, cols):
    if rows <= 0:
        rows = 30
    if cols <= 0:
        cols = 120
    try:
        fcntl.ioctl(fd, termios.TIOCSWINSZ, struct.pack("HHHH", rows, cols, 0, 0))
    except OSError:
        pass


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--cols", type=int, default=120)
    parser.add_argument("--rows", type=int, default=30)
    parser.add_argument("--shell", default="")
    parser.add_argument("--command", default="")
    args = parser.parse_args()

    shell = args.shell or os.environ.get("SHELL") or "/bin/bash"
    cwd = os.path.abspath(args.cwd)
    env = os.environ.copy()
    env["TERM"] = "xterm-256color"
    env["COLORTERM"] = "truecolor"
    env["PAUL_PROJECT_DIR"] = cwd

    pid, master_fd = pty.fork()
    if pid == 0:
        try:
            os.chdir(cwd)
            if args.command:
                os.execvpe(shell, [shell, "-lc", args.command], env)
            else:
                os.execvpe(shell, [shell, "-i"], env)
        except BaseException as error:
            try:
                os.write(2, ("PAUL terminal : lancement impossible : %s\r\n" % error).encode("utf-8", "replace"))
            finally:
                os._exit(127)

    set_winsize(master_fd, args.rows, args.cols)
    stdin_fd = sys.stdin.fileno()
    stdout = sys.stdout.buffer
    is_command = bool(args.command)
    if not is_command:
        try:
            os.set_blocking(stdin_fd, False)
        except OSError:
            pass

    buffer = b""
    exit_code = 0
    try:
        while True:
            watched = [master_fd] if is_command else [master_fd, stdin_fd]
            try:
                readable, _, _ = select.select(watched, [], [], 0.1)
            except (InterruptedError, OSError):
                continue
            if master_fd in readable:
                try:
                    data = os.read(master_fd, 65536)
                except OSError:
                    data = b""
                if data:
                    stdout.write(data)
                    stdout.flush()
                else:
                    break
            if not is_command and stdin_fd in readable:
                try:
                    chunk = os.read(stdin_fd, 65536)
                except BlockingIOError:
                    chunk = None
                except OSError:
                    chunk = b""
                if chunk == b"":
                    break
                if chunk:
                    buffer += chunk
                    while b"\n" in buffer:
                        line, buffer = buffer.split(b"\n", 1)
                        if not line.strip():
                            continue
                        try:
                            message = json.loads(line.decode("utf-8"))
                        except Exception:
                            continue
                        kind = message.get("type")
                        if kind == "input":
                            try:
                                payload = base64.b64decode(message.get("data", ""))
                            except Exception:
                                payload = b""
                            if payload:
                                try:
                                    os.write(master_fd, payload)
                                except OSError:
                                    pass
                        elif kind == "resize":
                            try:
                                set_winsize(master_fd, int(message.get("rows", 30)),
                                            int(message.get("cols", 120)))
                            except Exception:
                                pass
        if is_command:
            try:
                _, status = os.waitpid(pid, 0)
                if os.WIFEXITED(status):
                    exit_code = os.WEXITSTATUS(status)
                elif os.WIFSIGNALED(status):
                    exit_code = 128 + os.WTERMSIG(status)
            except Exception:
                exit_code = 0
        else:
            try:
                done, status = os.waitpid(pid, os.WNOHANG)
                if done == 0:
                    os.kill(pid, signal.SIGHUP)
                    time.sleep(0.05)
                    try:
                        os.kill(pid, signal.SIGKILL)
                    except ProcessLookupError:
                        pass
            except Exception:
                pass
    finally:
        try:
            os.close(master_fd)
        except OSError:
            pass
    sys.exit(exit_code)


if __name__ == "__main__":
    main()
