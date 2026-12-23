# EvoMute video

Animatic of the explainer (plan: ../docs/VIDEO_PLAN.md). Voices are Piper models placed in `voices/`.

```powershell
python -m venv video/.venv
video/.venv/Scripts/pip install piper-tts==1.9.2
npm --prefix video install
video/.venv/Scripts/python video/tools/audio.py
node video/tools/render.mjs pl en
```
