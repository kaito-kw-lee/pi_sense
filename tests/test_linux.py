"""Exercise Linux-specific paths without opening or grabbing a real keyboard."""
from pathlib import Path
import sys
import time
import unittest

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pi'))


@unittest.skipUnless(sys.platform.startswith('linux'), 'evdev requires Linux')
class LinuxInput(unittest.TestCase):
    def test_combo_receiver(self):
        import inputs
        from config import DEFAULT,validate
        from main import App
        from types import SimpleNamespace
        from engine import MS
        from evdev import ecodes as ec
        app=App(SimpleNamespace(current={'revision':0,'profile':validate(DEFAULT,set(inputs.KEYS))}),True)
        usb=inputs.Inputs(None,app)
        roles=['keyboard','pointer']
        usb.frame('combo',roles,[(ec.EV_KEY,ec.KEY_W,1),(ec.EV_KEY,ec.BTN_LEFT,1),
                                 (ec.EV_REL,ec.REL_X,1),(ec.EV_REL,ec.REL_Y,0)])
        now=time.monotonic_ns()
        state=app.engine.poll(now)
        self.assertEqual(list(state.axes),[128,0,151,128])
        self.assertEqual(list(state.triggers),[0,255])
        usb.frame('combo',roles,[(ec.EV_KEY,ec.KEY_W,0),(ec.EV_KEY,ec.BTN_LEFT,0)])
        state=app.engine.poll(now+10*MS)
        self.assertEqual(list(state.axes),[128]*4)
        self.assertEqual(state.buttons,0)

    def test_wheel_frame(self):
        import inputs
        from config import DEFAULT
        from main import App
        from types import SimpleNamespace
        from engine import MS
        from evdev import ecodes as ec
        cfg=dict(DEFAULT,bindings={'WHEEL_RIGHT':'CREATE'})
        app=App(SimpleNamespace(current={'revision':0,'profile':cfg}),False)
        inputs.Inputs(None,app).frame('usb',['pointer'],[(ec.EV_REL,ec.REL_HWHEEL,1)])
        now=time.monotonic_ns()
        self.assertEqual(app.engine.poll(now).buttons,1<<8)
        self.assertEqual(app.engine.poll(now+5*MS).buttons,0)
