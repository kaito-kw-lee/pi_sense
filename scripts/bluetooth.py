"""Edit only Pi Sense's dedicated bluetoothd configuration copy."""
import re


def render(text):
    replacements = {'Class':'0x000508', 'PairableTimeout':'90','DiscoverableTimeout':'90',
                    'Name':'Pi Sense',
                    'DeviceID':'false'}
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
        return render('[General]\n'+text)
    return '\n'.join(result)+'\n'
