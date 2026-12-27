"""蹴りの連番画像から、見せ場だけを切り抜いた短いループを作る

使い方: python Tools/make_kick_loop.py Recordings/glass_kick Media/glass_kick
出力は <出力名>.webp
"""
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

# (開始, 終了, 間隔)。元は毎秒 60 枚で、30 枚で再生するため、間隔 2 が等速になる
SECTIONS = [(232, 420, 2)]
FADE_FRAMES = 8  # 終わりを始まりに重ねて、つなぎ目を隠す枚数
CROP = (330, 0, 1782, 816)  # 蹴りと火花が画面いっぱいになる範囲
WEBP_SIZE = (960, 540)


def main() -> None:
    source, output = Path(sys.argv[1]), sys.argv[2]
    numbers = [n for start, end, step in SECTIONS for n in range(start, end, step)]
    frames = [Image.open(source / f"{n:04d}.jpg").convert("RGB").crop(CROP).resize(WEBP_SIZE, Image.LANCZOS)
              for n in numbers]
    body = frames[FADE_FRAMES:-FADE_FRAMES]
    for i in range(FADE_FRAMES):
        body.append(Image.blend(frames[i - FADE_FRAMES], frames[i], (i + 1) / (FADE_FRAMES + 1)))

    with tempfile.TemporaryDirectory() as folder:
        for i, frame in enumerate(body):
            frame.save(f"{folder}/{i:04d}.png")
        command = ["ffmpeg", "-y", "-loglevel", "error", "-framerate", "30", "-i", f"{folder}/%04d.png"]
        subprocess.run(command + ["-c:v", "libwebp_anim", "-quality", "72", "-compression_level", "5",
                                  "-loop", "0", f"{output}.webp"], check=True)
    print(f"{len(body)} 枚, {len(body) / 30:.1f} 秒")


if __name__ == "__main__":
    main()
