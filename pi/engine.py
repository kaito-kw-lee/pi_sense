"""Single-owner state machine. All times are monotonic nanoseconds."""
import ctypes as c
import os
from pathlib import Path

HERE = Path(__file__).resolve().parent
NATIVE = HERE / 'libpi_sense.so'
if not NATIVE.exists():
    NATIVE = HERE.parent / 'core' / 'target' / 'release' / (
        'pi_sense.dll' if os.name == 'nt' else 'libpi_sense.so')
lib = c.CDLL(str(NATIVE))
U = c.c_ubyte
MS = 1_000_000
FIRST_COUNT = 0x80  # Curve flag shared with core/src/lib.rs
ACTIONS = ('SQUARE CROSS CIRCLE TRIANGLE L1 R1 L2 R2 CREATE OPTIONS L3 R3 PS TOUCH MUTE '
           'UP RIGHT DOWN LEFT LS_UP LS_RIGHT LS_DOWN LS_LEFT RS_UP RS_RIGHT RS_DOWN RS_LEFT').split()


class Vector(c.Structure):
    _fields_ = [('x', c.c_double), ('y', c.c_double)]


class State(c.Structure):
    _fields_ = [('axes', U*4), ('triggers', U*2), ('hat', U), ('reserved', U),
                ('buttons', c.c_uint32)]

    def snapshot(self):
        return dict(axes=list(self.axes), triggers=list(self.triggers), hat=self.hat,
                    buttons=[a for i, a in enumerate(ACTIONS[:15]) if self.buttons & (1 << i)])


lib.mouse.argtypes = [c.c_int, c.c_int, c.c_double, c.c_double, U, U, U]
lib.mouse.restype = Vector
lib.gamepad.argtypes = [c.c_uint, Vector, U, U, U, U]
lib.gamepad.restype = State
lib.report.argtypes = [State, c.POINTER(U)]
lib.report.restype = c.c_size_t
NEUTRAL = lib.gamepad(0, Vector(), 0, 128, 255, 255)


class Engine:
    def __init__(self, config, now):
        self.cfg = config
        self.instant = config.get('instant_return', False)
        self.curve = ['none', 'axis', 'radial'].index(config['mode'])
        if config.get('first_count', False):
            self.curve |= FIRST_COUNT
        self.bits = {key: 1 << ACTIONS.index(action) for key, action in config['bindings'].items()}
        self.held = {}
        self.pending = {}
        self.movement = Vector()
        self.moved = False
        self.dx = self.dy = 0
        self.due = None
        self.period = config['tick_ms'] * MS
        self.next_tick = now
        self.state = NEUTRAL

    def key(self, device, key, down):
        token = (device, key)
        if down and key in self.bits and token not in self.held:
            self.held[token] = self.pending[token] = self.bits[key]
        elif not down:
            self.held.pop(token, None)

    def move(self, dx, dy, now):
        if (dx or dy) and self.cfg['stick'] != 'off':
            self.moved = True
            self.dx += dx
            self.dy += dy
            # A fresh sample cancels the pending neutral report for this tick.
            self.due = None if self.instant else now + self.cfg['return_ms'] * MS

    def remove(self, device, mouse=False):
        for table in (self.pending, self.held):
            for token in list(table):
                if token[0] == device:
                    del table[token]
        if mouse:
            self.clear_motion()
        self.next_tick = 0

    def clear_motion(self):
        self.due = None
        self.moved = False
        self.dx = self.dy = 0
        self.movement = Vector()

    def deadline(self):
        return min(self.next_tick, self.due) if self.due is not None else self.next_tick

    def poll(self, now):
        cfg = self.cfg
        tick = now >= self.next_tick
        if self.due is not None and now >= self.due:
            self.clear_motion()
        elif not tick:
            return None
        elif self.dx or self.dy:
            self.movement = lib.mouse(
                self.dx, self.dy, cfg['sx'] * (-1 if cfg['invert_x'] else 1),
                cfg['sy'] * (-1 if cfg['invert_y'] else 1), cfg['deadzone'],
                self.curve, cfg['tick_ms'])
        elif self.moved:
            self.clear_motion()
        if tick:
            self.next_tick += ((now - self.next_tick)//self.period + 1)*self.period
            if self.instant and (self.dx or self.dy):
                self.due = self.next_tick
            self.dx = self.dy = 0
            self.moved = False
        mask = 0
        for table in (self.held, self.pending):
            for bit in table.values():
                mask |= bit
        self.pending.clear()
        self.state = lib.gamepad(mask, self.movement, ['off','left','right'].index(cfg['stick']),
                                 cfg['strength'], cfg['l2'], cfg['r2'])
        return self.state


class Hid:
    def __init__(self):
        self.idle = 0
        self.suspended = False

    def packet(self, state):
        buf = (U*11)()
        length = lib.report(state, buf)
        return bytes(buf[:length])

    def control(self, msg, state):
        op, param = msg[0] >> 4, msg[0] & 15
        if op == 1:
            if param == 5:
                raise ConnectionAbortedError('virtual cable unplug')
            if param in (3, 4):
                self.suspended = param == 3
            return None
        if op == 4 and len(msg) >= 2:
            kind, rid = param & 3, msg[1]
            if kind != 1 or rid != 1:
                return bytes([2])
            data = self.packet(state)[1:]
            if param & 8:
                if len(msg) < 4:
                    return bytes([4])
                data = data[:int.from_bytes(msg[2:4], 'little')]
            return bytes([0xa0 | kind]) + data
        if op == 5:
            return bytes([2])
        if op == 6:
            return bytes([0xa0,1])
        if op == 7:
            return bytes([0 if param == 1 else 3])
        if op == 8:
            return bytes([0xa0,self.idle])
        if op == 9 and len(msg) == 2:
            self.idle = msg[1]
            return bytes([0])
        return bytes([3])
