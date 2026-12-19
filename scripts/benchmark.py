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


def run(tick, interval, seconds):
    # Reserve a full input sampling interval before expiry.
    delay = max(8, tick+2, interval+2)
    cfg = dict(DEFAULT,tick_ms=tick,return_ms=delay)
    h = Hid(True,'00:00:00:00:00:01')
    h.extended = True
    a,b=socket.socketpair(socket.AF_UNIX,socket.SOCK_DGRAM)
    with a,b,selectors.SelectSelector() as sel:
        sel.register(b,1)
        stats = Metrics()
        start = time.monotonic_ns()
        e = Engine(cfg,start)
        move = start
        sent = 0
        while (now:=time.monotonic_ns()) < start+seconds*1_000_000_000:
            sleep = min(move,e.deadline())-now
            for _,_ in sel.select(max(0,sleep/1e9)):
                assert len(b.recv(128))==79
            now = time.monotonic_ns()
            if now>=move:
                if ((now-start)//(100*MS))%2==0:
                    e.move(1,0,now)
                    stats.first = stats.first or now
                    stats.movement = now
                move+=((now-move)//(interval*MS)+1)*interval*MS
            expired = e.due is not None and now>=e.due
            if now>=e.next_tick+e.period:
                stats.missed+=(now-e.next_tick)//e.period
            state=e.poll(now)
            if state is not None:
                a.send(h.packet(state,now))
                stats.sent(time.monotonic_ns(),expired)
                sent+=1
        return dict(tick_ms=tick,mouse_hz=1000//interval,return_ms=delay,
                    packets=sent,seconds=seconds,stats=stats.stats())


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--seconds',type=int,default=3)
    args=parser.parse_args()
    for tick in (2,4,8):
        for interval in (1,8):
            print(json.dumps(run(tick,interval,args.seconds)),flush=True)
