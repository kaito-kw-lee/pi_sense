"""Edit only Pi Sense's dedicated bluetoothd configuration copy."""
from pathlib import Path
import re
import sys


def render(text, mode):
    replacements = {'Class':'0x000508', 'PairableTimeout':'90','DiscoverableTimeout':'90',
                    'Name':'Pi Sense' if mode=='generic' else 'Wireless Controller',
                    'DeviceID':'usb:054c:0ce6:0100' if mode=='dualsense' else 'false'}
    section = ''
    result = []
    for line in text.splitlines():
        header = re.match(r'^\s*\[([^]]+)\]',line)
        if header:
            section = header[1].lower()
        if section=='general' and line.split('=')[0].strip().lower() in [k.lower() for k in replacements]:
            continue
        result.append(line)
        if header and section=='general':
            result.extend(k+' = '+v for k,v in replacements.items())
    if not any(line.lower().strip()=='[general]' for line in result):
        return render('[General]\n'+text, mode)
    return '\n'.join(result)+'\n'


if __name__=='__main__':
    src = Path('/etc/bluetooth/main.conf')
    print(render(src.read_text() if src.exists() else '',sys.argv[1]),end='')
