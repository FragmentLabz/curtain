namespace Curtain.Cli;

// Wraps a trace in one self-contained HTML file that plays it back in a browser.
public static class HtmlPlayer
{
    public static string Build(string traceJson)
    {
        return Template.Replace("/*__TRACE__*/null", traceJson);
    }

    private const string Template = @"<!doctype html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<title>Curtain — pattern player</title>
<style>
  :root {
    --bg: #0b0d12;
    --panel: #12151d;
    --line: #232837;
    --text: #e6e9f0;
    --dim: #7b849b;
    --accent: #ff4488;
  }
  * { box-sizing: border-box; }
  body {
    margin: 0; background: var(--bg); color: var(--text);
    font: 14px/1.5 ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
    display: flex; flex-direction: column; height: 100vh;
  }
  header {
    padding: 12px 18px; border-bottom: 1px solid var(--line);
    display: flex; align-items: baseline; gap: 14px;
  }
  header h1 { margin: 0; font-size: 15px; font-weight: 600; letter-spacing: .04em; }
  header .pattern { color: var(--accent); }
  header .stats { margin-left: auto; color: var(--dim); font-size: 12px; }
  main { flex: 1; display: flex; min-height: 0; }
  .code {
    width: 42%; min-width: 300px; overflow: auto;
    border-right: 1px solid var(--line); background: var(--panel);
  }
  .code pre { margin: 0; padding: 16px 18px; font-size: 12.5px; color: #c7cede; }
  .stage { flex: 1; display: flex; flex-direction: column; min-width: 0; }
  .canvas-wrap {
    flex: 1; display: flex; align-items: center; justify-content: center;
    padding: 16px; min-height: 0;
  }
  canvas { background: #05060a; border: 1px solid var(--line); border-radius: 4px; max-width: 100%; max-height: 100%; }
  .controls {
    display: flex; align-items: center; gap: 14px;
    padding: 12px 18px; border-top: 1px solid var(--line);
  }
  button {
    background: var(--panel); color: var(--text); border: 1px solid var(--line);
    border-radius: 4px; padding: 6px 14px; cursor: pointer; font: inherit; font-size: 13px;
  }
  button:hover { border-color: var(--accent); }
  input[type=range] { flex: 1; accent-color: var(--accent); }
  .time { color: var(--dim); font-variant-numeric: tabular-nums; min-width: 130px; }
  select { background: var(--panel); color: var(--text); border: 1px solid var(--line); border-radius: 4px; padding: 5px; font: inherit; font-size: 13px; }
</style>
</head>
<body>

<header>
  <h1>curtain <span class=""pattern"" id=""patternName""></span></h1>
  <div class=""stats"" id=""stats""></div>
</header>

<main>
  <div class=""code""><pre id=""source""></pre></div>
  <div class=""stage"">
    <div class=""canvas-wrap""><canvas id=""stage""></canvas></div>
    <div class=""controls"">
      <button id=""playPause"">pause</button>
      <input type=""range"" id=""scrub"" min=""0"" max=""1000"" value=""0"">
      <span class=""time"" id=""clock""></span>
      <select id=""rate"">
        <option value=""0.25"">0.25x</option>
        <option value=""0.5"">0.5x</option>
        <option value=""1"" selected>1x</option>
        <option value=""2"">2x</option>
      </select>
    </div>
  </div>
</main>

<script>
const data = /*__TRACE__*/null;

const canvas = document.getElementById('stage');
const ctx = canvas.getContext('2d');
canvas.width = data.world.w;
canvas.height = data.world.h;

document.getElementById('patternName').textContent = data.pattern;
document.getElementById('source').textContent = data.source;
document.getElementById('stats').textContent =
  data.fired + ' bullets fired  ·  ' + data.peak + ' peak on screen  ·  ' +
  data.duration.toFixed(2) + 's';

// Where a bullet is at time t, or null if it is not alive then. Each segment
// is a straight line, so find the current one and step along it.
function positionAt(bullet, t) {
  const segments = bullet.s;
  if (segments.length === 0) return null;
  if (t < segments[0][0]) return null;
  if (bullet.d >= 0 && t > bullet.d) return null;

  // Binary search for the last segment that had started by time t.
  let low = 0, high = segments.length - 1, found = 0;
  while (low <= high) {
    const mid = (low + high) >> 1;
    if (segments[mid][0] <= t) { found = mid; low = mid + 1; }
    else { high = mid - 1; }
  }

  const s = segments[found];
  const elapsed = t - s[0];
  const radians = s[3] * Math.PI / 180;

  return [s[1] + Math.cos(radians) * s[4] * elapsed,
          s[2] + Math.sin(radians) * s[4] * elapsed];
}

function draw(t) {
  ctx.fillStyle = '#05060a';
  ctx.fillRect(0, 0, canvas.width, canvas.height);

  // The boss, where pattern-fired bullets come from.
  ctx.strokeStyle = '#2b3245';
  ctx.beginPath();
  ctx.arc(data.world.sx, data.world.sy, 14, 0, Math.PI * 2);
  ctx.stroke();

  // The player.
  ctx.fillStyle = '#5eead4';
  ctx.beginPath();
  ctx.moveTo(data.world.px, data.world.py - 9);
  ctx.lineTo(data.world.px - 7, data.world.py + 7);
  ctx.lineTo(data.world.px + 7, data.world.py + 7);
  ctx.closePath();
  ctx.fill();

  let onScreen = 0;

  // How far behind each bullet to draw its tail, in seconds.
  const TAIL = 0.09;

  ctx.lineCap = 'round';

  for (const bullet of data.bullets) {
    const p = positionAt(bullet, t);
    if (!p) continue;
    if (p[0] < -20 || p[0] > canvas.width + 20) continue;
    if (p[1] < -20 || p[1] > canvas.height + 20) continue;

    onScreen++;

    const back = positionAt(bullet, t - TAIL);

    if (back) {
      ctx.globalAlpha = 0.28;
      ctx.strokeStyle = bullet.c;
      ctx.lineWidth = bullet.r * 1.4;
      ctx.beginPath();
      ctx.moveTo(back[0], back[1]);
      ctx.lineTo(p[0], p[1]);
      ctx.stroke();
      ctx.globalAlpha = 1;
    }

    ctx.fillStyle = bullet.c;
    ctx.shadowColor = bullet.c;
    ctx.shadowBlur = 8;
    ctx.beginPath();
    ctx.arc(p[0], p[1], bullet.r, 0, Math.PI * 2);
    ctx.fill();
  }

  ctx.shadowBlur = 0;

  document.getElementById('clock').textContent =
    t.toFixed(2) + 's  ·  ' + onScreen + ' on screen';
}

let time = 0;
let playing = true;
let lastFrame = performance.now();

const scrub = document.getElementById('scrub');
const rate = document.getElementById('rate');
const playPause = document.getElementById('playPause');

playPause.onclick = () => {
  playing = !playing;
  playPause.textContent = playing ? 'pause' : 'play';
};

scrub.oninput = () => {
  time = (scrub.value / 1000) * data.duration;
  draw(time);
};

function tick(now) {
  const realElapsed = (now - lastFrame) / 1000;
  lastFrame = now;

  if (playing) {
    // Cap the step so alt-tabbing away does not fast-forward the pattern.
    time += Math.min(realElapsed, 0.1) * parseFloat(rate.value);

    if (time > data.duration) time = 0;

    scrub.value = (time / data.duration) * 1000;
    draw(time);
  }

  requestAnimationFrame(tick);
}

draw(0);
requestAnimationFrame(tick);
</script>
</body>
</html>";
}
