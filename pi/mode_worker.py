"""Root-only controller switch. Invoked by systemd or the local admin CLI."""
import json
import logging
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import tempfile
import time
from contextlib import contextmanager

if __name__ == '__main__':
    sys.path.insert(0, '/opt/pi-sense')  # isolated interpreter, root-owned code only

from bluetooth import render
from control import call
import mode_switch as mode

ETC = Path('/etc/pi-sense')
SOURCE = Path('/etc/bluetooth/main.conf')
OVERRIDE = Path('/etc/systemd/system/bluetooth.service.d/80-pi-sense.conf')


def replace(path, content, permissions):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as f:
        temp = Path(f.name)
        try:
            f.write(content)
            f.flush()
            os.fchmod(f.fileno(), permissions)
            os.fsync(f.fileno())
            f.close()
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)


@contextmanager
def exclusive():
    import fcntl
    with mode.LOCK.open('a') as lock:
        os.fchmod(lock.fileno(), 0o644)
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise ValueError('Mode switch already running')
        yield


def run(*command):
    subprocess.run(command, check=True, timeout=15, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL)


def activate():
    run('systemctl','stop','pi-sense.service')
    run('rfkill','unblock','bluetooth')
    run('systemctl','restart','bluetooth.service')
    run('systemctl','start','pi-sense.service')


def wait_ready(target):
    end = time.monotonic()+15
    while time.monotonic() < end:
        try:
            status = call()
            if mode.ready(status,target) and status.get('hid_ready'):
                return
        except (OSError, SystemExit, ValueError):
            pass
        time.sleep(.5)
    raise RuntimeError('Bluetooth did not become ready')


def prepare(target):
    if target not in mode.MODES or not OVERRIDE.is_file():
        raise ValueError('Check Pi Sense installation')
    text = SOURCE.read_text() if SOURCE.exists() else ''
    return (render(text,target)+'\n').encode(), (target+'\n').encode()


def configure_daemon():
    for directory in ('/usr/libexec/bluetooth','/usr/lib/bluetooth','/usr/sbin'):
        daemon = Path(directory)/'bluetoothd'
        if daemon.is_file() and os.access(daemon,os.X_OK):
            OVERRIDE.parent.mkdir(parents=True,exist_ok=True)
            text = f'[Service]\nExecStart=\nExecStart={daemon} --noplugin=input --configfile={ETC}/main.conf\n'
            replace(OVERRIDE,text.encode(),0o644)
            run('systemctl','daemon-reload')
            return
    raise SystemExit('bluetoothd not found')


def install(config):
    main, selected = config
    replace(ETC/'main.conf',main,0o600)
    replace(ETC/'mode',selected,0o644)
    activate()


def switch(data, accept):
    mode.validate(data)
    previous, target = data['current_mode'], data['mode']
    old = ((ETC/'main.conf').read_bytes(), (ETC/'mode').read_bytes())
    if old[1].decode().strip()!=previous or target==previous:
        raise ValueError('Check current mode')
    new = prepare(target)
    job = dict(operation_id=secrets.token_hex(16), target_mode=target, previous_mode=previous,
               peer_removed=False, error=None)

    def record(state, error=None):
        job.update(state=state,error=error)
        replace(mode.RESULT,json.dumps(job).encode(),0o644)

    record('accepted')
    changed = False
    try:
        accept(job)
        record('preparing')
        call('mode/prepare',operation_id=job['operation_id'], **data)
        job['peer_removed'] = data['peer'] is not None
        record('restarting')
        changed = True
        install(new)
        wait_ready(target)
        record('completed')
    except (Exception, SystemExit) as exc:
        logging.exception('Controller mode switch failed')
        if not changed:
            record('failed',str(exc)[:160])
            return
        try:
            record('rollback')
        except OSError:
            logging.exception('Failed to report rollback')
        try:
            install(old)
            wait_ready(previous)
        except (Exception, SystemExit) as failure:
            logging.exception('Rollback failed')
            record('rollback_failed',str(failure)[:160])
            return
        record('rolled_back',str(exc)[:160])


def serve(conn):
    conn.settimeout(8)
    def reply(**data):
        conn.sendall(json.dumps(data).encode()+b'\n')

    def accept(job):
        reply(accepted=True, operation_id=job['operation_id'], target_mode=job['target_mode'])
        # Do not remove a bond until the HTTPS handler has flushed acceptance.
        if conn.recv(1)!=b'1':
            raise ValueError('Request cancelled before switching')

    try:
        with conn.makefile('rb') as stream:
            data = json.loads(stream.readline(1024))
        with exclusive():
            switch(data,accept)
    except (ValueError,OSError,TypeError,AttributeError) as exc:
        logging.exception('Mode worker unavailable')
        reply(accepted=False,error=str(exc)[:160])


if __name__=='__main__':
    if len(sys.argv)==2 and sys.argv[1] in mode.MODES:
        # Local administrator path also works during first install, before the API exists.
        with exclusive():
            configure_daemon()
            config = prepare(sys.argv[1])
            mode.RESULT.unlink(missing_ok=True)
            install(config)
    else:
        with socket.socket(fileno=0) as connection:
            serve(connection)
