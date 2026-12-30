"""Points each action at its icon once the icon has been drawn.

Every stub under Textures/_CF/Actions has a .txt beside its .png, whose "Used by:" line names the actions.
A .png that is still fully transparent is skipped, so an action never gets an invisible button.
Run from the repo root after icons are drawn: python .agent/port-scripts/action_icons.py
"""
import glob
import os
import re

from PIL import Image

TEXTURES = 'Resources/Textures/'


def drawn(png):
    return Image.open(png).convert('RGBA').getchannel('A').getbbox() is not None


def set_sprite(lines, start, end, sheet, state):
    sprite = ['  - type: Sprite', f'    sprite: {sheet}', '    layers:', f'    - state: {state}']
    block = lines[start:end]
    if '  - type: Sprite' in block:
        first = start + block.index('  - type: Sprite')
        last = first + 1
        while last < end and lines[last].startswith('    '):
            last += 1
        lines[first:last] = sprite
    elif '  components:' in block:
        at = start + block.index('  components:') + 1
        lines[at:at] = sprite
    else:
        while end > start and (not lines[end - 1].strip() or lines[end - 1].startswith('#')):
            end -= 1
        lines[end:end] = ['  components:'] + sprite


def main():
    wanted = {}
    for txt in glob.glob(TEXTURES + '_CF/Actions/**/*.txt', recursive=True):
        png = txt[:-4] + '.png'
        if not os.path.exists(png) or not drawn(png):
            continue
        used = re.search(r'^Used by: (.+)$', open(txt, encoding='utf-8').read(), re.M)
        if not used:
            continue
        sheet = os.path.dirname(txt).replace('\\', '/')[len(TEXTURES):]
        for action in used[1].split(', '):
            wanted[action.strip()] = (sheet, os.path.basename(txt)[:-4])

    changed = 0
    for path in glob.glob('Resources/Prototypes/_CF/**/*.yml', recursive=True):
        raw = open(path, 'rb').read().decode('utf-8')
        newline = '\r\n' if '\r\n' in raw else '\n'
        lines = raw.split(newline)
        dirty = False
        for action, (sheet, state) in wanted.items():
            if f'  id: {action}' not in lines:
                continue
            at = lines.index(f'  id: {action}')
            end = at + 1
            while end < len(lines) and not lines[end].startswith('- '):
                end += 1
            before = list(lines)
            set_sprite(lines, at, end, sheet, state)
            if lines != before:
                dirty = True
                changed += 1
                print(f'{action}: {sheet} {state}')
        if dirty:
            open(path, 'wb').write(newline.join(lines).encode('utf-8'))
    print(f'{changed} actions changed')


if __name__ == '__main__':
    main()
