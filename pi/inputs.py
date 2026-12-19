"""USB evdev collection. Device scanning and open operations run off the report loop."""
import logging
import queue
import threading
import time

import evdev
from evdev import ecodes as ec
import pyudev

WHEEL = ['WHEEL_UP', 'WHEEL_DOWN', 'WHEEL_LEFT', 'WHEEL_RIGHT']
NAMES = {code: next((s for s in ([value] if isinstance(value, str) else value)
                     if s.startswith(('KEY_', 'BTN_'))), '')
         for code,value in ec.bytype[ec.EV_KEY].items()}
for name in ['BTN_LEFT','BTN_RIGHT','BTN_MIDDLE','BTN_SIDE','BTN_EXTRA','BTN_FORWARD','BTN_BACK','BTN_TASK']:
    NAMES[ec.ecodes[name]] = name
KEYS = sorted(set(filter(bool, NAMES.values())) | set(WHEEL))


def scan(ctx):
    devices = []
    for node in ctx.list_devices(subsystem='input'):
        if not node.sys_name.startswith('event') or not node.device_node:
            continue
        if node.find_parent('usb', 'usb_device') is None:
            continue
        try:
            d = evdev.InputDevice(node.device_node)
            caps = d.capabilities()
            keys = caps.get(ec.EV_KEY, [])
            rel = caps.get(ec.EV_REL, [])
            roles = []
            if ec.KEY_A in keys and ec.KEY_ENTER in keys:
                roles.append('keyboard')
            if ec.REL_X in rel and ec.REL_Y in rel and ec.BTN_LEFT in keys:
                roles.append('pointer')
            if not roles:
                d.close()
                continue
            port = node.get('ID_PATH', d.phys or node.sys_path)
            serial = node.get('ID_SERIAL_SHORT')
            ident = (node.get('ID_SERIAL', serial)+'/'+node.get('ID_USB_INTERFACE_NUM','')
                     if serial else port)
            devices.append([d, roles, ident, port])
        except OSError as exc:
            logging.warning('USB scan: %s', exc)
    identities = [(set(e[1]),e[2]) for e in devices]
    for entry in devices:
        if sum(1 for roles, ident in identities if ident == entry[2] and
               roles.intersection(entry[1])) > 1:
            entry[2] += '@'+entry[3]
    return sorted(devices, key=lambda e:e[2])


class Inputs:
    def __init__(self, selector, app):
        self.selector, self.app = selector, app
        self.active = {}
        self.inventory = []
        self.updates = queue.SimpleQueue()
        self.rescan = threading.Event()

    def watch(self):
        while True:
            try:
                self.monitor()
            except Exception:
                logging.exception('USB monitor error, retrying')
                time.sleep(3)

    def monitor(self):
        ctx = pyudev.Context()
        monitor = pyudev.Monitor.from_netlink(ctx)
        monitor.filter_by('input')
        monitor.start()
        self.rescan.set()
        while True:
            if self.rescan.is_set():
                self.rescan.clear()
                self.updates.put(scan(ctx))
            if monitor.poll(timeout=0.25) is not None:
                self.rescan.set()

    def detach(self, path):
        d, roles, _, _, _ = self.active.pop(path)
        self.selector.unregister(d.fd)
        d.close()
        self.app.engine.remove(path, 'pointer' in roles)

    def update(self):
        while not self.updates.empty():
            found = self.updates.get()
            self.inventory = [dict(id=ident, roles=roles, name=d.name) for d,roles,ident,_ in found]
            chosen = {}
            for role in ('keyboard','pointer'):
                requested = self.app.engine.cfg[role]
                for d, roles, ident, port in found:
                    if role in roles and (not requested or requested == ident):
                        chosen.setdefault(d.path, [d,[],ident,[],False])[1].append(role)
                        break
            for path, old in list(self.active.items()):
                if path not in chosen or old[1:3] != chosen[path][1:3]:
                    self.detach(path)
            for d, roles, ident, port in found:
                if d.path in self.active or d.path not in chosen:
                    d.close()
                else:
                    try:
                        d.grab()
                        self.selector.register(d.fd, 1, lambda path=d.path: self.read(path))
                        self.active[d.path] = chosen[d.path]
                    except OSError as exc:
                        logging.warning('USB grab failed: %s', exc)
                        d.close()
            for item in self.inventory:
                item['active'] = [r for _,roles,ident,_,_ in self.active.values()
                                  if item['id']==ident for r in roles]

    def read(self, path):
        if path not in self.active:
            return
        entry = self.active[path]
        d, roles, ident, buf, dropped = entry
        try:
            for e in d.read():
                if e.type == ec.EV_SYN and e.code == ec.SYN_DROPPED:
                    entry[4] = True
                    buf.clear()
                elif e.type == ec.EV_SYN and e.code == ec.SYN_REPORT:
                    if entry[4]:
                        self.app.engine.remove(path, 'pointer' in roles)
                        for key in d.active_keys():
                            name = NAMES.get(key,'')
                            if self.allowed(name,roles):
                                self.app.engine.key(path,name,True)
                        entry[4] = False
                    else:
                        self.frame(path, roles, buf)
                    buf.clear()
                elif not entry[4] and e.type in (ec.EV_KEY, ec.EV_REL):
                    buf.append((e.type,e.code,e.value))
        except BlockingIOError:
            pass
        except OSError:
            self.detach(path)
            self.rescan.set()

    @staticmethod
    def allowed(name, roles):
        return (name.startswith('KEY_') and 'keyboard' in roles or
                name.startswith('BTN_') and 'pointer' in roles)

    def frame(self, path, roles, buf):
        dx = dy = 0
        for typ,code,value in buf:
            if typ == ec.EV_KEY and value != 2:
                name = NAMES.get(code,'')
                if self.allowed(name, roles):
                    self.app.key(path, name, bool(value))
            elif typ == ec.EV_REL and 'pointer' in roles:
                if code == ec.REL_X:
                    dx += value
                elif code == ec.REL_Y:
                    dy += value
                elif code in (ec.REL_WHEEL,ec.REL_HWHEEL) and value:
                    name = WHEEL[int(value<0) if code==ec.REL_WHEEL else 2+int(value>0)]
                    self.app.key(path,name,True)
                    self.app.key(path,name,False)
        if dx or dy:
            self.app.motion(dx,dy)
