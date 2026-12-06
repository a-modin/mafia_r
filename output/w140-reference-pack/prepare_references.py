"""Deterministic extraction only: crop, calibrate and pad the published views."""
from pathlib import Path
import subprocess
import json

ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / 'sources/w140-1994-source.png'
SCALE = 512  # output pixels per metre; resampling adds no source detail

def prepare(name, crop, content_size, canvas):
    x, y, width, height = crop
    target = ROOT / f'{name}.png'
    subprocess.run(['sips', '-c', str(height), str(width), '--cropOffset', str(y), str(x), str(SOURCE), '--out', str(target)], check=True)
    subprocess.run(['sips', '-z', str(content_size[1]), str(content_size[0]), str(target)], check=True)
    subprocess.run(['sips', '-p', str(canvas[1]), str(canvas[0]), '--padColor', 'FFFFFF', str(target)], check=True)

# Dimensions use the standard sedan, not the 600 SEL roof reference.
prepare('side', (6, 17, 996, 293), (2618, 761), (3072, 1024))
prepare('front', (1035, 17, 429, 293), (1135, 761), (1536, 1024))
prepare('top-cutaway', (6, 318, 996, 424), (2618, 1116), (3072, 1536))
prepare('rear-bonus', (1036, 378, 428, 293), (1132, 761), (1536, 1024))

metadata = {
    'variant': 'W140 standard wheelbase sedan, drawing labelled 1994',
    'length_m': 5.113, 'body_width_m': 1.886, 'height_target_m': 1.486,
    'wheelbase_m': 3.040, 'pixels_per_metre': SCALE,
    'calibration': 'Source crops independently resampled to target dimensions; source drawing is approximate.',
    'source_side_axle_pixels': [177, 770],
    'side_axle_spacing_after_length_calibration_m': 593 / 996 * 5.113,
    'top_note': 'Published top drawing is a cabin cutaway. Do not trace seats as roof geometry.',
    'topology_note': 'AI-generated 2D concept, not an actual mesh or calibrated blueprint.',
    'views': {
        'side.png': {'canvas_m': [6, 2], 'rotation_deg': [90, 0, 90], 'location_m': [0, 0, 0.743]},
        'front.png': {'canvas_m': [3, 2], 'rotation_deg': [90, 0, 0], 'location_m': [0, 0, 0.743]},
        'top-cutaway.png': {'canvas_m': [6, 3], 'rotation_deg': [0, 0, 90], 'location_m': [0, 0, 0]},
    },
}
(ROOT / 'calibration.json').write_text(json.dumps(metadata, ensure_ascii=False, indent=2) + '\n')
print(json.dumps(metadata, ensure_ascii=False))
