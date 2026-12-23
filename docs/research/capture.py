# Haengt Frida an DeviceDriver.exe und schreibt alle HID-Feature-Reports mit.
# capture.log   : lesbare Zeilen (Header + Nutzdaten ohne Null-Schwanz)
# capture.jsonl : Rohdaten fuer die genaue Auswertung
import frida, json, sys, time, os, threading

HERE = os.path.dirname(os.path.abspath(__file__))
log = open(os.path.join(HERE, "capture.log"), "a", encoding="utf-8", buffering=1)
raw = open(os.path.join(HERE, "capture.jsonl"), "a", encoding="utf-8", buffering=1)
t0 = time.time()

def fmt(m):
    d = bytes.fromhex(m.get("data", ""))
    if m["op"] == "OPEN":
        return f"OPEN h={m['h']} {m['path']}"
    if m["op"] == "READY":
        return "READY"
    if len(d) == 520 and d[0] == 9:
        cmd, sub, prof, cnt, idx = d[1], d[2], d[3], d[4], d[5]
        ln = d[6] | (d[7] << 8)
        body = d[8:8 + max(ln, 0)] if m["op"] == "SET" or True else b""
        body = body.rstrip(b"\0")
        return (f"{m['op']} r9 cmd={cmd:02x} sub={sub:02x} prof={prof} pk={cnt}/{idx} len={ln} ok={m['ok']} "
                f"h={m['h']} | {body.hex(' ')}")
    tail = d.rstrip(b"\0")
    return f"{m['op']} len={m['len']} ok={m.get('ok')} h={m['h']} | {tail.hex(' ')}"

def on_message(msg, data):
    if msg["type"] != "send":
        log.write(f"{time.time()-t0:9.3f} !! {msg}\n"); return
    m = msg["payload"]; m["t"] = round(time.time() - t0, 3)
    raw.write(json.dumps(m) + "\n")
    log.write(f"{m['t']:9.3f} {fmt(m)}\n")

dev = frida.get_local_device()
import subprocess, csv, io
RK_DIR = r"C:\Program Files (x86)\RK Keyboard Software"
if "spawn" in sys.argv:
    # RK-Software selbst starten (mit normalen Rechten, damit Frida sich anhaengen darf)
    pid = dev.spawn([os.path.join(RK_DIR, "DeviceDriver.exe")], cwd=RK_DIR)
else:
    out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq DeviceDriver.exe", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True).stdout
    pids = [int(r[1]) for r in csv.reader(io.StringIO(out)) if len(r) > 1 and r[0].lower() == "devicedriver.exe"]
    if not pids:
        sys.exit("DeviceDriver.exe laeuft nicht")
    pid = pids[0]
session = dev.attach(pid)
script = session.create_script(open(os.path.join(HERE, "hidhook.js"), encoding="utf-8").read())
script.on("message", on_message)
script.load()
if "spawn" in sys.argv:
    dev.resume(pid)
log.write(f"--- angehaengt an PID {pid} ---\n")
print("attached", pid, flush=True)
stop = threading.Event()
session.on("detached", lambda *a: (log.write(f"--- getrennt {a} ---\n"), stop.set()))
stop.wait()
