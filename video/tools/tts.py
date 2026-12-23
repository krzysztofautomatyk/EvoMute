"""Narrator samples with Piper. Run from anywhere: video/.venv/Scripts/python video/tools/tts.py"""
import json
import subprocess
import sys
from pathlib import Path

video = Path(__file__).resolve().parent.parent
samples = json.loads((video / "text" / "sample.json").read_text(encoding="utf-8"))
(video / "out").mkdir(exist_ok=True)

for name, sample in samples.items():
    out = video / "out" / f"sample-{name}.wav"
    subprocess.run(
        [sys.executable, "-m", "piper", "-m", str(video / "voices" / f"{sample['voice']}.onnx"),
         "-f", str(out), "--sentence-silence", "0.4"],
        input=sample["text"], encoding="utf-8", check=True)
    print(out)
