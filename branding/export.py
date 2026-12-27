"""Recreate the app icon and horizontal logo from the original SVG. Requires resvg-py."""
import struct
from pathlib import Path
from resvg_py import svg_to_bytes
root = Path(__file__).resolve().parent
svg = (root/'VHP.svg').read_text('utf-8-sig')
def render(n):
    return svg_to_bytes(svg_string=svg, width=n, height=n)
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
index = struct.pack('<HHH', 0, 1, len(sizes))
payload = b''
for n in sizes:
    part = render(n)
    index += struct.pack('<BBBBHHII', n%256, n%256, 0, 0, 1, 32, len(part), 6+16*len(sizes)+len(payload))
    payload += part
(root/'VHP.ico').write_bytes(index + payload)
(root/'VHP.png').write_bytes(render(512))
wide = svg.replace('128 128" width="512" height="512"', '780 128" width="1560" height="256"').replace('</svg>', '''<text x="153" y="86" font-family="Segoe UI" font-weight="700" font-size="58" fill="#152343"><tspan fill="#2153DF">VHP</tspan> - Quay Màn Hình</text></svg>''')
(root/'VHP - Quay Màn Hình.svg').write_text(wide, 'utf-8')
(root/'VHP - Quay Màn Hình.png').write_bytes(svg_to_bytes(svg_string=wide))
