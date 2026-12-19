"""Both authenticated Classic HID sockets must belong to the bonded peer."""
import logging
import math
import queue
import socket
import time

from engine import Hid, NEUTRAL

CTRL, INTR = 17, 19


def channel():
    sock = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_SEQPACKET, socket.BTPROTO_L2CAP)
    # SOL_BLUETOOTH, BT_SECURITY, BT_SECURITY_MEDIUM
    sock.setsockopt(274, 4, bytes([2, 0]))
    return sock


class Links:
    def __init__(self, selector, dual, radio, reset):
        self.selector, self.dual, self.radio, self.reset = selector, dual, radio, reset
        self.listeners = {}
        self.sockets = {}
        self.address = None
        self.peer = None
        self.hid = None
        self.partial = self.retry = self.last_report = 0
        self.generation = self.attempts = self.until = 0
        self.policy = None
        self.last_error = ''
        self.blocked = 0
        self.error = ''
        self.dialing = False
        self.results = queue.SimpleQueue()

    def close(self, sock):
        try:
            self.selector.unregister(sock)
        except (KeyError, ValueError):
            pass
        sock.close()

    def drop(self, restart=True):
        established = self.connected()
        for s in self.sockets.values():
            self.close(s)
        self.sockets.clear()
        self.hid = None
        self.reset()
        if established and restart:
            logging.info('HID disconnected, starting 60s retry window')
            self.begin(True)

    def begin(self, enabled):
        self.generation += 1
        self.dialing = False
        self.attempts = 0
        self.last_error = ''
        self.retry = time.monotonic()
        self.until = self.retry + 60 if enabled and self.peer else 0

    def status(self):
        return dict(connected=self.connected(), channels=sorted(self.sockets), hid_ready=len(self.listeners)==2,
                    retry_seconds=max(0, math.ceil(self.until-time.monotonic())),
                    attempts=self.attempts, last_error=self.error or self.last_error)

    def listen(self, port):
        s = channel()
        try:
            s.bind((self.address, port))
            s.listen(2)
            s.setblocking(False)
            self.selector.register(s, 1, lambda: self.incoming(s, port))
            self.listeners[port] = s
        except Exception:
            s.close()
            raise

    def incoming(self, server, port):
        try:
            s, remote = server.accept()
        except OSError:
            return
        if not self.peer or self.peer != remote[0] or port in self.sockets:
            s.close()
            return
        self.attach(s, port)

    def attach(self, s, port):
        s.setblocking(False)
        self.sockets[port] = s
        self.selector.register(s, 1, lambda: self.read(s, port))
        self.partial = time.monotonic()
        if not self.hid:
            self.hid = Hid(self.dual, self.address)
        if self.connected():
            self.begin(False)
            self.reset()
            self.send(NEUTRAL, time.monotonic_ns())
            if self.connected():
                logging.info("HID channels ready")

    def connected(self):
        return len(self.sockets) == 2

    def read(self, s, port):
        if self.sockets.get(port) != s:
            return
        try:
            data = s.recv(1024)
            if not data:
                self.drop()
            elif port == CTRL:
                reply = self.hid.control(data, self.state if self.connected() else NEUTRAL,
                                         time.monotonic_ns())
                if reply:
                    s.send(reply)
            elif data[0] == 0xa2:
                self.hid.receive_output(data[1:])
        except OSError:
            self.drop()

    def send(self, state, now):
        self.state = state
        if not self.connected() or self.hid.suspended:
            return False
        try:
            self.sockets[INTR].send(self.hid.packet(state, now))
            self.last_report = now
            return True
        except BlockingIOError:
            self.blocked += 1
            if now - self.last_report > 500_000_000:
                self.drop()
        except OSError:
            self.drop()
        return False

    def dial(self, address, peer, generation, until):
        pair = {}
        error = ''
        try:
            for port in (CTRL, INTR):
                remaining = until - time.monotonic()
                if remaining <= 0 or self.generation != generation:
                    raise TimeoutError('retry window expired')
                s = pair[port] = channel()
                s.settimeout(min(3, remaining))
                s.bind((address, 0))
                s.connect((peer, port))
        except OSError as exc:
            error = f'PSM {port}: {exc}'
            for s in pair.values():
                s.close()
            pair.clear()
        self.results.put((generation, pair, error, time.monotonic()))

    def maintain(self):
        from threading import Thread
        now = time.monotonic()
        policy = self.radio.link
        address, peer, _, action = policy
        if self.policy != policy:
            new_adapter = self.address != address
            self.policy = policy
            self.drop(restart=False)
            if new_adapter:
                for s in self.listeners.values():
                    self.close(s)
                self.listeners.clear()
                self.error = ''
            self.address, self.peer = address, peer
            self.begin(action == 'connect')
            now = time.monotonic()
        while not self.results.empty():
            generation, pair, error, completed = self.results.get()
            current = generation == self.generation
            if current:
                self.dialing = False
                if error:
                    self.last_error = error
                    logging.info('HID dial failed: %s', error)
            if current and completed <= self.until and not self.sockets:
                for port, s in pair.items():
                    self.attach(s, port)
            else:
                for s in pair.values():
                    s.close()
        if not address:
            return
        for port in (CTRL, INTR):
            if port not in self.listeners:
                try:
                    self.listen(port)
                    self.error = ''
                except OSError as e:
                    error = f'Cannot listen on PSM {port}: {e}'
                    if error != self.error:
                        self.error = error
                        logging.error(error)
                    return
        if len(self.sockets) == 1 and now-self.partial > 10:
            self.drop()
        if self.until and now >= self.until:
            self.until = 0
            logging.info('Retry window ended, listening for phone')
        if peer and not self.sockets and self.retry <= now < self.until and not self.dialing:
            self.dialing = True
            self.retry = now + (3, 5, 10)[min(self.attempts, 2)]
            self.attempts += 1
            logging.info('HID dial attempt %d', self.attempts)
            Thread(target=self.dial, args=(address,peer,self.generation,self.until), daemon=True).start()
