import copy
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET
import zlib

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT/'pi'),str(ROOT/'scripts')]
from api import Access
from config import Store, DEFAULT, validate, unique
from engine import Hid, Engine, MS, NEUTRAL
from sdp import record
from bluetooth import render


class Transforms(unittest.TestCase):
    @unittest.skipUnless((ROOT/'desktop').is_dir(), 'Pi-only install archive excludes desktop assets')
    def test_zenless_preset(self):
        preset = json.loads((ROOT/'desktop/Presets/ZenlessZoneZero.json').read_text(encoding='utf8'),
                            object_pairs_hook=unique)
        profile = dict(preset['Settings'], schema=1, name=preset['Name'], keyboard='', pointer='')
        keys = set(DEFAULT['bindings']) | {'KEY_Q', 'KEY_F', 'KEY_LEFTCTRL', 'KEY_LEFTALT'}
        validate(profile, keys)
        for key, action in [('BTN_LEFT','SQUARE'), ('KEY_E','TRIANGLE'), ('KEY_R','CIRCLE'),
                            ('BTN_RIGHT','CROSS'), ('KEY_LEFTSHIFT','CROSS'), ('KEY_F','CROSS'),
                            ('KEY_C','L1'), ('KEY_SPACE','R1'), ('BTN_MIDDLE','R3')]:
            with self.subTest(key=key):
                engine = Engine(profile,0)
                engine.key(1,key,True)
                self.assertEqual(engine.poll(0).snapshot()['buttons'], [action])
        engine = Engine(profile,0)
        engine.key(1,'KEY_Q',True)
        engine.key(1,'KEY_W',True)
        state = engine.poll(0)
        self.assertEqual(list(state.triggers), [0,255])
        self.assertEqual(list(state.axes[:2]), [128,0])

    def test_timer_and_key(self):
        e=Engine(dict(DEFAULT,instant_return=False,first_count=False),0)
        e.key(1,'KEY_W',True)
        e.poll(0)
        e.move(1,0,MS)
        self.assertIsNone(e.poll(2*MS))
        self.assertEqual(list(e.poll(4*MS).axes),[128,0,148,128])
        self.assertEqual(e.poll(8*MS).axes[2],148)
        self.assertEqual(e.deadline(),9*MS)
        self.assertEqual(list(e.poll(9*MS).axes),[128,0,128,128])
        self.assertEqual(e.deadline(),12*MS)

    def test_refresh_and_cancellation(self):
        e=Engine(dict(DEFAULT,instant_return=False,first_count=False),0)
        e.move(4,-1,0)
        e.poll(0)
        e.move(-1,0,8*MS)
        self.assertEqual(e.poll(8*MS).axes[2],108)
        e.move(1,0,10*MS)
        e.move(-1,0,11*MS)
        self.assertEqual(e.poll(12*MS).axes[2],128)
        self.assertIsNone(e.due)

    def test_instant_stop_and_reversal(self):
        for tick in (2,4,8):
            period=tick*MS
            e=Engine(dict(DEFAULT,tick_ms=tick,sx=100),0)
            e.key(1,'KEY_W',True)
            e.poll(0)
            e.move(500,0,MS)
            self.assertIsNone(e.poll(MS))
            self.assertEqual(list(e.poll(period).axes),[128,0,255,128])
            self.assertEqual(e.deadline(),2*period)
            e.move(-500,0,period+MS)
            self.assertEqual(e.poll(2*period).axes[2],0)
            self.assertEqual(list(e.poll(3*period).axes),[128,0,128,128])
            self.assertIsNone(e.due)
            e.move(3,0,3*period+MS)
            e.move(-3,0,3*period+MS)
            self.assertEqual(e.poll(4*period).axes[2],128)
            self.assertIsNone(e.due)

    def test_sustained_mouse_matches_full_stick_key(self):
        for tick in (2,4,8):
            cfg=dict(DEFAULT,tick_ms=tick,sx=100,bindings={'KEY_F':'RS_RIGHT'})
            mouse,key=Engine(cfg,0),Engine(cfg,0)
            key.key(1,'KEY_F',True)
            for n in range(100):
                now=n*tick*MS
                mouse.move(5,0,now)
                self.assertEqual(list(mouse.poll(now).axes),list(key.poll(now).axes))
            self.assertEqual(mouse.poll(100*tick*MS).axes[2],128)

    def test_independent_mouse_options(self):
        for first in (False,True):
            for instant in (False,True):
                e=Engine(dict(DEFAULT,first_count=first,instant_return=instant,invert_y=True),0)
                e.poll(0)
                e.move(0,1,MS)
                y=105 if first else 108
                self.assertEqual(e.poll(4*MS).axes[3],y)
                self.assertEqual(e.poll(8*MS).axes[3],128 if instant else y)

    def test_125hz_mouse_with_4ms_reports(self):
        for instant in (True,False):
            e=Engine(dict(DEFAULT,instant_return=instant,return_ms=10),0)
            for t in range(0,80,8):
                e.move(1,0,t*MS)
                self.assertEqual(e.poll(t*MS).axes[2],151)
                self.assertEqual(e.poll((t+4)*MS).axes[2],128 if instant else 151)

    def test_tap_and_shared_bindings(self):
        e=Engine(dict(DEFAULT,bindings={'KEY_A':'CROSS','WHEEL_UP':'CROSS'}),0)
        e.key(1,'WHEEL_UP',True)
        e.key(1,'WHEEL_UP',False)
        self.assertEqual(e.poll(0).buttons,2)
        self.assertEqual(e.poll(4*MS).buttons,0)
        for k in (1,2):
            e.key(k,'KEY_A',True)
        e.remove(1)
        self.assertEqual(e.poll(8*MS).buttons,2)
        e.remove(2)
        self.assertEqual(e.poll(9*MS).buttons,0)

    def test_unplug(self):
        e=Engine(DEFAULT,0)
        e.move(5,4,0)
        e.key(1,'BTN_RIGHT',True)
        e.key(2,'KEY_SPACE',True)
        self.assertEqual(e.poll(0).triggers[0],255)
        e.remove(1,True)
        state=e.poll(MS)
        self.assertEqual(list(state.axes),[128]*4)
        self.assertEqual(state.buttons,2)


class Protocol(unittest.TestCase):
    def test_handshake(self):
        hid=Hid(True,'01:02:03:04:05:06')
        self.assertEqual(len(hid.packet(NEUTRAL,0)),11)
        for rid,size in [(9,20),(32,64),(5,41)]:
            result=hid.control(bytes([0x43,rid]),NEUTRAL,0)
            self.assertEqual(result[:2],bytes([0xa3,rid]))
            self.assertEqual(len(result),size+1)
            self.assertEqual(zlib.crc32(result[:-4]),int.from_bytes(result[-4:],'little'))
            if rid==9:
                self.assertEqual(result[2:8],bytes([6,5,4,3,2,1]))
        data=hid.packet(NEUTRAL,4*MS)
        self.assertEqual(len(data),79)
        self.assertEqual(data[1],49)
        self.assertEqual(data[10],8)
        self.assertEqual(zlib.crc32(data[:-4]),int.from_bytes(data[-4:],'little'))
        self.assertEqual(hid.control(bytes([0x43,0xff]),NEUTRAL,0),bytes([2]))
        self.assertEqual(hid.control(bytes([0x60]),NEUTRAL,0),bytes([0xa0,1]))
        self.assertEqual(len(hid.control(bytes([0x4b,5,8,0]),NEUTRAL,0)),9)
        self.assertEqual(hid.control(bytes([0x52,49]),NEUTRAL,0),bytes([2]))
        output=bytes([0xa2,49])+bytes(73)
        output+=zlib.crc32(output).to_bytes(4,'little')
        self.assertEqual(hid.control(bytes([0x52])+output[1:],NEUTRAL,0),bytes([0]))

    def test_sdp_lengths(self):
        for dual in [False,True]:
            root=ET.fromstring(record(dual))
            data=bytes.fromhex(root.find('.//text[@encoding="hex"]').attrib['value'])
            lengths={}
            pos=0
            while pos<len(data):
                tag=data[pos]
                n=[0,1,2,4][tag&3]
                val=int.from_bytes(data[pos+1:pos+1+n],'little')
                pos+=n+1
                if tag==0x85: rid=val
                if tag==0x75: size=val
                if tag==0x95: count=val
                if tag in (0x81,0x91,0xb1):
                    key=(rid,tag)
                    lengths[key]=lengths.get(key,0)+size*count
            self.assertEqual(lengths[(1,0x81)],72)
            if dual:
                for rid,n in [(5,41),(9,20),(32,64)]:
                    self.assertEqual(lengths[(rid,0xb1)],8*(n-1))
                self.assertEqual(lengths[(49,0x81)],77*8)
                self.assertEqual(lengths[(49,0x91)],77*8)

    def test_bluez_config(self):
        txt=render('[General]\nClass = 0\n[Policy]\nAutoEnable=true','dualsense')
        self.assertIn('054c:0ce6',txt)
        self.assertEqual(txt.count('Class ='),1)
        self.assertIn('AutoEnable=true',txt)


class Persistence(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir=Path(tmp.name)
        self.keys = set(DEFAULT['bindings'])
        self.store=Store(self.dir,self.keys)

    def test_validation(self):
        for key,v in [('tick_ms',3),('sx',float('nan')),('l2',0),('schema',True),
                      ('first_count',1),('instant_return','false'),
                      ('bindings',{'KEY_A':'OTHER'}),('name','')]:
            with self.assertRaises(ValueError):
                validate(dict(DEFAULT,**{key:v}),self.keys)
        with self.assertRaises(ValueError):
            json.loads('{"x":1,"x":2}',object_pairs_hook=unique)
        validate(dict(DEFAULT,tick_ms=8),self.keys)
        with self.assertRaises(ValueError):
            validate(dict(DEFAULT,tick_ms=8,instant_return=False),self.keys)

    def test_legacy_mouse_profile(self):
        old=DEFAULT.copy()
        del old['instant_return']
        with self.assertRaises(ValueError):
            validate(old,self.keys)
        del old['first_count']
        self.store.save(self.store.path,dict(revision=7,profile=old))
        loaded=Store(self.dir,self.keys).current
        self.assertEqual(loaded['revision'],7)
        self.assertEqual(loaded['profile'],dict(DEFAULT,instant_return=False,first_count=False))

    def test_restore_and_cold_boot(self):
        old=self.store.current
        for rev in (0,1):
            self.store.commit(dict(revision=rev,profile=dict(DEFAULT,sx=10+rev)),lambda _:None)
        with self.assertRaises(ValueError):
            self.store.commit(old,lambda _:None)
        self.assertEqual(Store(self.dir,self.keys).current['profile']['sx'],11)
        self.store.commit(dict(revision=2),lambda _:None,True)
        self.assertEqual(Store(self.dir,self.keys).current['profile']['sx'],10)
        self.store.path.write_bytes(b'broken')
        with self.assertLogs(level='ERROR'):
            self.assertEqual(Store(self.dir,self.keys).current['profile']['sx'],11)
            self.store.backup.write_bytes(b'broken')
            self.assertEqual(Store(self.dir,self.keys).current['revision'],0)

    def test_failed_apply(self):
        with self.assertRaises(RuntimeError):
            self.store.commit(self.store.current,lambda _: (_ for _ in ()).throw(RuntimeError()))
        self.assertEqual(Store(self.dir,self.keys).current['revision'],0)

    def test_access(self):
        a=Access(self.dir)
        a.code.write_text('challenge')
        with self.assertRaises(PermissionError):
            a.enroll('wrong')
        token=a.enroll('challenge')['token']
        with self.assertRaises(PermissionError):
            a.enroll('challenge')
        self.assertTrue(a.authorized('Bearer '+token))
        self.assertFalse(a.authorized('Bearer bad'))
