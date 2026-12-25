const zeros = new Map();
function blocZeros(n) { let b = zeros.get(n); if (!b) zeros.set(n, b = zlib.deflateRawSync(new Uint8Array(n), { level: 1, finishFlush: C.Z_SYNC_FLUSH })); return b; }
function gzipLeger(f) {
  const m = [new Uint8Array([0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 4, 0xff])]; let debut = 0;
  const brut = (a, b) => { for (; a < b; a += 65535) { const n = Math.min(65535, b - a); m.push(new Uint8Array([0, n & 255, n >> 8, ~n & 255, (~n >> 8) & 255]), f.subarray(a, a + n)); } };
  for (let s = 0; s < f.length; s += 4096) { const fin = Math.min(f.length, s + 4096); let e = fin; while (e > s && f[e - 1] === 0) e--; if (fin - e < 64) continue; e = Math.min(fin, (e + 31) & ~31); brut(debut, e); m.push(blocZeros(fin - e)); debut = fin; }
  brut(debut, f.length); const q = new Uint8Array(13), d = new DataView(q.buffer); q.set([1, 0, 0, 255, 255]); d.setUint32(5, zlib.crc32(f), true); d.setUint32(9, f.length, true); m.push(q);
  let t = 0; for (const x of m) t += x.length; const o = new Uint8Array(t); t = 0; for (const x of m) { o.set(x, t); t += x.length; } return o;
}
