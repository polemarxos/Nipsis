"""Makes test pictures for the Similar pictures check (.github/workflows/similar-test.yml) and judges Nipsis's result.

make <folder>: sample photos and copies of them (JPEG quality 15, a quarter of the size, turned 90 degrees without a
tag, turned with an EXIF rotation tag, brighter, more contrast, grey, with a date stamp, saved as PNG), plus different
pictures that look alike (faces, two views of one scene).
judge <folder> <result>: reads the groups Nipsis wrote and checks them."""
import sys, os, io
import numpy as np
from PIL import Image, ImageEnhance, ImageDraw
import skimage.data as d

BASES = ['astronaut', 'chelsea', 'coffee', 'rocket', 'retina', 'immunohistochemistry', 'camera', 'page', 'clock', 'coins']

def pil(a):
    if a.ndim == 3 and a.shape[2] == 4: a = a[..., :3]
    return Image.fromarray(a if a.dtype == np.uint8 else (a * 255).astype(np.uint8))

def make(folder):
    os.makedirs(folder, exist_ok=True)
    for n in BASES:
        im = pil(getattr(d, n)()).convert('RGB')
        im.save(f'{folder}/{n}__orig.jpg', quality=95)
        im.save(f'{folder}/{n}__jpeg15.jpg', quality=15)
        im.resize((max(16, im.width // 4), max(16, im.height // 4)), Image.LANCZOS).save(f'{folder}/{n}__small25.jpg', quality=90)
        im.rotate(90, expand=True).save(f'{folder}/{n}__rot90.jpg', quality=90)
        # stored turned, with a tag saying "turn 90 clockwise to show" (orientation 6): looks like the original
        ex = Image.Exif(); ex[0x0112] = 6
        im.rotate(90, expand=True).save(f'{folder}/{n}__exif6.jpg', quality=90, exif=ex.tobytes())
        ImageEnhance.Brightness(im).enhance(1.15).save(f'{folder}/{n}__bright.jpg', quality=90)
        ImageEnhance.Contrast(im).enhance(1.2).save(f'{folder}/{n}__contrast.jpg', quality=90)
        im.convert('L').save(f'{folder}/{n}__gray.jpg', quality=90)
        t = im.copy(); ImageDraw.Draw(t).text((10, 10), "2024-05-01 12:00", fill=(255, 255, 0)); t.save(f'{folder}/{n}__stamp.jpg', quality=90)
        im.save(f'{folder}/{n}__png.png')
    a, b, _ = d.stereo_motorcycle()
    pil(a).save(f'{folder}/motoleft__orig.jpg', quality=92)
    pil(b).save(f'{folder}/motoright__orig.jpg', quality=92)
    for i, f in enumerate(d.lfw_subset()[:20]):
        pil(f).resize((100, 100)).save(f'{folder}/face{i}__orig.jpg', quality=92)

def judge(folder, result):
    files = os.listdir(folder)
    lines = open(result, encoding='utf-8-sig').read().splitlines()
    fails = [l for l in lines if l.startswith('failed') or l.startswith('unreadable')]
    if fails: print('\n'.join(fails)); sys.exit(1)
    ok = True
    for level, expected in ((0, {'small25', 'rot90', 'exif6', 'png'}), (1, {'jpeg15', 'small25', 'rot90', 'exif6', 'bright', 'contrast', 'stamp', 'png'}),
                            (2, {'jpeg15', 'small25', 'rot90', 'exif6', 'bright', 'contrast', 'stamp', 'png', 'gray'})):
        groups = [l.split('\t')[1:] for l in lines if l.startswith(f'group{level}\t')]
        wrong = [g for g in groups if len({x.split('__')[0] for x in g}) > 1]
        found = missed = 0
        missing = []
        for n in BASES:
            g = next((g for g in groups if any(x.startswith(n + '__') for x in g)), [])
            kinds = {x.split('__')[1].split('.')[0] for x in g}
            for e in expected:
                if e in kinds: found += 1
                else: missed += 1; missing.append(f'{n}__{e}')
        print(f'level {level}: {len(groups)} groups, copies found {found}/{found + missed}, wrong groups {len(wrong)}')
        if missing: print('  missed:', ', '.join(missing))
        for g in wrong: print('  WRONG:', g)
        if wrong or (level == 1 and missed > 2): ok = False
    sys.exit(0 if ok else 1)

if __name__ == '__main__':
    if sys.argv[1] == 'make': make(sys.argv[2])
    else: judge(sys.argv[2], sys.argv[3])
