"""Exercise the actual Rust/ctypes and select loop using a synthetic mouse and a local packet socket."""
import argparse
import json
import selectors
import socket
import sys
import time
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pi'))
from config import DEFAULT
from engine import Engine,Hid,MS
from main import Metrics


def packet_pair():
    if sys.platform != 'win32':
        return socket.socketpair(socket.AF_UNIX,socket.SOCK_DGRAM)
    # Windows smoke tests use loopback UDP to preserve packet boundaries.
    a = socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
    b = socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
    b.bind(('127.0.0.1',0))
    a.connect(b.getsockname())
    return a,b


def run(tick, interval, seconds, instant=False):
    # Reserve a full input sampling interval before expiry.
    delay = max(8, tick+2, interval+2)
    cfg = dict(DEFAULT,tick_ms=tick,return_ms=delay,instant_return=instant)
    h = Hid(True,'00:00:00:00:00:01')
    h.extended = True
    a,b=packet_pair()
    with a,b,selectors.SelectSelector() as sel:
        sel.register(b,1)
        stats = Metrics()
        start = time.monotonic_ns()
        e = Engine(cfg,start)
        move = start
        sent = 0
        moving_reports = neutral_while_moving = 0
        active_window = None
        while (now:=time.monotonic_ns()) < start+seconds*1_000_000_000:
            sleep = min(move,e.deadline())-now
            for _,_ in sel.select(max(0,sleep/1e9)):
                assert len(b.recv(128))==79
            now = time.monotonic_ns()
            window = (now-start)//(100*MS)
            if now>=move:
                if window%2==0:
                    active_window = window
                    e.move(1,0,now)
                    stats.first = stats.first or now
                    stats.movement = now
                move+=((now-move)//(interval*MS)+1)*interval*MS
            expired = e.due is not None and now>=e.due
            if now>=e.next_tick+e.period:
                stats.missed+=(now-e.next_tick)//e.period
            state=e.poll(now)
            if state is not None:
                if window == active_window:
                    moving_reports += 1
                    if state.axes[2] == 128:
                        neutral_while_moving += 1
                a.send(h.packet(state,now))
                stats.sent(time.monotonic_ns(),expired)
                sent+=1
        return dict(tick_ms=tick,mouse_hz=1000//interval,return_ms=None if instant else delay,
                    instant_return=instant,moving_reports=moving_reports,neutral_while_moving=neutral_while_moving,
                    packets=sent,seconds=seconds,stats=stats.stats())


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--seconds',type=int,default=3)
    parser.add_argument('--instant',action='store_true',help='Return to neutral on the first idle tick')
    args=parser.parse_args()
    for tick in (2,4,8):
        for interval in (1,8):
            print(json.dumps(run(tick,interval,args.seconds,args.instant)),flush=True)
