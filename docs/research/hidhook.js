// Frida-Hook: protokolliert alle HID-Feature-Reports, die DeviceDriver.exe sendet/liest.
// Veraendert nichts, liest nur Puffer mit.
// Beim Start ueber spawn ist hid.dll evtl. noch nicht geladen -> vorab laden.
const hid = Process.findModuleByName('hid.dll') || Module.load('hid.dll');

function hex(p, n) {
  if (p.isNull() || n <= 0) return '';
  return Array.from(new Uint8Array(p.readByteArray(n)), b => b.toString(16).padStart(2, '0')).join('');
}

Interceptor.attach(hid.getExportByName('HidD_SetFeature'), {
  onEnter(args) {
    this.h = args[0].toString();
    this.n = args[2].toInt32();
    this.d = hex(args[1], this.n);
  },
  onLeave(ret) {
    send({ op: 'SET', h: this.h, len: this.n, ok: ret.toInt32(), data: this.d });
  }
});

Interceptor.attach(hid.getExportByName('HidD_GetFeature'), {
  onEnter(args) { this.h = args[0].toString(); this.b = args[1]; this.n = args[2].toInt32(); },
  onLeave(ret) {
    send({ op: 'GET', h: this.h, len: this.n, ok: ret.toInt32(), data: hex(this.b, this.n) });
  }
});

// Neue Geraete-Handles den HID-Pfaden zuordnen
const cf = Process.getModuleByName('kernelbase.dll').getExportByName('CreateFileW');
Interceptor.attach(cf, {
  onEnter(args) {
    const p = args[0].isNull() ? '' : args[0].readUtf16String();
    this.p = (p && p.toLowerCase().indexOf('hid#') >= 0) ? p : null;
  },
  onLeave(ret) {
    if (this.p) send({ op: 'OPEN', h: ret.toString(), path: this.p });
  }
});
send({ op: 'READY' });
