"""BlueZ owns pairing and SDP only. Socket lifetime belongs to links.py."""
import logging
import queue
import re
from concurrent.futures import Future
from config import atomic
from pairing import Pairing
import time
from pathlib import Path
import dbus
import dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib

from sdp import record, HID_UUID

BZ = 'org.bluez'
PROFILE = BZ+'.Profile1'
PATH = '/org/pisense/HID'


class Profile(dbus.service.Object):
    @dbus.service.method(PROFILE, in_signature='', out_signature='')
    def Release(self):
        pass

    @dbus.service.method(PROFILE, in_signature='o', out_signature='')
    def RequestDisconnection(self, device):
        pass

    @dbus.service.method(PROFILE, in_signature='oha{sv}', out_signature='')
    def NewConnection(self, device, fd, props):
        import os
        os.close(fd.take())
        logging.error('Unexpected BlueZ socket. Check PSM ownership.')


AGENT = BZ+'.Agent1'
AGENT_PATH = '/org/pisense/Pairing'
ADAPTER = BZ+'.Adapter1'
DEVICE = BZ+'.Device1'
PROPS = 'org.freedesktop.DBus.Properties'
PEER = Path('/var/lib/pi-sense/peer')


class Rejected(dbus.DBusException):
    _dbus_error_name = 'org.bluez.Error.Rejected'


class Agent(dbus.service.Object):
    def __init__(self, radio):
        super().__init__(radio.bus, AGENT_PATH)
        self.radio = radio

    def ask(self, path, number, ok, fail, sender):
        r = self.radio
        if sender != r.owner or not path.startswith(r.adapter+'/dev_'):
            fail(Rejected('Unknown caller'))
            return
        info = r.properties(path).GetAll(DEVICE)
        r.session.ask(str(info['Address']),str(info.get('Alias','Phone')),number,
                      ok,lambda: fail(Rejected('Not approved')))

    @dbus.service.method(AGENT, in_signature='ou', out_signature='',
                         async_callbacks=('ok','fail'), sender_keyword='sender')
    def RequestConfirmation(self, device, passkey, ok, fail, sender=None):
        self.ask(device,f'{int(passkey):06d}',ok,fail,sender)

    @dbus.service.method(AGENT, in_signature='o', out_signature='',
                         async_callbacks=('ok','fail'), sender_keyword='sender')
    def RequestAuthorization(self, device, ok, fail, sender=None):
        self.ask(device,None,ok,fail,sender)

    @dbus.service.method(AGENT, in_signature='os', out_signature='', sender_keyword='sender')
    def AuthorizeService(self, device, uuid, sender=None):
        r = self.radio
        allowed = [r.path(mac) for mac in (r.peer,r.session.approved) if mac]
        if sender != r.owner or device not in allowed or uuid.lower()!=HID_UUID:
            raise Rejected('Service not approved')

    @dbus.service.method(AGENT, in_signature='', out_signature='', sender_keyword='sender')
    def Cancel(self, sender=None):
        if sender==self.radio.owner and self.radio.session.pending:
            self.radio.session.stop('cancelled')

    @dbus.service.method(AGENT, in_signature='', out_signature='', sender_keyword='sender')
    def Release(self, sender=None):
        if sender==self.radio.owner and self.radio.session.end:
            self.radio.session.stop('cancelled')


class Radio:
    def __init__(self, dual):
        self.dual = dual
        self.alias = 'Wireless Controller' if dual else 'Pi Sense'
        self.link = (None,None,0,'wait')
        self.error = 'Waiting for BlueZ'
        self.snapshot = dict(error=self.error)
        self.commands = queue.Queue(maxsize=8)

    def command(self, action, data):
        future = Future()
        self.commands.put_nowait((action,data,future))
        try:
            return future.result(timeout=8)
        except TimeoutError:
            future.cancel()
            raise ValueError('Bluetooth unavailable. Check service status.')

    def properties(self, path):
        return dbus.Interface(self.bus.get_object(BZ,path,introspect=False),PROPS)

    def path(self, mac):
        return self.adapter+'/dev_'+mac.replace(':','_')

    def publish_link(self, action):
        self.link = (self.address, self.peer if self.valid else None, self.link[2]+1, action)

    def select_peer(self, mac):
        info = self.properties(self.path(mac))
        dev = info.GetAll(DEVICE)
        if not (dev.get('Paired') and dev.get('Bonded',True)):
            raise ValueError('Phone is not bonded')
        info.Set(DEVICE,'Trusted',dbus.Boolean(True,variant_level=1))
        atomic(PEER, (mac+'\n').encode())
        self.peer, self.valid, self.name = mac, True, str(dev.get('Alias',mac))
        self.publish_link('connect')
        logging.info('Phone bound, starting HID connection')

    def adapter_policy(self):
        props = self.properties(self.adapter)
        values = props.GetAll(ADAPTER)
        opened = bool(self.session.end)
        # Closing discovery may implicitly clear Connectable. Read back before restoring.
        if not values['Powered']:
            props.Set(ADAPTER,'Powered',dbus.Boolean(True,variant_level=1))
            values = props.GetAll(ADAPTER)
        if values['Alias'] != self.alias:
            props.Set(ADAPTER,'Alias',dbus.String(self.alias,variant_level=1))
        if not opened:
            for key in ('Discoverable','Pairable'):
                if values[key]:
                    props.Set(ADAPTER,key,dbus.Boolean(False,variant_level=1))
        if not props.Get(ADAPTER,'Connectable'):
            props.Set(ADAPTER,'Connectable',dbus.Boolean(True,variant_level=1))
        if opened:
            for key in ('Pairable','Discoverable'):
                if not values[key]:
                    props.Set(ADAPTER,key,dbus.Boolean(True,variant_level=1))
        values = props.GetAll(ADAPTER)
        self.flags = {key.lower():bool(values[key]) for key in
                      ('Powered','Connectable','Pairable','Discoverable')}
        if not self.flags['connectable']:
            raise RuntimeError('Adapter is not connectable')

    def end_window(self):
        try:
            self.adapter_policy()
        finally:
            if self.registered:
                self.registered = False
                self.agents.UnregisterAgent(AGENT_PATH)

    def handle(self, action, data):
        session = self.session
        if action == 'pair/start':
            if session.end:
                raise ValueError('Pairing already active')
            session.start()
            try:
                self.agents.RegisterAgent(AGENT_PATH,'DisplayYesNo')
                self.registered = True
                self.agents.RequestDefaultAgent(AGENT_PATH)
                self.adapter_policy()
            except Exception:
                session.stop('failed')
                self.end_window()
                raise
        elif action == 'pair/confirm':
            session.confirm(data,self.peer)
            if not session.end:
                self.end_window()
        elif action == 'pair/cancel':
            if not session.end:
                raise ValueError('No active window')
            if session.approved:
                raise ValueError('Already approved')
            session.stop('cancelled')
            self.end_window()
        elif session.end:
            raise ValueError('Finish pairing first')
        elif action == 'bind':
            mac = data.get('address','').upper()
            if not re.fullmatch(r'(?:[0-9A-F]{2}:){5}[0-9A-F]{2}',mac):
                raise ValueError('Invalid phone address')
            if self.peer and mac!=self.peer and data.get('replace')!=self.peer:
                raise ValueError('Confirm replacement')
            self.select_peer(mac)
        elif action == 'forget':
            if not self.peer or data.get('address') != self.peer:
                raise ValueError('Confirm the current phone address')
            try:
                self.adapter_api.RemoveDevice(self.path(self.peer))
            except dbus.DBusException as e:
                if e.get_dbus_name()!='org.bluez.Error.DoesNotExist':
                    raise
            atomic(PEER,b'')
            self.peer, self.name, self.valid = None, '', False
            self.publish_link('wait')
        elif action in ('connect','disconnect') and self.valid:
            self.publish_link(action)
        else:
            raise ValueError('No bound phone or unsupported command')

    def refresh_peer(self):
        if not self.peer:
            return
        try:
            dev = self.properties(self.path(self.peer)).GetAll(DEVICE)
        except dbus.DBusException as e:
            if e.get_dbus_name() not in ('org.freedesktop.DBus.Error.UnknownObject',
                                         'org.freedesktop.DBus.Error.UnknownMethod',
                                         'org.freedesktop.DBus.Error.InvalidArgs'):
                raise
            dev = {}
        self.name = str(dev.get('Alias',self.peer))
        valid = bool(dev.get('Paired') and dev.get('Bonded',True) and dev.get('Trusted'))
        if valid != self.valid:
            self.valid = valid
            self.publish_link('connect')

    def update(self):
        self.snapshot = dict(**self.session.status(), **self.flags, alias=self.alias,
                             peer=self.peer, name=self.name, bonded=self.valid,
                             mode='dualsense' if self.dual else 'generic', error=self.error)

    def tick(self):
        try:
            now = time.monotonic()
            if self.session.end and now >= self.session.end:
                self.session.stop('timeout')
            mac = self.session.approved
            if mac:
                dev = self.properties(self.path(mac)).GetAll(DEVICE)
                if dev.get('Paired') and dev.get('Bonded',True):
                    self.select_peer(mac)
                    self.session.stop('bound')
            if self.registered and not self.session.end:
                self.end_window()
            if now >= self.check_at:
                self.adapter_policy()
                self.refresh_peer()
                self.check_at = now + 2
                self.error = ''
        except Exception as exc:
            if self.session.end:
                self.session.stop('failed')
            if self.error != str(exc):
                logging.error('Bluetooth state: %s',exc)
            self.error = str(exc)
        while not self.commands.empty():
            action, data, future = self.commands.get_nowait()
            if not future.set_running_or_notify_cancel():
                continue
            try:
                self.handle(action,data)
                self.update()
                future.set_result(self.snapshot)
            except Exception as exc:
                future.set_exception(ValueError(str(exc)))
        self.update()
        return True

    def run(self):
        DBusGMainLoop(set_as_default=True)
        while True:
            try:
                self.serve()
            except Exception as exc:
                self.error = str(exc)
                logging.error('BlueZ: %s', exc)
            finally:
                self.link = (None,None,self.link[2]+1,'wait')
                self.snapshot = dict(error=self.error or 'Waiting for BlueZ')
            time.sleep(3)

    def serve(self):
        bus = self.bus = dbus.SystemBus(private=True)
        source = None
        try:
            self.owner = bus.get_name_owner(BZ)
            manager = dbus.Interface(bus.get_object(BZ, '/'), 'org.freedesktop.DBus.ObjectManager')
            objects = manager.GetManagedObjects()
            self.adapter = next((p for p in objects if ADAPTER in objects[p]),None)
            if not self.adapter:
                raise RuntimeError('No Bluetooth adapter found')
            self.adapter_api = dbus.Interface(bus.get_object(BZ,self.adapter),ADAPTER)
            self.address = str(objects[self.adapter][ADAPTER]['Address'])
            self.session = Pairing()
            self.registered = False
            self.check_at = 0
            self.flags = {}
            self.valid, self.name = False, ''
            if not PEER.exists():
                old = Path('/etc/pi-sense/peer')
                atomic(PEER,old.read_bytes() if old.exists() else b'')
            self.peer = PEER.read_text().strip().upper() or None
            self.adapter_policy()
            self.publish_link('wait')
            self.refresh_peer()
            self.agents = dbus.Interface(bus.get_object(BZ,'/org/bluez'),BZ+'.AgentManager1')
            agent = Agent(self)
            profile = Profile(bus, PATH)
            pm = dbus.Interface(bus.get_object(BZ, '/org/bluez'), BZ+'.ProfileManager1')
            pm.RegisterProfile(PATH, HID_UUID, dbus.Dictionary({
                'Name':'Pi Sense', 'Role':'server', 'ServiceRecord':record(self.dual),
                'RequireAuthentication':dbus.Boolean(True)}, signature='sv'))
            loop = GLib.MainLoop()
            def changed(name, old, new):
                if old == self.owner:
                    loop.quit()
            def adapter_changed(interface, props, removed):
                if interface==ADAPTER:
                    self.check_at = 0
            bus.add_signal_receiver(changed, signal_name='NameOwnerChanged',
                                    dbus_interface='org.freedesktop.DBus', arg0=BZ)
            bus.add_signal_receiver(adapter_changed, signal_name='PropertiesChanged',
                                    path=self.adapter, dbus_interface=PROPS, bus_name=BZ)
            self.error = ''
            logging.info('SDP registered, mode=%s, bonded=%s', self.dual, self.valid)
            source = GLib.timeout_add(125,self.tick)
            loop.run()
            agent.remove_from_connection()
            profile.remove_from_connection()
        finally:
            if source is not None:
                GLib.source_remove(source)
            bus.close()
