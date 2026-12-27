# lancer.py <dossier> <nom> <cœurs> <charge> : un vrai Paper, un joueur Java qui réessaie ; CAS=arret|reload, SANSNET, BOT=0
import subprocess, sys, time, os, threading, socket, psutil
srv, nom, coeurs, charge = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4]); E = os.environ.get; ici = os.path.dirname(os.path.abspath(__file__))
aff = list(range(coeurs)); t = {}; ev = []; differe = False; cas = E('CAS', '')
java = [os.path.join(os.environ['JAVA_HOME'], 'bin', 'java'), '-Xms512M', '-Xmx3G'] + (['-Dhttps.proxyHost=127.0.0.1', '-Dhttps.proxyPort=9'] if E('SANSNET') else []) + ['-Dstdout.encoding=UTF-8', '-Dstderr.encoding=UTF-8', '-Dterminal.jline=false', '-Dterminal.ansi=false', '-jar', 'server.jar', '--nogui']
bot = None
if E('BOT', '1') == '1':
    bot = subprocess.Popen(['node', ici + '/entrer.mjs', '26405', '1'], stdin=subprocess.PIPE, stdout=subprocess.PIPE); bot.stdout.readline()
feu = [subprocess.Popen([sys.executable, '-c', 'while 1: pass']) for _ in range(charge)]
for x in feu: psutil.Process(x.pid).cpu_affinity(aff)
t0 = time.time(); T = lambda: time.time() - t0
p = subprocess.Popen(java, cwd=srv, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT); psutil.Process(p.pid).cpu_affinity(aff)
lignes = []
def dire(c):
    try: p.stdin.write((c + '\n').encode()); p.stdin.flush()
    except OSError: pass
def port():
    while p.poll() is None:
        try:
            s = socket.create_connection(('127.0.0.1', 26419), 0.3); s.settimeout(3); s.sendall(b'GET /v1/join HTTP/1.1\r\nHost: a\r\nConnection: close\r\n\r\n')
            if s.recv(5) == b'HTTP/': t['port'] = T(); return
        except OSError: pass
        time.sleep(.05)
def lire():
    global differe
    for l in p.stdout:
        l = l.decode('utf8', 'replace').rstrip(); lignes.append('%8.3f %s' % (T(), l))
        if 'une fois le serveur prêt' in l: differe = True
        if ']: Done (' in l and 'Geyser' not in l:
            t['done'] = T()
            if cas == 'arret': threading.Timer(1, dire, ['stop']).start()
        if '[Cloudex] Geyser a ' in l or "Geyser n'a pas" in l: t['fini'] = T()
    t['mort'] = T()
def joueur():
    for l in bot.stdout:
        l = l.decode().split(); ev.append('%s@%.1f' % (l[0], T())); len(l) > 1 and len(ev) < 6 and print('   ', ' '.join(l)[:200], flush=True); t[l[0]] = T() if len(l) < 2 else l[1]
for g in (port,) + ((joueur,) if bot else ()): threading.Thread(target=g, daemon=True).start()
th = threading.Thread(target=lire); th.start(); lim = time.time() + int(E('LIMITE', '150'))
while 'mort' not in t and time.time() < lim:
    if cas != 'arret' and 'done' in t and ('fini' in t or not differe) and (not bot or 'la' in t): break
    time.sleep(.05)
time.sleep(1.5)
if cas == 'reload': E('ATTENTE') or dire('geyser reload'); time.sleep(int(E('ATTENTE', '8')))
if bot:
    try: bot.stdin.write(b'x\n'); bot.stdin.flush(); time.sleep(.3)
    except OSError: pass
for x in feu: x.kill()
ts = time.time(); dire('stop')
try: p.wait(120)
except subprocess.TimeoutExpired: p.kill(); print('BLOQUÉ')
th.join()
if bot: bot.kill()
r = lambda k: '%.1f' % t[k] if k in t else '-'
print('%s done %s fini %s port %s joueur %s trou %s arret %.1f code %s | %s' % (nom, r('done'), r('fini'), r('port'), r('la'), t.get('trou', '-'), time.time() - ts, p.returncode, ' '.join(ev)), flush=True)
open(os.path.join(srv, '..', nom + '.log'), 'w', encoding='utf8').write('\n'.join(lignes))
if E('MONTRE'):
    for l in lignes:
        if any(m in l for m in ('[Cloudex] Geyser', 'ERROR', 'could not', 'Exception', 'Geyser version', 'signaling started', 'démarrage sur', 'Stopping server', 'shutdown succ', 'reload')) and '\tat ' not in l: print('   ', l[:210])
    print('    essai restant :', os.path.exists(os.path.join(srv, 'plugins/Cloudex/geyser-essai.txt')), flush=True)
