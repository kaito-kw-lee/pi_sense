"""Controller transitions with an isolated config and simulated BlueZ/systemd."""
from contextlib import nullcontext
from pathlib import Path
import json
import os
import socket
import sys
import tempfile
import threading
import unittest
from unittest.mock import Mock, patch

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT/'pi'),str(ROOT/'scripts')]
from main import App
from config import Store, DEFAULT
import mode_switch as mode
import mode_worker as worker

PHONE = '01:23:45:67:89:AB'


class ModeTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name)
        def use(module, **values):
            ctx = patch.multiple(module,**values)
            ctx.start()
            self.addCleanup(ctx.stop)
        use(mode,RESULT=root/'result',LOCK=root/'lock',SOCKET=Mock())
        use(worker,ETC=root,SOURCE=root/'source',OVERRIDE=root/'override',
            call=self.local,activate=Mock(side_effect=self.restart))
        if os.name != 'posix':
            use(worker,exclusive=nullcontext)
            use(mode,worker_running=lambda:True)
            chmod = patch.object(os,'fchmod',create=True)
            chmod.start()
            self.addCleanup(chmod.stop)
        worker.OVERRIDE.touch()
        (root/'mode').write_bytes(b'generic\n')
        (root/'main.conf').write_bytes(b'old settings')
        self.app = App(Store(root,DEFAULT['bindings']),False)
        self.radio = self.app.radio = Mock(snapshot=dict(mode='generic',powered=True,connectable=True,peer=PHONE))
        self.app.link_status = dict(hid_ready=True)
        self.radio.command.side_effect = self.forget
        self.data = dict(current_mode='generic',mode='dualsense',peer=PHONE,forget_peer=True)

    def forget(self,action,data):
        self.assertEqual((action,data),('forget',dict(address=PHONE)))
        self.radio.snapshot['peer'] = None

    def local(self, action='status', **data):
        return self.app.bluetooth(action,data,local=True)

    def restart(self):
        self.radio.snapshot['mode'] = (worker.ETC/'mode').read_text().strip()

    def run_job(self,accept=lambda job:None):
        with worker.exclusive():
            worker.switch(self.data,accept)
        return mode.result()

    def test_validation_and_noop(self):
        for change in [dict(mode='other'),dict(mode='DualSense'),dict(forget_peer=1),
                       dict(peer=None,forget_peer=False),dict(peer='11:22:33:44:55:66'),
                       dict(current_mode='dualsense'),dict(forget_peer=False),dict(extra=True)]:
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.app.reserve_mode(dict(self.data,**change))
        self.radio.snapshot['pairing'] = True
        with self.assertRaises(ValueError):
            self.app.reserve_mode(self.data)
        self.radio.snapshot['pairing'] = False
        reply,conn = self.app.reserve_mode(dict(self.data,mode='generic'))
        self.assertTrue(reply['unchanged'])
        self.assertIsNone(conn)
        mode.SOCKET.is_socket.return_value = False
        with self.assertRaises(ValueError):
            self.app.reserve_mode(self.data)
        self.radio.command.assert_not_called()
        worker.activate.assert_not_called()

    def test_switch_both_directions(self):
        def accepted(job):
            self.assertEqual(job['state'],'accepted')
            self.radio.command.assert_not_called()
            with self.assertRaises(ValueError):
                self.app.reserve_mode(self.data)
            with self.assertRaises(ValueError):
                self.app.bluetooth('pair/start',{})
            with self.assertRaises(ValueError):
                self.app.bluetooth('mode/prepare',self.data.copy())
        result = self.run_job(accepted)
        self.assertEqual(result['state'],'completed')
        self.assertTrue(result['peer_removed'])
        self.assertIn('DeviceID = usb:054c:0ce6:0100',(worker.ETC/'main.conf').read_text())
        self.assertEqual(self.local()['mode'],'dualsense')
        self.data = dict(mode='generic',current_mode='dualsense',peer=None,forget_peer=False)
        result = self.run_job()
        self.assertFalse(result['peer_removed'])
        self.assertEqual(result['state'],'completed')
        self.assertEqual(self.local()['mode'],'generic')
        self.radio.command.assert_called_once_with('forget',dict(address=PHONE))
        self.assertEqual(self.app.store.current,dict(revision=0,profile=DEFAULT))

    def test_phone_changed_after_acceptance(self):
        with self.assertLogs(level='ERROR'):
            result = self.run_job(lambda _:self.radio.snapshot.update(peer=None))
        self.assertEqual(result['state'],'failed')
        self.radio.command.assert_not_called()
        worker.activate.assert_not_called()

    def test_cancel_before_acknowledgment(self):
        def disconnected(job):
            raise ConnectionError('client disconnected')
        with self.assertLogs(level='ERROR'):
            self.assertEqual(self.run_job(disconnected)['state'],'failed')
        self.radio.command.assert_not_called()
        worker.activate.assert_not_called()

    def test_preflight_failure_does_not_forget(self):
        worker.OVERRIDE.unlink()
        with self.assertRaises(ValueError):
            self.run_job()
        self.radio.command.assert_not_called()
        worker.activate.assert_not_called()

    def test_removal_failure(self):
        self.radio.command.side_effect = SystemExit('Cannot remove phone')
        with self.assertLogs(level='ERROR'):
            result = self.run_job()
        self.assertEqual(result['state'],'failed')
        self.assertFalse(result['peer_removed'])
        worker.activate.assert_not_called()

    def test_rollback(self):
        worker.activate.side_effect = [RuntimeError('restart failed'),None]
        with self.assertLogs(level='ERROR'):
            result = self.run_job()
        self.assertEqual(result['state'],'rolled_back')
        self.assertTrue(result['peer_removed'])
        self.assertEqual((worker.ETC/'main.conf').read_bytes(),b'old settings')
        self.assertEqual((worker.ETC/'mode').read_bytes(),b'generic\n')
        self.assertIsNone(self.radio.snapshot['peer'])

    def test_failed_recovery(self):
        worker.activate.side_effect = RuntimeError('restart failed')
        with self.assertLogs(level='ERROR'):
            self.assertEqual(self.run_job()['state'],'rollback_failed')

    def test_socket_handshake(self):
        client,server = socket.socketpair()
        with client,server:
            task = threading.Thread(target=worker.serve,args=(server,),daemon=True)
            task.start()
            client.settimeout(4)
            client.sendall(json.dumps(self.data).encode()+b'\n')
            with client.makefile('rb') as stream:
                reply = json.loads(stream.readline())
            self.assertTrue(reply['accepted'])
            self.radio.command.assert_not_called()
            client.sendall(b'1')
            task.join(5)
            self.assertFalse(task.is_alive())
            self.assertEqual(mode.result()['operation_id'],reply['operation_id'])
            self.assertEqual(mode.result()['state'],'completed')

    @unittest.skipUnless(os.name=='posix','Linux flock')
    def test_lock_and_interrupted_worker(self):
        with worker.exclusive():
            with self.assertRaises(ValueError), worker.exclusive():
                pass
            mode.RESULT.write_text('{"state":"restarting"}')
            self.assertEqual(mode.result()['state'],'restarting')
        self.assertEqual(mode.result()['state'],'failed')
