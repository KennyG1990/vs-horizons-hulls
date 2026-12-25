"""A slow line between a player and a server on this PC. Everything sent through it arrives late, unevenly, and sometimes not at once.
Usage in code: Relay(listen, server, delay, wobble, stall_every). Times in seconds, one way."""
import ctypes, queue, random, socket, threading, time
ctypes.windll.winmm.timeBeginPeriod(1)
class Relay:
    def __init__(self, listen, server, delay=.05, wobble=.01, stall_every=0, loss=0, seed=1):
        self.to = ("127.0.0.1", server); self.delay, self.wobble, self.every, self.loss = delay, wobble, stall_every, loss; self.dice = random.Random(seed); self.bytes = [0, 0]; self.stalls = 0; self.open = True
        self.tcp = socket.create_server(("127.0.0.1", listen)); self.udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); self.udp.bind(("127.0.0.1", listen))
        threading.Thread(target=self.accept, daemon=True).start(); threading.Thread(target=self.datagrams, daemon=True).start()
    def late(self): return self.delay + self.wobble * self.dice.random()
    def pipe(self, a, b, way):
        """TCP keeps its order: what comes after a late piece waits for it. A lost piece is sent again after about a fifth of a second."""
        q = queue.Queue(); last = [0.0]; nxt = [time.perf_counter() + self.dice.expovariate(1 / self.every) if self.every else float("inf")]
        def read():
            while True:
                try: d = a.recv(65536)
                except OSError: d = b""
                now = time.perf_counter(); due = now + self.late()
                if now > nxt[0]: due += .2 + 2 * self.delay; nxt[0] = now + self.dice.expovariate(1 / self.every); self.stalls += 1
                last[0] = due = max(due, last[0]); q.put((due, d))
                if not d: return
        def write():
            while True:
                due, d = q.get(); time.sleep(max(0, due - time.perf_counter()))
                try:
                    if not d: b.shutdown(socket.SHUT_WR); return
                    b.sendall(d); self.bytes[way] += len(d)
                except OSError: return
        for f in (read, write): threading.Thread(target=f, daemon=True).start()
    def accept(self):
        while self.open:
            try: a, _ = self.tcp.accept(); b = socket.create_connection(self.to)
            except OSError: return
            for s in (a, b): s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            self.pipe(a, b, 0); self.pipe(b, a, 1)
    def datagrams(self):
        """UDP may overtake itself and may get lost."""
        far = {}
        def send(sock, d, to): threading.Timer(self.late(), lambda: self.quiet(sock, d, to)).start()
        def back(sock, who):
            while True:
                try: d = sock.recv(65536)
                except OSError: return
                if self.dice.random() >= self.loss: send(self.udp, d, who)
        while self.open:
            try: d, who = self.udp.recvfrom(65536)
            except ConnectionResetError: continue
            except OSError: return
            if who not in far:
                s = far[who] = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.bind(("127.0.0.1", 0)); s.connect(self.to); threading.Thread(target=back, args=(s, who), daemon=True).start()
            if self.dice.random() >= self.loss: send(far[who], d, None)
    def quiet(self, sock, d, to):
        try: sock.sendto(d, to) if to else sock.send(d)
        except OSError: pass
    def close(self): self.open = False; self.tcp.close(); self.udp.close()
