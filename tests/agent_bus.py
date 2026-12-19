"""Run with dbus-run-session -- python3 -B tests/agent_bus.py on the Pi.
All calls go to a private session bus. No access to org.bluez on the system bus.
"""
from pathlib import Path
import sys
import threading
from types import SimpleNamespace
from unittest.mock import Mock
import os

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pi'))
from blue import Agent, AGENT, AGENT_PATH, Pairing, DBusGMainLoop, GLib, dbus, Radio

if not os.getenv('DBUS_SESSION_BUS_ADDRESS'):
    raise SystemExit('Start via dbus-run-session')

DBusGMainLoop(set_as_default=True)
owner = dbus.SessionBus(private=True)
caller = dbus.SessionBus(private=True)
radio=Radio(False)
radio.bus=owner
radio.adapter='/org/bluez/hci0'
radio.owner=caller.get_unique_name()
radio.session=Pairing()
radio.peer=None
device=radio.path('01:23:45:67:89:AB')
info=Mock()
info.GetAll.return_value={'Address':'01:23:45:67:89:AB','Alias':'Test phone'}
radio.properties=lambda path:info
agent=Agent(radio)
proxy=dbus.Interface(caller.get_object(owner.get_unique_name(),AGENT_PATH,introspect=False),AGENT)
loop=GLib.MainLoop()
results=[]


def decide():
    pending=radio.session.pending
    if not pending:
        return True
    number=pending['number']
    results.append(number)
    radio.session.confirm(dict(id=pending['id'],accept=number is not None),None)
    return False


def approve_then_reject():
    try:
        radio.session.start()
        GLib.timeout_add(25,decide)
        proxy.RequestConfirmation(dbus.ObjectPath(device),dbus.UInt32(123),timeout=3)
        assert radio.session.approved=='01:23:45:67:89:AB'
        radio.session.stop('bound')
        radio.session.start()
        GLib.timeout_add(25,decide)
        try:
            proxy.RequestAuthorization(dbus.ObjectPath(device),timeout=3)
        except dbus.DBusException as exc:
            assert exc.get_dbus_name()=='org.bluez.Error.Rejected'
            results.append('rejected')
    finally:
        GLib.idle_add(loop.quit)


threading.Thread(target=approve_then_reject,daemon=True).start()
GLib.timeout_add_seconds(9,loop.quit)
loop.run()
assert results==['000123',None,'rejected'], results
print('Agent1: numeric confirmation and no-code rejection OK')
