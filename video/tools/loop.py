"""The silent loop for the README: three cuts of the rendered film, assets/video/loop-<lang>.webp."""
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
# Seconds of the film: the problem, the music going and coming back, the end card (negative: from the end).
CUTS = [(7.8, 4.0), (27.2, 7.0), (-3.5, 3.5)]

for lang in ("pl", "en"):
    film = str(ROOT / "assets" / "video" / f"evomute-{lang}.mp4")
    inputs = []
    for start, length in CUTS:
        inputs += ["-sseof" if start < 0 else "-ss", str(start), "-t", str(length), "-i", film]
    out = ROOT / "assets" / "video" / f"loop-{lang}.webp"
    joined = "".join(f"[{i}:v]" for i in range(len(CUTS)))
    subprocess.run(
        ["ffmpeg", "-y", "-loglevel", "error", *inputs, "-filter_complex",
         f"{joined}concat=n={len(CUTS)},fps=12,scale=800:-2:flags=lanczos", "-an", "-c:v", "libwebp_anim",
         "-q:v", "75", "-loop", "0", str(out)], check=True)
    print(out.name, f"{out.stat().st_size / 1e6:.1f} MB")
