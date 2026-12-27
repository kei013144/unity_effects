"""連番の絵から GIF を作る。動きの確認やレビューで、軽い映像を見せたいときに使う

使い方:
    python Tools/make_gif.py <絵のフォルダ> <出力.gif> [--size 640x360] [--start 0] [--end 0] [--colors 128] [--hold 14] [--cuts 45,78] [--every 4]

1秒60枚で撮った動画用の絵は、--every 4 で1秒15枚に間引く

--folders にフォルダを足すと、横に並べて比べる GIF になる
    python Tools/make_gif.py <1つ目> <出力.gif> --folders <2つ目> <3つ目> --labels Fall Pile Avalanche --crop 300,40,780,540 --size 280x292

Pillow と numpy が必要
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

# 1枚を見せる長さ（ミリ秒）。撮影は1秒15枚
FRAME_MS = 70

# 横に並べるときの、見出しの高さ（ピクセル）
LABEL_HEIGHT = 34


def make_palette(frames, colors):
    """全部のコマで共通の色を選ぶ。背景に色数を取られないよう、鮮やかな画素を多めに数える"""
    picked = frames[:: max(len(frames) // 12, 1)]
    pixels = np.concatenate([frame.reshape(-1, 3) for frame in picked]).astype(int)
    vivid = pixels[(pixels.max(1) - pixels.min(1)) > 45]
    random = np.random.default_rng(0)
    parts = [pixels[random.integers(0, len(pixels), 160000)]]
    if len(vivid):
        parts.append(vivid[random.integers(0, len(vivid), 240000)])
    sample = np.concatenate(parts).astype("uint8")
    return Image.fromarray(sample.reshape(-1, 1000, 3)).quantize(colors, kmeans=3, dither=Image.Dither.NONE)


def hold_still_pixels(frames, threshold):
    """前のコマとの差が小さい画素は、前の色のままにする。見た目を変えずに容量が減る"""
    shown = frames[0].copy()
    result = [shown.copy()]
    for frame in frames[1:]:
        changed = np.abs(frame.astype(int) - shown).max(2) > threshold
        shown[changed] = frame[changed]
        result.append(shown.copy())
    return result


def load_frame(paths, size, crop, labels):
    """1コマ分の絵を読む。複数あれば横に並べ、上に見出しを付ける"""
    panels = [Image.open(path).convert("RGB") for path in paths]
    if crop:
        panels = [panel.crop(crop) for panel in panels]
    panels = [panel.resize(size, Image.Resampling.LANCZOS) for panel in panels]
    if len(panels) == 1:
        return np.asarray(panels[0])

    sheet = Image.new("RGB", (size[0] * len(panels), size[1] + LABEL_HEIGHT))
    draw = ImageDraw.Draw(sheet)
    for index, panel in enumerate(panels):
        sheet.paste(panel, (index * size[0], LABEL_HEIGHT))
        if index < len(labels):
            draw.text((index * size[0] + 12, 6), labels[index], font=ImageFont.load_default(18), fill=(240, 240, 240))
    return np.asarray(sheet)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("folder", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--folders", type=Path, nargs="*", default=[], help="横に並べる、ほかの PNG のフォルダ")
    parser.add_argument("--labels", nargs="*", default=[], help="並べた絵の見出し")
    parser.add_argument("--crop", default="", help="切り抜く範囲。左,上,右,下")
    parser.add_argument("--size", default="640x360")
    parser.add_argument("--start", type=int, default=0)
    parser.add_argument("--end", type=int, default=0, help="0 で最後まで")
    parser.add_argument("--colors", type=int, default=128)
    parser.add_argument("--hold", type=int, default=0, help="変化とみなさない色の差")
    parser.add_argument("--cuts", default="", help="カットが切り替わる番号（--every で間引いたあと）。配色をカットごとに作り直す")
    parser.add_argument("--every", type=int, default=1, help="何枚に1枚を使うか")
    parser.add_argument("--last-ms", type=int, default=1200, help="最後のコマを見せる長さ")
    args = parser.parse_args()

    size = tuple(int(value) for value in args.size.split("x"))
    crop = tuple(int(value) for value in args.crop.split(",")) if args.crop else None
    folders = [sorted([*folder.glob("*.png"), *folder.glob("*.jpg")])[:: args.every] for folder in [args.folder, *args.folders]]
    frames = [load_frame(paths, size, crop, args.labels) for paths in list(zip(*folders))[args.start : args.end or None]]
    cuts = [int(value) - args.start for value in args.cuts.split(",") if value]
    images = []
    for first, last in zip([0, *cuts], [*cuts, len(frames)]):
        shot = frames[first:last]
        palette = make_palette(shot, args.colors)
        if args.hold:
            shot = hold_still_pixels(shot, args.hold)
        images += [Image.fromarray(frame).quantize(palette=palette, dither=Image.Dither.NONE) for frame in shot]
    durations = [FRAME_MS] * (len(images) - 1) + [args.last_ms]
    images[0].save(args.output, save_all=True, append_images=images[1:], duration=durations, loop=0, optimize=True)
    print(f"{args.output} {len(images)} frames {args.output.stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
