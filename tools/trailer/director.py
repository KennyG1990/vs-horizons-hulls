"""Talks to the installed Director program the way its own notes say: dir.py TOOL '{json}' [TOOL '{json}' ...]"""
import json, os, subprocess, sys, threading, queue
EXE = os.path.expandvars(r"%LOCALAPPDATA%\Programs\Director\director-cli.exe")
class Director:
    def __init__(s):
        s.p = subprocess.Popen([EXE, "mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, creationflags=0x08000000); s.q = queue.Queue(); s.n = 0
        threading.Thread(target=lambda: [s.q.put(l) for l in s.p.stdout] and None, daemon=True).start()
        s.ask("initialize", {"protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": {"name": "claude-code", "version": "1"}}); s.send({"jsonrpc": "2.0", "method": "notifications/initialized"})
    def send(s, m): s.p.stdin.write((json.dumps(m) + "\n").encode()); s.p.stdin.flush()
    def ask(s, method, params, sec=900):
        s.n += 1; s.send({"jsonrpc": "2.0", "id": s.n, "method": method, "params": params})
        while True:
            m = json.loads(s.q.get(timeout=sec))
            if m.get("id") == s.n: return m
    def call(s, tool, **a):
        m = s.ask("tools/call", {"name": tool, "arguments": a})
        if "error" in m: return "ERROR " + json.dumps(m["error"])
        return "\n".join(c.get("text", f"<{c.get('type')}>") for c in m["result"]["content"])
    def close(s): s.p.stdin.close(); s.p.terminate()
if __name__ == "__main__":
    d = Director(); a = sys.argv[1:]; most = int(os.environ.get("MOST", 3000))
    for i in range(0, len(a), 2): print("==", a[i]); print(d.call(a[i], **json.loads(a[i + 1]))[:most])
    d.close()
