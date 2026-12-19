"""Pairing session, owned by the BlueZ thread. No implicit confirmations."""
import math
import secrets
import time


class Pairing:
    def __init__(self):
        self.end = 0
        self.pending = self.approved = None
        self.result = ''

    def start(self):
        if self.end:
            raise ValueError('Pairing already active')
        self.end = time.monotonic() + 90
        self.result = ''

    def ask(self, mac, name, number, accept, reject):
        if not self.end or time.monotonic() >= self.end or self.pending or self.approved:
            reject()
            return
        self.pending = dict(id=secrets.token_hex(16), address=mac, name=name, number=number)
        self.accept, self.reject = accept, reject

    def confirm(self, data, peer):
        req = self.pending
        if not req or data.get('id') != req['id'] or time.monotonic() >= self.end:
            raise ValueError('Expired or already answered request')
        if type(data.get('accept')) is not bool:
            raise ValueError('Expected accept boolean')
        if not data['accept']:
            self.stop('rejected')
            return
        if peer and peer != req['address'] and data.get('replace') != peer:
            raise ValueError('Confirm replacement of the current phone')
        self.approved = req['address']
        self.pending = None
        self.accept()

    def stop(self, result):
        reject = self.reject if self.pending else None
        self.pending = self.approved = None
        self.end = 0
        self.result = result
        if reject:
            reject()

    def status(self):
        return dict(pair_seconds=max(0,math.ceil(self.end-time.monotonic())),
                    request=self.pending, pairing=bool(self.end), result=self.result)


def combined(radio, link):
    data = dict(radio, **link)
    if data.get('request'):
        state = 'confirming'
    elif data.get('pairing'):
        state = 'pairing'
    elif data.get('error'):
        state = 'error'
    elif data.get('connected'):
        state = 'connected'
    elif data.get('retry_seconds'):
        state = 'retrying'
    elif data.get('peer'):
        state = 'standby'
    else:
        state = 'unbound'
    return dict(data, state=state)
