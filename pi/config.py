"""Versioned, atomic configuration storage. No remote file paths."""
import hashlib
import json
import logging
import math
import os
from pathlib import Path
import tempfile
import threading

from engine import ACTIONS

DEFAULT = json.loads(Path(__file__).with_name('default.json').read_text(encoding='utf8'))


def validate(cfg, keys):
    if isinstance(cfg,dict) and not ('instant_return' in cfg or 'first_count' in cfg):
        # Original schema 1 profiles used timed return and skipped the first count.
        cfg = dict(cfg, instant_return=False, first_count=False)
    if not isinstance(cfg,dict) or set(cfg) != set(DEFAULT):
        raise ValueError('Unexpected or missing profile fields')
    for name in ('instant_return','first_count'):
        if type(cfg[name]) is not bool:
            raise ValueError(name)
    for name in ('name','keyboard','pointer'):
        if not isinstance(cfg[name],str) or len(cfg[name]) > (64 if name=='name' else 512):
            raise ValueError(name)
    if not cfg['name'].strip():
        raise ValueError('name')
    for name,lo,hi in [('schema',1,1),('return_ms',5,10),('deadzone',0,127),
                       ('strength',1,128),('l2',1,255),('r2',1,255),('tick_ms',2,8)]:
        if type(cfg[name]) is not int or not lo <= cfg[name] <= hi:
            raise ValueError(name)
    if cfg['tick_ms'] not in (2,4,8) or (not cfg['instant_return'] and cfg['return_ms'] <= cfg['tick_ms']):
        raise ValueError('return_ms must exceed tick_ms')
    if cfg['stick'] not in ('left','right','off') or cfg['mode'] not in ('none','axis','radial'):
        raise ValueError('stick or mode')
    for axis in ('x','y'):
        s = cfg['s'+axis]
        if type(s) not in (int,float) or not 0.01 <= s <= 100 or not math.isfinite(s):
            raise ValueError('s'+axis)
        if type(cfg['invert_'+axis]) is not bool:
            raise ValueError('invert_'+axis)
    bindings = cfg['bindings']
    if not isinstance(bindings,dict) or len(bindings)>512:
        raise ValueError('bindings')
    for k,v in bindings.items():
        if k not in keys or v not in ACTIONS:
            raise ValueError('Invalid binding: '+k[:48])
    return cfg


def unique(pairs):
    data = dict(pairs)
    if len(data) != len(pairs):
        raise ValueError('Duplicate JSON key')
    return data


def encode(data):
    return json.dumps(data,sort_keys=True,allow_nan=False,ensure_ascii=False).encode()


def atomic(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent,delete=False) as stream:
        temp = Path(stream.name)
        try:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
            stream.close()
            os.replace(temp, path)
            if os.name == 'posix':
                fd = os.open(path.parent,os.O_RDONLY | os.O_DIRECTORY)
                try:
                    os.fsync(fd)
                finally:
                    os.close(fd)
        finally:
            stream.close()
            temp.unlink(missing_ok=True)


class Store:
    def __init__(self, root, keys):
        self.path, self.backup = root/'active.json', root/'previous.json'
        self.keys = set(keys)
        self.lock = threading.Lock()
        self.source = 'default'
        self.current = dict(revision=0,profile=validate(DEFAULT,self.keys))
        for f in (self.path,self.backup):
            if f.exists():
                try:
                    self.current = self.read(f)
                    self.source = f.name
                    break
                except (ValueError,KeyError,TypeError,RecursionError,OSError) as e:
                    logging.error('Bad profile %s: %s',f,e)
        logging.info('Active profile %s rev %d',self.source,self.current['revision'])

    def read(self, path):
        data = json.loads(path.read_bytes(),object_pairs_hook=unique)
        if not isinstance(data,dict) or data.pop('digest','')!=hashlib.sha256(encode(data)).hexdigest():
            raise ValueError('Checksum mismatch')
        if type(data['revision']) is not int or data['revision'] < 0:
            raise ValueError('revision')
        data['profile'] = validate(data['profile'],self.keys)
        return data

    @staticmethod
    def save(path,data):
        atomic(path, encode(dict(data,digest=hashlib.sha256(encode(data)).hexdigest())))

    def commit(self, data, apply, restore=False):
        with self.lock:
            old = self.current
            if data.get('revision') != old['revision']:
                raise ValueError('Revision conflict. Reload Pi.')
            cfg = self.read(self.backup)['profile'] if restore else validate(data.get('profile'),self.keys)
            new = dict(revision=old['revision']+1,profile=cfg)
            self.save(self.backup,old)
            try:
                self.save(self.path,new)
                apply(new)
            except Exception:
                self.save(self.path,old)
                raise
            self.current = new
            self.source = self.path.name
            return new
