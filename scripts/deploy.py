"""Install the generic HID service on a dedicated Pi. Run from the project root."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

from bluetooth import render


def systemctl(*args, check=True):
    return subprocess.run(['systemctl', *args], check=check, timeout=60).returncode == 0


def wait_ready():
    sys.path.insert(0, '/opt/pi-sense')
    from control import call
    deadline = time.monotonic() + 20
    while time.monotonic() < deadline:
        try:
            status = call()
            if (status.get('powered') and status.get('connectable') and status.get('hid_ready')
                    and status.get('alias') == 'Pi Sense' and not status.get('error')):
                return
        except (OSError, SystemExit, ValueError):
            pass
        time.sleep(.5)
    raise RuntimeError('Bluetooth HID unavailable. Check sudo journalctl -u pi-sense')


def deploy(root, daemon):
    app = root/'opt/pi-sense'
    etc = root/'etc/pi-sense'
    units = root/'etc/systemd/system'
    override = units/'bluetooth.service.d/80-pi-sense.conf'
    source = root/'etc/bluetooth/main.conf'
    socket = 'pi-sense-mode.socket'
    service = 'pi-sense.service'
    old_mode = etc/'mode'
    re_pair = old_mode.exists() and old_mode.read_text().strip() != 'generic'
    obsolete = [units/socket, units/'pi-sense-mode@.service', old_mode,
                app/'mode_worker.py', app/'mode_switch.py', app/'bluetooth.py']
    files = {app/f.name: f for f in [*Path('pi').glob('*.py'), Path('pi/default.json'),
                                     Path('core/target/release/libpi_sense.so')]}
    for path in obsolete:
        files.pop(path, None)  # Older source archives might still be in the extraction directory.
    files[units/service] = Path('pi')/service
    cli = root/'usr/local/sbin/pi-sense'
    files[cli] = Path('scripts/pi-sense')
    settings = {
        etc/'main.conf': render(source.read_text() if source.exists() else ''),
        override: f'[Service]\nExecStart=\nExecStart={daemon} --noplugin=input --configfile=/etc/pi-sense/main.conf\n'
    }
    override.parent.mkdir(parents=True, exist_ok=True)
    enabled = {u: systemctl('is-enabled', '--quiet', u, check=False)
               for u in (service, socket, 'bluetooth.service')}
    running = {u: systemctl('is-active', '--quiet', u, check=False) for u in enabled}
    with tempfile.TemporaryDirectory(prefix='pi-sense-backup-') as folder:
        backups = {}
        for i, path in enumerate([*files, *settings, *obsolete]):
            backups[path] = shutil.copy2(path, Path(folder)/str(i)) if path.exists() else None
        try:
            if (units/socket).exists():
                systemctl('disable', '--now', socket)
            if (units/service).exists():
                systemctl('stop', service)
            for dst, src in files.items():
                shutil.copyfile(src, dst)
                dst.chmod(0o755 if dst == cli else 0o644)
            for path, content in settings.items():
                path.write_text(content)
                path.chmod(0o600 if path.parent == etc else 0o644)
            for path in obsolete:
                path.unlink(missing_ok=True)
            systemctl('daemon-reload')
            systemctl('enable', 'bluetooth.service', service)
            subprocess.run(['rfkill', 'unblock', 'bluetooth'], check=True)
            systemctl('restart', 'bluetooth.service')
            systemctl('start', service)
            wait_ready()
        except BaseException:
            print('Installation failed. Restoring previous service and Bluetooth configuration.', file=sys.stderr)
            systemctl('disable', '--now', service, check=False)
            for path, backup in backups.items():
                if backup:
                    shutil.copy2(backup, path)
                else:
                    path.unlink(missing_ok=True)
            systemctl('daemon-reload')
            for unit, was_enabled in enabled.items():
                if was_enabled:
                    systemctl('enable', unit)
            if not enabled['bluetooth.service']:
                systemctl('disable', 'bluetooth.service')
            for unit in ('bluetooth.service', service, socket):
                if running[unit]:
                    systemctl('restart', unit)
                elif unit == 'bluetooth.service':
                    systemctl('stop', unit)
            raise
    for name in ('pi-sense-mode.json', 'pi-sense-mode.sock'):
        (root/'run'/name).unlink(missing_ok=True)
    if re_pair:
        print('Now using Generic HID. If needed, forget the old device on Android, '
              'run sudo pi-sense forget, then sudo pi-sense pair and select Pi Sense.')


if __name__ == '__main__':
    import fcntl
    daemon = next((p for p in map(Path, ('/usr/libexec/bluetooth/bluetoothd',
                   '/usr/lib/bluetooth/bluetoothd', '/usr/sbin/bluetoothd'))
                   if p.is_file() and os.access(p, os.X_OK)), None)
    if not daemon:
        raise SystemExit('bluetoothd not found')
    # Share the old worker lock until its socket has been retired.
    with Path('/run/pi-sense-mode.lock').open('a') as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise SystemExit('Another installation or controller change is in progress')
        deploy(Path('/'), daemon)
