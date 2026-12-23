# Wertet capture.jsonl aus: zeigt pro Schreibbefehl nur die geaenderten Bytes.
import json, sys, os
HERE = os.path.dirname(os.path.abspath(__file__))
start = float(sys.argv[1]) if len(sys.argv) > 1 else 0.0
state = {}       # (cmd&0x7f, profile) -> bytes
live_run = None  # zaehlt aufeinanderfolgende 0x08-Frames

def flush_live():
    global live_run
    if live_run:
        t0, t1, n, nz = live_run
        print(f"{t0:9.3f}-{t1:.3f} LIVE 0x08 x{n}, Frames mit Inhalt: {nz}")
    live_run = None

for line in open(os.path.join(HERE, "capture.jsonl"), encoding="utf-8"):
    m = json.loads(line)
    if m["op"] not in ("SET", "GET") or m["t"] < start:
        continue
    d = bytes.fromhex(m["data"])
    if len(d) != 520:
        print(f"{m['t']:9.3f} {m['op']} len={len(d)} {d.rstrip(b'\\0').hex(' ')}"); continue
    cmd, sub, prof = d[1], d[2], d[3]
    ln = d[6] | d[7] << 8
    body = d[8:8 + ln]
    if cmd == 0x08:
        nz = any(body)
        if live_run: live_run = (live_run[0], m["t"], live_run[2] + 1, live_run[3] + nz)
        else: live_run = (m["t"], m["t"], 1, int(nz))
        if nz and "frames" in sys.argv: print(f"{m['t']:9.3f} LIVE {body.hex(' ')}")
        continue
    flush_live()
    if m["op"] == "SET" and cmd & 0x80:
        continue  # Lese-Anforderung, Antwort kommt im GET
    key = (cmd & 0x7F, prof)
    if m["op"] == "GET":
        body = d[8:8 + ln]
        if key not in state:
            state[key] = body
            print(f"{m['t']:9.3f} READ  cmd={cmd:02x} sub={sub:02x} p{prof} len={ln} (Basis gemerkt)")
        elif state[key] != body:
            print(f"{m['t']:9.3f} READ  cmd={cmd:02x} p{prof} weicht ab -> neu gemerkt")
            state[key] = body
        continue
    old = state.get(key)
    if old is None:
        print(f"{m['t']:9.3f} WRITE cmd={cmd:02x} sub={sub:02x} p{prof} len={ln} (neu) {body.rstrip(b'\\0').hex(' ')}")
    else:
        diffs = [(i, old[i], body[i]) for i in range(min(len(old), len(body))) if old[i] != body[i]]
        txt = ", ".join(f"[{i}] {a:02x}->{b:02x}" for i, a, b in diffs) or "keine Aenderung"
        print(f"{m['t']:9.3f} WRITE cmd={cmd:02x} sub={sub:02x} p{prof} len={ln}: {txt}")
    state[key] = body
flush_live()
