"""Exercise installation and rollback in a disposable filesystem without system services."""
from pathlib import Path
import sys
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'scripts'))
import deploy


class Deployment(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        for directory in ('opt/pi-sense', 'etc/pi-sense', 'usr/local/sbin', 'var/lib/pi-sense'):
            (self.root/directory).mkdir(parents=True)
        self.mode = self.root/'etc/pi-sense/mode'
        self.conf = self.root/'etc/pi-sense/main.conf'
        self.units = self.root/'etc/systemd/system'
        self.units.mkdir(parents=True)
        self.worker = self.root/'opt/pi-sense/mode_worker.py'
        self.socket = self.units/'pi-sense-mode.socket'
        self.profile = self.root/'var/lib/pi-sense/profile.json'
        self.profile.write_text('saved')
        self.system = self.enterContext(patch.object(deploy, 'systemctl', return_value=True))
        self.enterContext(patch.object(deploy.subprocess, 'run'))
        self.ready = self.enterContext(patch.object(deploy, 'wait_ready'))
        # The Windows build produces a DLL. Substitute an existing file for the ARM library.
        original = deploy.shutil.copyfile
        def copy(src, dst, **kw):
            if Path(src) == Path('core/target/release/libpi_sense.so'):
                src = Path('core/Cargo.toml')
            return original(src, dst, **kw)
        self.enterContext(patch.object(deploy.shutil, 'copyfile', side_effect=copy))

    def legacy(self, mode):
        self.mode.write_text(mode)
        for path in (self.conf, self.socket, self.worker, self.units/'pi-sense.service'):
            path.write_text('previous')

    def test_install_and_repeat(self):
        for _ in range(2):
            deploy.deploy(self.root, '/usr/sbin/bluetoothd')
            self.assertIn('Name = Pi Sense', self.conf.read_text())
            self.assertIn('DeviceID = false', self.conf.read_text())
            self.assertFalse(self.mode.exists())
            self.assertEqual(self.profile.read_text(), 'saved')

    def test_upgrade(self):
        for mode in ('generic', 'dualsense'):
            self.legacy(mode)
            with redirect_stdout(StringIO()) as message:
                deploy.deploy(self.root, '/usr/sbin/bluetoothd')
            self.assertEqual('pi-sense pair' in message.getvalue(), mode != 'generic')
            self.system.assert_any_call('disable', '--now', self.socket.name)
            self.assertFalse(any(p.exists() for p in (self.mode, self.socket, self.worker)))
            self.assertIn('DeviceID = false', self.conf.read_text())
            self.assertEqual(self.profile.read_text(), 'saved')

    def test_rollback(self):
        self.legacy('dualsense')
        self.ready.side_effect = RuntimeError('radio unavailable')
        with redirect_stderr(StringIO()), self.assertRaisesRegex(RuntimeError, 'radio unavailable'):
            deploy.deploy(self.root, '/usr/sbin/bluetoothd')
        for path in (self.conf, self.socket, self.worker, self.units/'pi-sense.service'):
            self.assertEqual(path.read_text(), 'previous')
        self.assertEqual(self.mode.read_text(), 'dualsense')
        self.assertFalse((self.root/'opt/pi-sense/libpi_sense.so').exists())
        self.system.assert_any_call('restart', self.socket.name)
