"""BlueZ owns pairing and SDP only. Socket lifetime belongs to links.py."""
import logging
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


class Radio:
    link = (None, None)
    error = 'Waiting for BlueZ'

    def __init__(self, dual):
        self.dual = dual

    def run(self):
        DBusGMainLoop(set_as_default=True)
        while True:
            try:
                self.serve()
            except Exception as exc:
                self.error = str(exc)
                logging.error('BlueZ: %s', exc)
            finally:
                self.link = (None, None)
            time.sleep(3)

    def serve(self):
        bus = dbus.SystemBus(private=True)
        try:
            manager = dbus.Interface(bus.get_object(BZ, '/'), 'org.freedesktop.DBus.ObjectManager')
            objects = manager.GetManagedObjects()
            adapter = next((p for p in objects if BZ+'.Adapter1' in objects[p]), None)
            if adapter is None:
                raise RuntimeError('No Bluetooth adapter found')
            props = dbus.Interface(bus.get_object(BZ, adapter), 'org.freedesktop.DBus.Properties')
            props.Set(BZ+'.Adapter1', 'Powered', dbus.Boolean(True))
            address = str(props.Get(BZ+'.Adapter1', 'Address'))
            peerfile = Path('/etc/pi-sense/peer')
            peer = peerfile.read_text().strip() if peerfile.exists() else None
            if peer:
                info = objects.get(adapter+'/dev_'+peer.replace(':','_'), {}).get(BZ+'.Device1', {})
                if not info.get('Paired'):
                    logging.warning('Stored peer is not bonded. Bind phone again.')
                    peer = None
            profile = Profile(bus, PATH)
            pm = dbus.Interface(bus.get_object(BZ, '/org/bluez'), BZ+'.ProfileManager1')
            pm.RegisterProfile(PATH, HID_UUID, dbus.Dictionary({
                'Name':'Pi Sense', 'Role':'server', 'ServiceRecord':record(self.dual),
                'RequireAuthentication':dbus.Boolean(True)}, signature='sv'))
            loop = GLib.MainLoop()
            owner = bus.get_name_owner(BZ)
            def changed(name, old, new):
                if old == owner:
                    loop.quit()
            bus.add_signal_receiver(changed, signal_name='NameOwnerChanged',
                                    dbus_interface='org.freedesktop.DBus', arg0=BZ)
            self.link = (address, peer)
            self.error = ''
            logging.info('SDP registered, mode=%s, bonded=%s', self.dual, bool(peer))
            loop.run()
            profile.remove_from_connection()
        finally:
            bus.close()
