"""Controller mode protocol between the authenticated API and the local worker."""
import json
import re
import socket
from pathlib import Path

SOCKET = Path('/run/pi-sense-mode.sock')
RESULT = Path('/run/pi-sense-mode.json')
LOCK = Path('/run/pi-sense-mode.lock')
MODES = ('generic', 'dualsense')
ACTIVE = ('accepted', 'preparing', 'restarting', 'rollback')


def result():
    try:
        job = json.loads(RESULT.read_bytes())
    except FileNotFoundError:
        return None
    # A killed worker must not leave the API permanently locked.
    if job['state'] in ACTIVE and not worker_running():
        return dict(job, state='failed', error='Mode worker interrupted')
    return job


def worker_running():
    import fcntl
    with LOCK.open('rb') as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_SH | fcntl.LOCK_NB)
        except BlockingIOError:
            return True
        return False


def ready(radio, mode):
    return (radio.get('mode') == mode and radio.get('powered') and
            radio.get('connectable') and not radio.get('error'))


def validate(data):
    peer = data.get('peer')
    if (set(data) != {'mode','current_mode','peer','forget_peer'} or
            data['mode'] not in MODES or data['current_mode'] not in MODES or
            (peer is not None and (not isinstance(peer,str) or
             not re.fullmatch(r'(?:[0-9A-F]{2}:){5}[0-9A-F]{2}',peer))) or
            type(data['forget_peer']) is not bool or data['forget_peer'] != (peer is not None)):
        raise ValueError('Invalid mode or missing phone removal confirmation')


def check(data, radio):
    validate(data)
    if not ready(radio, data['current_mode']) or radio.get('pairing'):
        raise ValueError('Check controller mode and finish pairing first')
    if data['peer'] != radio.get('peer'):
        raise ValueError('Phone changed, confirm the current device again')


def reserve(data):
    # Root holds the shared CLI lock and prepares the config before accepting.
    conn = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    try:
        conn.settimeout(5)
        conn.connect(str(SOCKET))
        conn.sendall(json.dumps(data).encode()+b'\n')
        with conn.makefile('rb') as stream:
            reply = json.loads(stream.readline(1024))
        if not reply.get('accepted'):
            raise ValueError(reply.get('error','Mode service not ready'))
        return reply, conn
    except BaseException:
        conn.close()
        raise
