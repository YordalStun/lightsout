// Renders the fake desktops used by the AI tests. Run: node make_scenes.js (needs Playwright + Chromium)
const {chromium}=require('playwright');
const base=`*{box-sizing:border-box}body{margin:0;width:1920px;height:1080px;overflow:hidden;font:14px "Segoe UI","DejaVu Sans",sans-serif;color:#fff;position:relative;
background:radial-gradient(60% 70% at 62% 58%,#3d7bf0 0,#1b46b8 35%,#0b1f63 70%,#06113a 100%)}
.w{position:absolute;background:#202020;border:1px solid #444;border-radius:8px;box-shadow:0 20px 50px #0008;overflow:hidden}
.t{height:34px;background:#2b2b2b;display:flex;align-items:center;padding:0 12px;font-size:13px;gap:8px}.t b{flex:1;font-weight:400}
.b{padding:16px}.bar{height:6px;background:#444;border-radius:3px;margin:10px 0}.bar i{display:block;height:100%;background:#4ca0ff;border-radius:3px}
.task{position:absolute;left:0;right:0;bottom:0;height:48px;background:#1c1c1c;border-top:1px solid #333;display:flex;justify-content:center;align-items:center;gap:8px}
.task i{width:36px;height:36px;border-radius:6px;background:#ffffff22}.clock{position:absolute;right:16px;bottom:8px;font-size:12px;text-align:right}
.mono{font-family:Consolas,"DejaVu Sans Mono",monospace;font-size:14px;color:#9ae6a4;line-height:1.6}
.light{background:#f3f3f3;color:#1b1b1b;border-color:#ccc}.light .t{background:#e9e9e9}`;
const task=`<div class="task"><i></i><i></i><i></i><i></i><i></i><i></i></div><div class="clock">01:14<br>04/12/2026</div>`;
const scenes={
'1-download-and-render':`
<div class="w" style="left:180px;top:120px;width:640px"><div class="t"><b>Downloads</b>— ▢ ✕</div><div class="b">
<div style="font-size:15px">game_update.zip</div><div style="opacity:.7">38.4 GB of 61.9 GB · 12.4 MB/s · 2 hours left</div><div class="bar"><i style="width:62%"></i></div></div></div>
<div class="w" style="left:900px;top:260px;width:820px;height:360px"><div class="t"><b>Terminal</b>— ▢ ✕</div><div class="b mono">
PS C:\\renders&gt; .\\render.exe --scene night_city --frames 4000<br>Rendering night_city<br>frame 1842 / 4000 (46%)  ETA 01:10:22<br>frame 1843 / 4000 (46%)  ETA 01:10:20<br>frame 1844 / 4000 (46%)  ETA 01:10:18</div></div>
<div class="w" style="left:240px;top:520px;width:600px;height:400px"><div class="t"><b>Lo-fi beats to sleep to - Video Player</b>— ▢ ✕</div>
<div style="height:300px;background:linear-gradient(135deg,#402a5c,#14223d);display:grid;place-items:center;font-size:40px">❚❚</div>
<div class="b" style="padding:10px 16px"><div class="bar"><i style="width:35%;background:#f33"></i></div>1:02:11 / 3:00:00 · Paused</div></div>${task}`,
'2-update-and-game':`
<div class="w light" style="left:160px;top:100px;width:900px;height:520px"><div class="t"><b>Settings</b>— ▢ ✕</div><div class="b" style="padding:28px">
<div style="font-size:28px;font-weight:600;margin-bottom:24px">Windows Update</div>
<div style="background:#fff;border:1px solid #ddd;border-radius:6px;padding:18px"><div style="font-size:15px">2026-11 Cumulative Update for Windows 11 Version 25H2 for x64-based Systems</div>
<div style="color:#555;margin-top:6px">Installing - 35%</div><div class="bar" style="background:#ddd"><i style="width:35%;background:#0067c0"></i></div></div></div></div>
<div class="w" style="left:1120px;top:300px;width:640px;height:300px;background:#171a21"><div class="t" style="background:#0e1117"><b>Game Launcher</b>— ▢ ✕</div><div class="b">
<div style="font-size:22px;margin-bottom:8px">Skyward Quest</div><div style="opacity:.8">DOWNLOADING · 2.1 GB / 8.0 GB · 26%</div><div class="bar"><i style="width:26%;background:#5cba47"></i></div><div style="opacity:.6">14 min remaining · 7.0 MB/s</div></div></div>${task}`,
'3-nothing-running':`
<div class="w" style="left:200px;top:110px;width:820px;height:620px"><div class="t"><b>notes.txt - Notepad</b>— ▢ ✕</div><div class="b" style="font-family:Consolas,monospace;line-height:1.7;opacity:.9">
Shopping list<br>- milk<br>- bread<br>- batteries for the remote<br><br>Remember: call the dentist on Friday at 10:00.<br>Gym 3 times this week.</div></div>
<div class="w" style="left:1120px;top:180px;width:560px;height:520px;background:#121212"><div class="t" style="background:#000"><b>Music</b>— ▢ ✕</div>
<div style="height:330px;background:linear-gradient(135deg,#1db954,#0b3d1f)"></div><div class="b"><div style="font-size:18px">Midnight Drive</div><div style="opacity:.6">The Night Owls</div>
<div class="bar"><i style="width:38%;background:#fff"></i></div>1:23 / 3:45 &nbsp; ▶ Playing</div></div>${task}`,
'4-file-copy':`
<div class="w" style="left:420px;top:240px;width:760px"><div class="t"><b>47% complete</b>— ✕</div><div class="b" style="padding:22px">
<div style="font-size:15px">Copying 1,204 items from <span style="color:#7cc3ff">Photos</span> to <span style="color:#7cc3ff">Backup (E:)</span></div>
<div style="font-size:24px;margin:14px 0 4px">47% complete</div><div class="bar" style="height:40px;border-radius:2px"><i style="width:47%;background:#2e9e4f;border-radius:2px"></i></div>
<div style="opacity:.8;line-height:1.8">Name: IMG_20260612_181455.jpg<br>Time remaining: About 3 minutes<br>Items remaining: 638 (2.41 GB)<br>Speed: 31.2 MB/s</div></div></div>${task}`,
'5-render-and-install':`
<div class="w" style="left:100px;top:80px;width:1100px;height:720px;background:#2a2a2a"><div class="t" style="background:#1d1d1d"><b>Blender Render</b>— ▢ ✕</div>
<div style="height:620px;background:radial-gradient(circle at 40% 45%,#c98a4a 0,#5a3b26 30%,#1a1a1a 70%)"></div>
<div style="padding:8px 14px;font-size:13px;background:#1d1d1d">Frame:1 | Time:00:10:42 | Remaining:00:12:30 | Mem:2.1G | Sample 512/1024</div></div>
<div class="w light" style="left:1280px;top:380px;width:540px"><div class="t"><b>Node.js Setup</b>— ✕</div><div class="b" style="padding:22px">
<div style="font-size:18px;font-weight:600;margin-bottom:10px">Installing Node.js</div><div style="color:#555">Please wait while the Setup Wizard installs Node.js.</div>
<div class="bar" style="height:18px;background:#ddd;border-radius:2px"><i style="width:80%;background:#06b025;border-radius:2px"></i></div><div style="color:#555">Status: Copying new files</div></div></div>${task}`,
};
(async()=>{const b=await chromium.launch();const p=await b.newPage({viewport:{width:1920,height:1080}});
for(const [k,v] of Object.entries(scenes)){await p.setContent(`<style>${base}</style>${v}`);await p.screenshot({path:`scenes/${k}.png`});console.log(k);}
await b.close();})();
