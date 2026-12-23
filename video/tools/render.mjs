// node video/tools/render.mjs pl en          full videos, out/evomute-<lang>.mp4
// node video/tools/render.mjs pl --stills 3,12   single frames at those seconds, for review
import { chromium } from 'playwright-core';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { fileURLToPath, pathToFileURL } from 'node:url';
import path from 'node:path';

const video = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
const out = path.join(video, 'out');
const args = process.argv.slice(2);
const at = args.indexOf('--stills');
const stills = at < 0 ? null : args[at + 1].split(',').map(Number);
const languages = at < 0 ? args : args.slice(0, at);

const browser = await chromium.launch({ channel: 'chrome' });
for (const lang of languages.length ? languages : ['pl', 'en']) {
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  page.on('pageerror', error => { throw error; });
  await page.goto(pathToFileURL(path.join(video, 'src', 'index.html')).href);
  await page.addScriptTag({ path: path.join(out, `timeline-${lang}.js`) });
  await page.evaluate(async () => {
    await Promise.all(['400', '700'].map(w => document.fonts.load(`${w} 40px Inter`, 'Zażółć gęślą')));
    render(0);
  });
  const { fps, duration } = await page.evaluate(() => TIMELINE);

  if (stills) {
    for (const second of stills) {
      await page.evaluate(f => render(f), Math.round(second * fps));
      await page.screenshot({ path: path.join(out, `still-${lang}-${second}.jpg`), quality: 80, type: 'jpeg' });
    }
  } else {
    const ffmpeg = spawn('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'image2pipe', '-framerate', String(fps), '-i', '-',
      '-i', path.join(out, `mix-${lang}.wav`), '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-pix_fmt', 'yuv420p',
      '-af', 'loudnorm=I=-16:TP=-1.5', '-ar', '48000', '-c:a', 'aac', '-b:a', '160k', '-shortest',
      '-movflags', '+faststart', path.join(out, `evomute-${lang}.mp4`)], { stdio: ['pipe', 'inherit', 'inherit'] });
    for (let frame = 0; frame < Math.floor(duration * fps); frame++) {
      await page.evaluate(f => render(f), frame);
      const image = await page.screenshot({ type: 'jpeg', quality: 92 });
      if (!ffmpeg.stdin.write(image)) await once(ffmpeg.stdin, 'drain');
    }
    ffmpeg.stdin.end();
    const [code] = await once(ffmpeg, 'close');
    if (code !== 0) throw new Error(`ffmpeg ended with ${code}`);
    console.log(`out/evomute-${lang}.mp4`);
  }
  await page.close();
}
await browser.close();
