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
    from pairing import Pairing
    from types import SimpleNamespace
    session=Pairing()
    def action(name,data):
        if name=='pair/start':
            session.start()
            session.ask('01:23:45:67:89:AB','Test','000123',lambda:None,lambda:None)
        elif name=='pair/confirm':
            session.confirm(data,None)
        else:
            raise ValueError(name)
        app.radio.snapshot=session.status()
        return app.radio.snapshot
    app.radio=SimpleNamespace(command=action,snapshot=session.status())
    app.link_status={}
    # Exercise the production request validation and TLS API without contacting a real worker.
    import mode_switch
    mode_switch.SOCKET=SimpleNamespace(is_socket=lambda:True)
    job={}
    mode_switch.result=lambda:job or None
    app.radio.snapshot.update(mode='generic',powered=True,connectable=True,peer='01:23:45:67:89:AB')
    def reserve(data):
        assert not job and data['mode']=='dualsense' and data['forget_peer']
        job.update(operation_id='mock-switch',state='accepted',target_mode='dualsense')
        def commit(ack):
            assert ack==b'1'
            app.radio.snapshot.update(mode='dualsense',peer=None)
            job.update(state='completed',peer_removed=True)
        return dict(accepted=True,**job), SimpleNamespace(sendall=commit,close=lambda:None)
    mode_switch.reserve=reserve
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
        import os
        # Use the production HTTP client without touching saved Windows credentials.
        (t/'Smoke.csproj').write_text("""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net8.0-windows</TargetFramework>
<UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
<RootNamespace>PiSense</RootNamespace><OutputType>Exe</OutputType></PropertyGroup></Project>""")
        (t/'Client.cs').write_bytes((ROOT/'desktop'/'Client.cs').read_bytes())
        (t/'Localization').mkdir()
        for name in ('LocalizationService.cs', 'Strings.resx'):
            (t/'Localization'/name).write_bytes((ROOT/'desktop'/'Localization'/name).read_bytes())
        (t/'Program.cs').write_text("""
using PiSense;
using var client = new Client("127.0.0.1",Environment.GetEnvironmentVariable("TEST_PIN")!);
await client.Enroll(Environment.GetEnvironmentVariable("TEST_CODE")!);
var data = await client.Send("profile");
data["profile"]!["name"]="WPF test";
data["profile"]!["first_count"]=false;
data["profile"]!["instant_return"]=true;
data["profile"]!["tick_ms"]=8;
var saved=await client.Send("profile",data);
if(saved["revision"]!.GetValue<int>()!=1) throw new Exception("Bad revision");
var before=await client.Send("bluetooth/status");
var accepted=await client.Send("bluetooth/mode",new {mode="dualsense", current_mode="generic",
    peer=before["peer"]!.ToString(), forget_peer=true});
var after=await client.Send("bluetooth/status");
if(after["mode"]!.ToString()!="dualsense" || after["pairing"]!.GetValue<bool>() ||
   after["mode_switch"]!["operation_id"]!.ToString()!=accepted["operation_id"]!.ToString())
    throw new Exception("Mode change failed or started pairing");
await client.Send("bluetooth/pair/start",new {});
var status=await client.Send("bluetooth/status");
var req=status["request"]!;
if(req["number"]!.ToString()!="000123") throw new Exception("Bad passkey");
await client.Send("bluetooth/pair/confirm",new {id=req["id"]!.ToString(),accept=true,replace=""});
""")
        subprocess.run(['dotnet','run','--project',str(t/'Smoke.csproj'),'-p:NuGetAudit=false'],
                       check=True, env=dict(os.environ,TEST_PIN=pin,TEST_CODE=server.access.code.read_text()))
        assert app.engine.cfg['name']=='WPF test'
        assert app.engine.cfg['first_count'] is False and app.engine.instant
        assert app.engine.cfg['tick_ms']==8
        assert session.approved=='01:23:45:67:89:AB'
        print('Windows client -> TLS -> Pi profile, simulated mode switch and manual Bluetooth approval OK')
    finally:
        server.shutdown()
        server.server_close()
