"""エディター画面の録画から、蹴りの見せ場だけを切り抜いた短いループを作る

使い方: python Tools/make_kick_loop.py Recordings/editor.mkv Media/glass_kick
出力は <出力名>.webp。録画は Tools/capture_editor.ps1 で作る
"""
import argparse
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image

FPS = 60
CROP = (366, 64, 1100, 562)  # 左、上、幅、高さ。再生ボタンの列から Game ビューの下端まで
GAME_VIEW = (366, 187, 1100, 438)
BEFORE, AFTER = 66, 112  # 蹴りが当たるコマの前後に使う枚数
FADE_FRAMES = 8  # 終わりを始まりに重ねて、つなぎ目を隠す枚数
WARMUP_SECONDS = 15  # 再生を始めた直後は準備でコマが落ちるので使わない


def read_game_view(source: Path) -> np.ndarray:
    x, y, w, h = GAME_VIEW
    command = ["ffmpeg", "-loglevel", "error", "-i", str(source), "-vf", f"crop={w}:{h}:{x}:{y},scale=220:88,format=gray", "-f", "rawvideo", "-"]
    data = subprocess.run(command, check=True, capture_output=True).stdout
    return np.frombuffer(data, np.uint8).reshape(-1, 88, 220).astype(np.float32)


def find_hits(frames: np.ndarray) -> list[int]:
    """火花で画面が急に明るくなるコマを、蹴りが当たるコマとして全部探す"""
    light = frames.mean((1, 2))
    rise = light[8:] - light[:-8]
    rise[:WARMUP_SECONDS * FPS] = 0
    rise[max(0, len(light) - AFTER - 8):] = 0
    hits = []
    while rise.max() > 25:
        hit = int(rise.argmax())
        hits.append(hit)
        rise[max(0, hit - 300):hit + 300] = 0
    return hits


def count_stopped(frames: np.ndarray, hit: int) -> int:
    section = frames[hit - BEFORE:hit + AFTER]
    return int((np.abs(np.diff(section, axis=0)).mean((1, 2)) < 0.15).sum())


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("output")
    parser.add_argument("--width", type=int, default=CROP[2])
    parser.add_argument("--quality", type=int, default=60)
    args = parser.parse_args()

    frames = read_game_view(args.source)
    hits = find_hits(frames)
    if not hits:
        raise SystemExit("蹴りの場面が見つからない")

    # 止まったコマが一番少ない回を使う
    hit = min(hits, key=lambda h: count_stopped(frames, h))
    x, y, w, h = CROP
    with tempfile.TemporaryDirectory() as folder:
        subprocess.run(["ffmpeg", "-loglevel", "error", "-i", str(args.source), "-vf",
                        f"trim=start_frame={hit - BEFORE}:end_frame={hit + AFTER},setpts=PTS-STARTPTS,crop={w}:{h}:{x}:{y},scale={args.width}:-2:flags=lanczos",
                        "-fps_mode", "passthrough", f"{folder}/s%04d.png"], check=True)
        images = [Image.open(p).convert("RGB") for p in sorted(Path(folder).glob("s*.png"))]
        body = images[FADE_FRAMES:-FADE_FRAMES]
        for i in range(FADE_FRAMES):
            body.append(Image.blend(images[i - FADE_FRAMES], images[i], (i + 1) / (FADE_FRAMES + 1)))
        for i, image in enumerate(body):
            image.save(f"{folder}/{i:04d}.png")
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(FPS), "-i", f"{folder}/%04d.png",
                        "-c:v", "libwebp_anim", "-quality", str(args.quality), "-compression_level", "5", "-loop", "0", f"{args.output}.webp"], check=True)
    print(f"{hit / FPS:.1f} 秒の蹴り、止まったコマ {count_stopped(frames, hit)}、{len(body)} 枚, {len(body) / FPS:.1f} 秒")


if __name__ == "__main__":
    main()
