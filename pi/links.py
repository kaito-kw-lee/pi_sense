"""Both authenticated Classic HID sockets must belong to the bonded peer."""
import logging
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

    def drop(self):
        for s in self.sockets.values():
            self.close(s)
        self.sockets.clear()
        self.hid = None
        self.retry = time.monotonic()+5
        self.reset()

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
            self.reset()
            self.send(NEUTRAL, time.monotonic_ns())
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

    def dial(self, address, peer):
        pair = {}
        try:
            for port in (CTRL, INTR):
                s = pair[port] = channel()
                s.settimeout(3)
                s.bind((address, 0))
                s.connect((peer, port))
        except OSError:
            for s in pair.values():
                s.close()
            pair.clear()
        self.results.put((address, peer, pair))

    def maintain(self):
        from threading import Thread
        now = time.monotonic()
        address, peer = self.radio.link
        if self.address != address or self.peer != peer:
            self.drop()
            for s in self.listeners.values():
                self.close(s)
            self.listeners.clear()
            self.address, self.peer = address, peer
        if not self.results.empty():
            src, dst, pair = self.results.get()
            self.dialing = False
            self.retry = now+15
            accept = (src,dst) == (address,peer) and not self.sockets
            for port, s in pair.items():
                if accept:
                    self.attach(s,port)
                else:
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
        if peer and not self.sockets and now >= self.retry and not self.dialing:
            self.dialing = True
            Thread(target=self.dial, args=(address,peer), daemon=True).start()
