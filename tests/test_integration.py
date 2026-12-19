"""No system Bluetooth changes. Run on a development host or the Pi."""
from pathlib import Path
import http.client
import json
import os
import secrets
import selectors
import socket
import ssl
import subprocess
import sys
import tempfile
import threading
import time
import unittest

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pi'))
import api
from config import Store,DEFAULT
from engine import NEUTRAL
from main import App
from links import Links,CTRL,INTR


class Integration(unittest.TestCase):
    def test_hid_channels(self):
        sel=selectors.SelectSelector()
        self.addCleanup(sel.close)
        links=Links(sel,None,lambda:None)
        links.address='01:02:03:04:05:06'
        a,b=socket.socketpair()
        x,y=socket.socketpair()
        self.addCleanup(links.drop)
        with b,y:
            b.settimeout(2)
            y.settimeout(2)
            links.attach(a,CTRL)
            self.assertFalse(links.connected())
            links.attach(x,INTR)
            self.assertEqual(y.recv(100),bytes.fromhex('a101808080800800000000'))
            b.sendall(bytes([0x43,9]))
            links.read(a,CTRL)
            self.assertEqual(b.recv(100),bytes([2]))
            links.send(NEUTRAL,time.monotonic_ns())
            self.assertEqual(len(y.recv(100)),11)
            b.sendall(bytes([0x15]))
            links.read(a,CTRL)
            self.assertFalse(links.connected())

    def test_https(self):
        with tempfile.TemporaryDirectory() as tmp:
            t=Path(tmp)
            (t/'openssl.cnf').write_text('[req]\ndistinguished_name=dn\n[dn]\n')
            subprocess.run(['openssl','req','-newkey','rsa:2048','-x509','-nodes','-days','1',
                            '-config',str(t/'openssl.cnf'),
                            '-subj','/CN=localhost','-addext','subjectAltName=IP:127.0.0.1',
                            '-keyout',str(t/'key.pem'),'-out',str(t/'cert.pem')],
                           check=True,capture_output=True)
            app=App(Store(t,DEFAULT['bindings']))
            server=api.Server(('127.0.0.1',0),api.Handler)
            server.app,server.access=app,api.Access(t)
            server.ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            server.ctx.load_cert_chain(t/'cert.pem',t/'key.pem')
            threading.Thread(target=server.serve_forever,daemon=True).start()
            def step():
                if not app.commands.empty():
                    app.apply_pending(time.monotonic_ns())
            server.service_actions=step
            conn=http.client.HTTPSConnection(*server.server_address,
                 context=ssl.create_default_context(cafile=str(t/'cert.pem')),timeout=4)
            headers={}
            def call(path,body=None,expect=200):
                conn.request('GET' if body is None else 'POST','/'+path,
                             None if body is None else json.dumps(body),headers=headers)
                r=conn.getresponse()
                result=json.loads(r.read())
                self.assertEqual(r.status,expect,result)
                return result
            try:
                call('profile',expect=403)
                call('bluetooth/status',expect=403)
                call('bluetooth/pair/start',{},403)
                call('bluetooth/mode',{},403)
                code=secrets.token_hex(12)
                server.access.code.write_text(code)
                headers['Authorization']='Bearer '+call('enroll',{'code':code})['token']
                from unittest.mock import Mock
                app.radio=Mock(snapshot={'peer':None,'mode':'generic'},error='')
                app.radio.command.return_value={'pairing':True}
                app.inputs=Mock(inventory=[])
                app.links=Links(Mock(),app.radio,Mock())
                app.links.hid=object()  # No report-mode attributes on a generic link.
                app.link_status=app.links.status()
                app.update_snapshot(NEUTRAL,{})
                snapshot=call('status')
                self.assertEqual(snapshot['mode'],'generic')
                self.assertFalse(snapshot['extended'])
                self.assertEqual(snapshot['radio']['mode'],'generic')
                self.assertEqual(call('bluetooth/status')['state'],'unbound')
                self.assertEqual(call('bluetooth/pair/start',{})['state'],'pairing')
                app.radio.command.assert_called_once_with('pair/start',{})
                call('bluetooth/bind',{},400)
                call('bluetooth/mode/prepare',{},400)
                call('bluetooth/mode',dict(mode='invalid'),400)
                call('bluetooth/mode',dict(mode='generic'),400)
                status=call('bluetooth/status')
                self.assertFalse(status['mode_switch_supported'])
                self.assertNotIn('mode_switch',status)
                app.radio.command.assert_called_once_with('pair/start',{})
                p=call('profile')
                p['profile']['sx']=8.25
                self.assertEqual(call('profile',p)['revision'],1)
                self.assertEqual(app.engine.cfg['sx'],8.25)
                call('profile',p,400)
                self.assertEqual(call('restore',{'revision':1})['revision'],2)
                self.assertEqual(call('profile')['profile'],DEFAULT)
            finally:
                conn.close()
                server.shutdown()
                server.server_close()
