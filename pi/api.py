"""Local network management. TLS pinning and one-use out-of-band enrollment."""
import hashlib
import hmac
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import logging
from pathlib import Path
import secrets
import ssl
import threading
import time

from config import atomic, encode, unique

ROOT = Path('/var/lib/pi-sense')
ETC = Path('/etc/pi-sense')


class Access:
    def __init__(self, root):
        self.code = root/'enroll'
        self.token = root/'client.sha256'
        self.lock = threading.Lock()

    def enroll(self, supplied):
        with self.lock:
            if (not self.code.exists() or time.time()-self.code.stat().st_mtime>300
                or not isinstance(supplied,str) or not supplied.isascii()
                or not hmac.compare_digest(supplied,self.code.read_text().strip())):
                raise PermissionError()
            self.code.unlink()
            token = secrets.token_hex(32)
            atomic(self.token,hashlib.sha256(token.encode()).hexdigest().encode())
            return dict(token=token)

    def authorized(self, header):
        return (self.token.exists() and header.startswith('Bearer ') and
                hmac.compare_digest(self.token.read_bytes(),
                                    hashlib.sha256(header[7:].encode()).hexdigest().encode()))


class Handler(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def log_message(self, *args):
        pass

    def respond(self, code, obj):
        body = encode(obj)
        self.send_response(code)
        self.send_header('Content-Type','application/json; charset=utf-8')
        self.send_header('Cache-Control','no-store')
        self.send_header('Content-Length',str(len(body)))
        if self.close_connection:
            self.send_header('Connection','close')
        self.end_headers()
        self.wfile.write(body)

    def request_api(self):
        app = self.server.app
        store = app.store
        access = self.server.access
        if self.command == 'GET' and self.path=='/hello':
            return dict(service='Pi Sense',version=1)
        if self.path != '/enroll' and not access.authorized(self.headers.get('Authorization','')):
            raise PermissionError()
        if self.command=='GET':
            if self.path == '/bluetooth/status':
                return app.bluetooth()
            if self.path == '/status':
                return dict(app.snapshot, radio=app.bluetooth())
            if self.path == '/profile':
                with store.lock:
                    return dict(**store.current,keys=sorted(store.keys),source=store.source)
        else:
            n = int(self.headers.get('Content-Length','-1'))
            if not 0 < n <= 65536 or self.headers.get('Transfer-Encoding'):
                raise ValueError('body size')
            data = json.loads(self.rfile.read(n),object_pairs_hook=unique)
            if not isinstance(data,dict):
                raise ValueError('Expected JSON object')
            if self.path == '/enroll':
                return access.enroll(data.get('code'))
            if self.path in ('/profile','/restore'):
                with app.settings_lock:
                    app.require_idle()
                    return store.commit(data,app.apply,self.path=='/restore')
            if self.path == '/bluetooth/mode':
                reply,self.mode_conn = app.reserve_mode(data)
                return reply
            if self.path.startswith('/bluetooth/'):
                return app.bluetooth(self.path[len('/bluetooth/'):],data)
            if self.path == '/capture':
                return app.capture()
        raise ValueError('Unknown endpoint')

    def do_GET(self):
        self.mode_conn = None
        try:
            result = self.request_api()
        except PermissionError:
            self.close_connection = True
            self.respond(403,{'error':'Enrollment or token required'})
        except (ValueError,TypeError,RecursionError,KeyError,FileNotFoundError) as e:
            self.close_connection = True
            self.respond(400,{'error':str(e)[:160]})
        except Exception:
            logging.exception('API error')
            self.close_connection = True
            self.respond(503,{'error':'Check current version and Pi logs'})
        else:
            try:
                self.respond(200,result)
                if self.mode_conn is not None:
                    self.wfile.flush()
                    self.mode_conn.sendall(b'1')
            finally:
                if self.mode_conn is not None:
                    self.mode_conn.close()

    do_POST = do_GET


class Server(ThreadingHTTPServer):
    def get_request(self):
        s, addr = super().get_request()
        s.settimeout(15)
        return self.ctx.wrap_socket(s,server_side=True,do_handshake_on_connect=False), addr


def serve(app, host='0.0.0.0', port=8743, etc=ETC, root=ROOT):
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.minimum_version = ssl.TLSVersion.TLSv1_2
    ctx.load_cert_chain(etc/'cert.pem',etc/'key.pem')
    with Server((host,port), Handler) as server:
        server.app, server.access, server.ctx = app, Access(root), ctx
        server.serve_forever()
