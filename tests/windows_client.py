"""Windows release client talking to a disposable management endpoint over pinned TLS."""
import hashlib
from pathlib import Path
import secrets
import ssl
import subprocess
import sys
import tempfile
import threading
import time

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT/'pi'))
import api
from config import DEFAULT,Store
from main import App

with tempfile.TemporaryDirectory() as folder:
    t=Path(folder)
    (t/'openssl.cnf').write_text('[req]\ndistinguished_name=dn\n[dn]\n')
    subprocess.run(['openssl','req','-newkey','rsa:2048','-x509','-nodes','-days','1',
                    '-config',str(t/'openssl.cnf'),'-subj','/CN=localhost',
                    '-keyout',str(t/'key.pem'),'-out',str(t/'cert.pem')],capture_output=True,check=True)
    app=App(Store(t,DEFAULT['bindings']),False)
    server=api.Server(('127.0.0.1',8743),api.Handler)
    server.app=app
    server.access=api.Access(t)
    server.access.code.write_text(secrets.token_hex(12))
    server.ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    server.ctx.load_cert_chain(t/'cert.pem',t/'key.pem')
    server.service_actions=lambda: app.apply_pending(time.monotonic_ns())
    threading.Thread(target=server.serve_forever,args=(0.01,),daemon=True).start()
    der=ssl.PEM_cert_to_DER_cert((t/'cert.pem').read_text())
    pin=hashlib.sha256(der).hexdigest().upper()
    try:
        ps=r"""
$ErrorActionPreference='Stop'
[Reflection.Assembly]::LoadFrom("$PWD/dist/windows/PiSense.dll") | Out-Null
$c = [PiSense.Client]::new('127.0.0.1',$env:TEST_PIN)
try {
    $c.Enroll($env:TEST_CODE).GetAwaiter().GetResult() | Out-Null
    $data = $c.Send('profile',$null).GetAwaiter().GetResult()
    $data['profile']['name'] = [System.Text.Json.Nodes.JsonValue]::Create([string]'WPF test')
    $result = $c.Send('profile',$data).GetAwaiter().GetResult()
    if ($result['revision'].ToString() -ne '1') { throw 'Bad revision' }
} finally { $c.Dispose() }
"""
        import os
        subprocess.run(['pwsh','-NoProfile','-NonInteractive','-Command',ps],check=True,
                       env=dict(os.environ,TEST_PIN=pin,TEST_CODE=server.access.code.read_text()),cwd=ROOT)
        assert app.engine.cfg['name']=='WPF test'
        print('Windows client -> TLS -> Pi store -> engine OK')
    finally:
        server.shutdown()
        server.server_close()
