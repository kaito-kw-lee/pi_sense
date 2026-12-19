"""Local root-only CLI. The server delegates to the same queue as the authenticated API."""
import json
import logging
import os
from pathlib import Path
import select
import socket
import struct
import sys
import time

ENDPOINT = '/run/pi-sense/control.sock'


def serve_local(app):
    Path(ENDPOINT).unlink(missing_ok=True)
    with socket.socket(socket.AF_UNIX,socket.SOCK_SEQPACKET) as server:
        server.bind(ENDPOINT)
        server.listen(5)
        while True:
            conn,_ = server.accept()
            with conn:
                conn.settimeout(2)
                _,uid,_ = struct.unpack('3i',conn.getsockopt(socket.SOL_SOCKET,socket.SO_PEERCRED,12))
                if uid:
                    continue
                try:
                    action,data=json.loads(conn.recv(4096))
                    reply=dict(status=app.bluetooth(action,data,local=True))
                except Exception as exc:
                    reply=dict(failure=str(exc))
                try:
                    conn.sendall(json.dumps(reply).encode())
                except OSError:
                    logging.warning('CLI disconnected')


def call(action='status', **data):
    with socket.socket(socket.AF_UNIX,socket.SOCK_SEQPACKET) as conn:
        conn.settimeout(10)
        conn.connect(ENDPOINT)
        conn.sendall(json.dumps([action,data]).encode())
        reply=json.loads(conn.recv(16384))
    if 'failure' in reply:
        raise SystemExit(reply['failure'])
    return reply['status']


def safe(text):
    return ''.join(ch for ch in text if ch.isprintable())


def pair():
    state = call()
    if not state.get('pairing'):
        state = call('pair/start')
    print('Select', state['alias'], 'on the phone. Ctrl+C cancels.')
    shown = None
    try:
        while state.get('pairing'):
            req = state.get('request')
            if req:
                prev = state.get('peer')
                replacing = prev and prev!=req['address']
                if req['id'] != shown:
                    shown = req['id']
                    print(safe(req['name']), req['address'], req['number'] or 'No passkey')
                    if replacing:
                        print('Replace', prev, '?')
                    print('Type yes to approve after checking the phone, or no to reject.',flush=True)
                if select.select([sys.stdin],[],[],.25)[0]:
                    answer=sys.stdin.readline()
                    if not answer:
                        raise KeyboardInterrupt
                    if answer.strip().lower() in ('yes','no'):
                        call('pair/confirm',id=shown, accept=answer.strip().lower()=='yes',replace=prev)
            else:
                time.sleep(.3)
            state = call()
        print('Pairing:',state.get('result') or state.get('error'))
    except KeyboardInterrupt:
        call('pair/cancel')


def cli(args):
    action=args[0]
    if action=='pair':
        return pair()
    status=call()
    if action=='status':
        status.pop('request',None)
        print(json.dumps(status,ensure_ascii=False,indent=2))
    elif action in ('disconnect','connect'):
        call(action)
        print(action,'requested')
    elif action=='forget':
        if status.get('peer') and input('Remove '+status['peer']+'? Type yes: ')=='yes':
            call('forget',address=status['peer'])
    elif action=='bind':
        if len(args)!=2:
            raise SystemExit('Specify a bonded phone address')
        peer=status.get('peer')
        if peer and peer!=args[1].upper() and input('Replace '+peer+'? Type yes: ')!='yes':
            return
        call('bind',address=args[1],replace=peer)


if __name__=='__main__':
    try:
        cli(sys.argv[1:])
    except OSError as exc:
        raise SystemExit(f'Check pi-sense.service: {exc}')
