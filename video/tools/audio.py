"""Voices, synthesized music and the timeline for one language: out/mix-<lang>.wav, out/timeline-<lang>.js, out/<lang>.srt."""
import json
import sys
import wave
from pathlib import Path

import numpy as np
from piper import PiperVoice, SynthesisConfig

VIDEO = Path(__file__).resolve().parent.parent
OUT = VIDEO / "out"
RATE = 44100
FPS = 30
MUTE_DELAY = 0.2      # illustration only, the film states no latency
RESTORE_AFTER = 1.2   # Settings.SilenceTimeout default
RESTORE_FADE = 0.15   # Settings restore fade default
ANIA_PITCH = 1.13     # same model as the narrator, raised so the two are told apart


def speak(voice, text, pitch=1.0):
    config = SynthesisConfig(length_scale=pitch)
    data = np.concatenate([c.audio_float_array for c in voice.synthesize(text, syn_config=config)])
    positions = np.arange(0, len(data), voice.config.sample_rate / RATE * pitch)
    return np.interp(positions, np.arange(len(data)), data) * 0.8


def tone(freq, seconds):
    return np.sin(2 * np.pi * freq * np.arange(int(seconds * RATE)) / RATE)


def music(seconds):
    """An original 100 BPM loop: kick, hat, bass and a soft chord."""
    beat = 0.6
    track = np.zeros(int((seconds + 2) * RATE))
    rng = np.random.default_rng(7)
    chords = [(220.0, 261.6, 329.6), (174.6, 220.0, 261.6), (196.0, 246.9, 293.7), (164.8, 207.7, 246.9)]

    def put(at, sound):
        start = int(at * RATE)
        track[start:start + len(sound)] += sound[:len(track) - start]

    def decay(n, speed):
        return np.exp(-np.arange(n) / RATE * speed)

    for i in range(int(seconds / beat) + 1):
        at = i * beat
        root, third, fifth = chords[(i // 4) % 4]
        kick = np.sin(2 * np.pi * np.cumsum(np.linspace(110, 45, int(0.22 * RATE))) / RATE)
        put(at, 0.55 * kick * decay(len(kick), 14))
        hat = np.diff(rng.standard_normal(int(0.05 * RATE) + 1))
        put(at + beat / 2, 0.07 * hat * decay(len(hat), 90))
        for offset, freq in ((0, root / 2), (beat * 0.75, fifth / 2)):
            bass = tone(freq, 0.24)
            put(at + offset, 0.25 * bass * decay(len(bass), 7))
        if i % 4 == 0:
            pad = tone(root, beat * 4) + tone(third, beat * 4) + tone(fifth, beat * 4)
            edge = np.minimum(1, np.minimum(np.arange(len(pad)), np.arange(len(pad))[::-1]) / (0.15 * RATE))
            put(at, 0.055 * pad * edge)
        note = tone((root, third, fifth, third)[i % 4] * 2, 0.3)
        put(at + beat / 4, 0.09 * note * decay(len(note), 11))
    return track[:int(seconds * RATE)]


def ramp(curve, start, end, value, fade=0.02):
    """Sets curve to value between start and end, sliding into and out of it."""
    a, b, f = int(start * RATE), int(end * RATE), max(1, int(fade * RATE))
    b = min(b, len(curve))
    before, after = curve[a], curve[min(b, len(curve) - 1)]
    curve[a:b] = value
    n = min(f, b - a)
    curve[a:a + n] = np.linspace(before, value, n)
    tail = min(f, len(curve) - b)
    curve[b:b + tail] = np.linspace(value, after, tail)


def stamp(t):
    ms = int(round(t * 1000))
    return f"{ms // 3600000:02}:{ms // 60000 % 60:02}:{ms // 1000 % 60:02},{ms % 1000:03}"


def build(lang, text):
    voice = PiperVoice.load(VIDEO / "voices" / f"{text['voice']}.onnx")
    say = {k: speak(voice, v) for k, v in text["narration"].items()}
    ania = {k: speak(voice, v, ANIA_PITCH) for k, v in text["ania"].items()}
    length = lambda clip: len(clip) / RATE

    scenes, clips, events = {}, [], {}
    cursor = 0.0

    def scene(name, minimum, needed=0.0):
        nonlocal cursor
        start, cursor = cursor, cursor + max(minimum, needed)
        scenes[name] = [start, cursor]
        return start

    def narrate(name, at):
        clips.append((at, say[name], True, text["narration"][name]))
        return [at, at + length(say[name])]

    def anna(name, at):
        clips.append((at, ania[name], False, text["ania"][name]))
        events[name] = [at, at + length(ania[name])]
        return events[name][1]

    t = scene("intro", 5, length(say["intro"]) + 2)
    narrate("intro", t + 1.2)

    t = cursor
    pause = anna("try1", t + 2.0) + 0.5
    end = anna("try2", pause + 1.0)
    play = end + 0.6
    scene("dictate", 9, play + 1.2 - t)
    events["off"], events["on"], events["clicks"] = [[pause, play]], [play], [pause, play]

    t = scene("montage", 7, length(say["montage"]) + 1.6)
    narrate("montage", t + 0.6)
    step = (cursor - t - 0.8) / 6
    toggles = [t + 0.4 + step * i for i in range(6)]
    events["clicks"] += toggles
    events["off"] += [[toggles[i], toggles[i + 1]] for i in (0, 2, 4)]

    t = scene("reveal", 4.5, length(say["reveal"]) + 2)
    narrate("reveal", t + 1.0)

    t = cursor
    spoke = anna("demo", t + 2.5)
    back = spoke + RESTORE_AFTER
    scene("demo", 11, back + 3.0 - t)
    events["mute"] = [events["demo"][0] + MUTE_DELAY, back]

    for name, minimum in (("modes", 7), ("privacy", 7), ("end", 8)):
        t = scene(name, minimum, length(say[name]) + 2.2)
        narrate(name, t + 0.8)

    total = cursor
    n = int(total * RATE)
    app = np.ones(n)      # what the volume bar shows
    for a, b in events["off"]:
        ramp(app, a, b, 0.0)
    ramp(app, *events["mute"], 0.0, RESTORE_FADE)

    bed = np.ones(n)      # film mixing only: quieter under the narrator
    for at, clip, narrator, _ in clips:
        if narrator and not scenes["montage"][0] <= at < scenes["montage"][1]:
            ramp(bed, max(0, at - 0.3), at + length(clip) + 0.3, 0.3, 0.25)

    mix = music(total) * app * bed * 0.5
    for at, clip, _, _ in clips:
        start = int(at * RATE)
        mix[start:start + len(clip)] += clip[:n - start]
    rng = np.random.default_rng(1)
    for at in events["clicks"]:
        click = rng.standard_normal(int(0.012 * RATE)) * np.linspace(0.35, 0, int(0.012 * RATE))
        start = int(at * RATE)
        mix[start:start + len(click)] += click
    mix *= np.minimum(1, (n - np.arange(n)) / (1.5 * RATE))
    mix = mix / max(1.0, np.abs(mix).max() / 0.9)

    OUT.mkdir(exist_ok=True)
    with wave.open(str(OUT / f"mix-{lang}.wav"), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes((mix * 32767).astype(np.int16).tobytes())

    level = [round(float(app[min(n - 1, int(i / FPS * RATE))]), 3) for i in range(int(total * FPS))]
    timeline = {"fps": FPS, "duration": total, "scenes": scenes, "events": events, "level": level, "text": text}
    (OUT / f"timeline-{lang}.js").write_text("window.TIMELINE = " + json.dumps(timeline, ensure_ascii=False) + ";", encoding="utf-8")

    shown = {"montage": "play"}
    cues = [(at, at + length(clip), words.replace("plej", shown["montage"]).replace("Iwo Mjut", "EvoMute").replace("Evo Mute", "EvoMute"))
            for at, clip, _, words in clips]
    sounds = text["sounds"]
    cues += [(0.0, 1.1, sounds["music"]), (events["mute"][0], events["mute"][0] + 1.2, sounds["off"]),
             (events["mute"][1], events["mute"][1] + 1.5, sounds["on"])]
    cues.sort()
    merged = []
    for a, b, words in cues:
        if merged and "\n" not in merged[-1][2] and a - merged[-1][0] < 0.5:  # too close to read one after the other: one cue, two lines
            start, end, first = merged.pop()
            a, b, words = start, max(end, b), f"{first}\n{words}"
        merged.append((a, b, words))
    srt = []
    for i, (a, b, words) in enumerate(merged, 1):
        if i < len(merged):
            b = min(b, merged[i][0])
        srt.append(f"{i}\n{stamp(a)} --> {stamp(b)}\n{words}\n")
    (OUT / f"{lang}.srt").write_text("\n".join(srt), encoding="utf-8")
    print(lang, f"{total:.1f} s", {k: [round(v[0], 1), round(v[1], 1)] for k, v in scenes.items()})


script = json.loads((VIDEO / "text" / "script.json").read_text(encoding="utf-8"))
for language in sys.argv[1:] or list(script):
    build(language, script[language])
