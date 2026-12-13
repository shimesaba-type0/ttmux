"""ttmux.svg / ttmux-small.svg から src/Ttmux/Assets/ttmux.ico を作る。

16〜24 px は線を太くした ttmux-small.svg、32 px 以上は ttmux.svg から描く。
使い方: python3 -m pip install cairosvg pillow
        python3 assets/icon/make_ico.py
"""
import io
from pathlib import Path

import cairosvg
from PIL import Image

HERE = Path(__file__).resolve().parent
OUT = HERE.parent.parent / "src" / "Ttmux" / "Assets" / "ttmux.ico"
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def render(svg: Path, size: int) -> Image.Image:
    png = cairosvg.svg2png(url=str(svg), output_width=size, output_height=size)
    return Image.open(io.BytesIO(png)).convert("RGBA")


def main() -> None:
    frames = {s: render(HERE / ("ttmux-small.svg" if s <= 24 else "ttmux.svg"), s) for s in SIZES}
    frames[256].save(
        OUT,
        format="ICO",
        sizes=[(s, s) for s in SIZES],
        append_images=[frames[s] for s in SIZES if s != 256],
    )
    print(f"wrote {OUT}")


if __name__ == "__main__":
    main()
