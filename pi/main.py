import argparse
from collections import deque
import logging
import queue
import selectors
import threading
import time

import api
import mode_switch
from config import Store
from engine import Engine, NEUTRAL, MS, lib, Vector
from links import Links


class Metrics:
    def __init__(self):
        self.values = {k:deque(maxlen=2048) for k in ('interval','input','return')}
        self.last = self.first = self.movement = None
        self.missed = 0

    def sent(self, now, expired):
        if self.last is not None:
            self.values['interval'].append(now-self.last)
        self.last = now
        if self.first is not None:
            self.values['input'].append(now-self.first)
            self.first = None
        if expired and self.movement is not None:
            self.values['return'].append(now-self.movement)
            self.movement = None

    def stats(self):
        result = {'missed':self.missed}
        for k, values in self.values.items():
            data = sorted(values)
            result[k] = [round(data[int((len(data)-1)*p)]/MS,3)
                         for p in (.5,.95,.99)] if data else []
        return result


class App:
    def __init__(self, store, dual, demo=False):
        self.store, self.dual, self.demo = store, dual, demo
        self.revision = store.current['revision']
        self.engine = Engine(store.current['profile'],time.monotonic_ns())
        self.commands = queue.Queue(maxsize=4)
        self.capture_lock = threading.Lock()
        self.settings_lock = threading.Lock()
        self.capture_queue = None
        self.snapshot = {}
        self.metrics = Metrics()
        self.demo_start = 0

    def reset(self):
        self.engine = Engine(self.engine.cfg,time.monotonic_ns())
        self.demo_start = time.monotonic_ns()
        self.metrics = Metrics()

    def apply(self, new):
        done = threading.Event()
        self.commands.put_nowait((new,done))
        # Do not give up and roll back a command still in flight. systemd restarts
        # the process if the event loop fails.
        done.wait()

    def apply_pending(self, now):
        if self.commands.empty():
            return
        new,done = self.commands.get_nowait()
        self.engine = Engine(new['profile'], now)
        self.revision = new['revision']
        self.metrics = Metrics()
        if hasattr(self,'inputs'):
            self.inputs.rescan.set()
        done.set()

    def capture(self):
        with self.capture_lock:
            if self.capture_queue is not None:
                raise ValueError('Capture already armed')
            target = self.capture_queue = queue.Queue(maxsize=1)
        try:
            return dict(key=target.get(timeout=8))
        except queue.Empty:
            raise ValueError('No key pressed within 8 seconds')
        finally:
            self.capture_queue = None

    def key(self, device, name, down):
        target = self.capture_queue
        if down and target is not None and not target.full():
            target.put_nowait(name)
            return
        if self.metrics.first is None:
            self.metrics.first = time.monotonic_ns()
        self.engine.key(device,name,down)

    def motion(self, dx, dy):
        now = time.monotonic_ns()
        self.metrics.movement = now
        if self.metrics.first is None:
            self.metrics.first = now
        self.engine.move(dx,dy,now)

    def update_snapshot(self, state, stats):
        link = self.links
        self.snapshot = dict(revision=self.revision, mode='dualsense' if self.dual else 'generic',
                             bonded=bool(link.peer), bluetooth=bool(link.address),
                             channels=sorted(link.sockets), connected=link.connected(),
                             extended=bool(link.hid and link.hid.extended),
                             devices=self.inputs.inventory, state=state.snapshot(),
                             radio_error=link.radio.error or link.error, stats=stats, blocked=link.blocked)

    def mode_status(self):
        job = mode_switch.result()
        return dict(mode_switch_supported=not self.demo and mode_switch.SOCKET.is_socket(),
                    mode_switch=job)

    def require_idle(self):
        job = mode_switch.result()
        if job and job['state'] in mode_switch.ACTIVE:
            raise ValueError('Mode switch already running')

    def reserve_mode(self, data):
        with self.settings_lock:
            self.require_idle()
            if not self.mode_status()['mode_switch_supported']:
                raise ValueError('Update the Pi service and check pi-sense-mode.socket')
            mode_switch.check(data,self.radio.snapshot)
            if data['mode']==data['current_mode']:
                return dict(accepted=False,unchanged=True,target_mode=data['mode']),None
            return mode_switch.reserve(data)

    def bluetooth(self, action='status', data=None, local=False):
        from pairing import combined
        if action == 'status':
            return dict(combined(self.radio.snapshot,self.link_status),**self.mode_status())
        with self.settings_lock:
            if local and action=='mode/prepare':
                job = mode_switch.result()
                operation = data.pop('operation_id',None)
                if (not job or job['state']!='preparing' or operation!=job['operation_id']
                        or data.get('mode')!=job['target_mode']):
                    raise ValueError('Expired mode request')
                mode_switch.check(data,self.radio.snapshot)
                if data['peer']:
                    self.radio.command('forget',dict(address=data['peer']))
                return dict(prepared=True)
            self.require_idle()
            if action not in ('pair/start','pair/confirm','pair/cancel','connect','disconnect','forget') and not (local and action=='bind'):
                raise ValueError('Unsupported Bluetooth action')
            return combined(self.radio.command(action,data),self.link_status)

    def run(self):
        from inputs import Inputs
        from blue import Radio
        selector = selectors.SelectSelector()  # sub-ms select timeout for the independent deadline
        from control import serve_local
        self.link_status = {}
        self.radio = radio = Radio(self.dual)
        self.links = Links(selector,self.dual,radio,self.reset)
        self.inputs = Inputs(selector,self)
        for target in (radio.run, self.inputs.watch, self.run_api):
            threading.Thread(target=target,daemon=True).start()
        threading.Thread(target=serve_local,args=(self,),daemon=True).start()
        next_scan = next_status = next_stats = 0
        stats = {}
        while True:
            delay = (self.engine.deadline()-time.monotonic_ns())/1e9
            for key,_ in selector.select(max(0.,delay)):
                key.data()
            now = time.monotonic_ns()
            if now >= next_scan:
                self.inputs.update()
                self.links.maintain()
                self.link_status = self.links.status()
                next_scan = now+250*MS
            now = time.monotonic_ns()
            if now >= self.engine.next_tick:
                self.apply_pending(now)
            expired = self.engine.due is not None and now>=self.engine.due
            if self.engine.next_tick and now >= self.engine.next_tick+self.engine.period:
                self.metrics.missed += (now-self.engine.next_tick)//self.engine.period
            state = self.engine.poll(now)
            if state is not None:
                if self.demo and self.links.connected():
                    step = (now-self.demo_start)//(500*MS)
                    state = lib.gamepad(2 if step==1 else 0, Vector(80 if step==3 else 0,0),2,128,255,255)
                if self.links.send(state,now):
                    self.metrics.sent(time.monotonic_ns(),expired)
                if now >= next_stats:
                    stats = self.metrics.stats()
                    next_stats = now+1000*MS
                if now >= next_status:
                    self.update_snapshot(state,stats)
                    next_status = now+33*MS

    def run_api(self):
        while True:
            try:
                api.serve(self)
            except Exception:
                logging.exception('Settings offline, retrying in 15 s')
                time.sleep(15)


if __name__=='__main__':
    from inputs import KEYS
    logging.basicConfig(level=logging.INFO)
    parser = argparse.ArgumentParser()
    parser.add_argument('--demo',action='store_true')
    args = parser.parse_args()
    dual = (api.ETC/'mode').read_text().strip() == 'dualsense'
    App(Store(api.ROOT,KEYS),dual,args.demo).run()
