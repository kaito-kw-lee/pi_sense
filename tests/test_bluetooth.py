from pathlib import Path
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import Mock,patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pi'))
from pairing import Pairing,combined
from links import Links,CTRL,INTR

PHONE='01:23:45:67:89:AB'


class PairTests(unittest.TestCase):
    def setUp(self):
        self.session=Pairing()
        self.session.start()
        self.ok,self.fail=Mock(),Mock()
        self.session.ask(PHONE,'Phone','000123',self.ok,self.fail)
        self.reply=dict(id=self.session.pending['id'], accept=True)

    def test_confirm_once(self):
        s=self.session
        self.assertEqual(combined(s.status(),{})['state'],'confirming')
        with self.assertRaises(ValueError):
            s.confirm(self.reply,'OTHER')
        s.confirm(dict(self.reply,replace='OTHER'),'OTHER')
        with self.assertRaises(ValueError):
            s.confirm(self.reply,None)
        self.ok.assert_called_once()
        self.assertEqual(s.approved,PHONE)

    def test_timeout_and_stale_answer(self):
        s=self.session
        with patch('time.monotonic',return_value=s.end):
            with self.assertRaises(ValueError):
                s.confirm(self.reply,None)
        s.stop('timeout')
        s.start()
        s.ask(PHONE,'Phone',None,self.ok,self.fail)
        with self.assertRaises(ValueError):
            s.confirm(self.reply,None)
        self.fail.assert_called_once()
        self.ok.assert_not_called()

    def test_reject(self):
        self.session.confirm(dict(self.reply,accept=False),None)
        self.assertFalse(self.session.end)
        self.fail.assert_called_once()
        self.ok.assert_not_called()


class RetryTests(unittest.TestCase):
    def setUp(self):
        self.radio=SimpleNamespace(link=('LOCAL',PHONE,1,'connect'))
        self.links=Links(Mock(),False,self.radio,Mock())
        self.links.listen=Mock()

    @patch('threading.Thread')
    @patch('time.monotonic')
    def test_sixty_seconds(self,clock,thread):
        l=self.links
        starts=[]
        for i in range(80):
            clock.return_value=i
            l.maintain()
            if l.dialing:
                starts.append(i)
                l.results.put((l.generation,{},'busy',i))
        self.assertEqual(starts,[0,3,8,18,28,38,48,58])
        self.assertEqual(l.status()['retry_seconds'],0)
        self.assertEqual(l.peer,PHONE)
        for p in (CTRL,INTR):
            s,server=Mock(),Mock()
            server.accept.return_value=(s,(PHONE,p))
            l.incoming(server,p)
        self.assertTrue(l.connected())
        l.drop()
        self.assertEqual(l.status()['retry_seconds'],60)

    @patch('threading.Thread')
    def test_manual_disconnect_invalidates_dial(self,thread):
        l=self.links
        l.maintain()
        self.radio.link=('LOCAL',PHONE,2,'disconnect')
        sock=Mock()
        l.results.put((l.generation,{CTRL:sock},'',0))
        l.maintain()
        sock.close.assert_called_once()
        self.assertFalse(l.sockets)
        self.assertEqual(l.until,0)
        self.radio.link=('LOCAL',PHONE,3,'connect')
        l.maintain()
        self.assertTrue(l.dialing)


@unittest.skipUnless(sys.platform.startswith('linux'),'Pi BlueZ backend')
class AdapterTests(unittest.TestCase):
    def setUp(self):
        import blue
        self.r=r=blue.Radio(False)
        r.session=Pairing()
        r.registered=False
        r.adapter='/org/bluez/hci0'
        r.address='LOCAL'
        r.valid=True
        r.peer=PHONE
        r.name='Phone'
        r.check_at=0
        r.agents=Mock()
        self.props=dict(Powered=True,Connectable=False,Pairable=False,Discoverable=False,
                        Alias='tzspec-pi',Trusted=True,Paired=True,Bonded=True)
        props=Mock()
        props.GetAll.side_effect=lambda _:self.props.copy()
        props.Get.side_effect=lambda _,k:self.props[k]
        def change(_,key,value):
            self.props[key]=value
            if key=='Discoverable' and not value:
                self.props['Connectable']=False
        props.Set.side_effect=change
        r.properties=lambda _:props

    def test_expire(self):
        r=self.r
        r.handle('pair/start',{})
        self.assertTrue(r.flags['discoverable'])
        with patch('time.monotonic',return_value=r.session.end):
            r.tick()
        self.assertFalse(r.flags['discoverable'])
        self.assertFalse(r.flags['pairable'])
        self.assertTrue(r.flags['connectable'])
        self.assertEqual(r.peer,PHONE)
        self.assertEqual(self.props['Alias'],'Pi Sense')
        r.agents.UnregisterAgent.assert_called_once()

    def test_auto_bind(self):
        r=self.r
        r.handle('pair/start',{})
        r.session.ask(PHONE,'Phone',None,Mock(),Mock())
        r.handle('pair/confirm',dict(id=r.session.pending['id'],accept=True))
        self.props['Bonded']=False
        with patch('blue.atomic') as save:
            r.tick()
            save.assert_not_called()
            self.props['Bonded']=True
            r.tick()
            save.assert_called_once()
        self.assertEqual(r.link[1],PHONE)
        self.assertEqual(r.link[3],'connect')
        self.assertFalse(r.session.end)
        self.assertTrue(r.flags['connectable'])
