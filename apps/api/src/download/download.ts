// GET /download        -> install page (logo, button, steps in English + Tamil)
// GET /download/DotBoard.apk -> the signed APK (APK_PATH, default apps/game-unity/Builds/DotBoard.apk)
//   or, on a cloud server without the file, a redirect to APK_URL (e.g. a GitHub release asset)
import type { Express, Request, Response } from 'express';
import { existsSync, statSync } from 'fs';
import { join } from 'path';

export function mountDownload(app: Express, root: string) {
  const apk = process.env.APK_PATH ?? join(root, '..', '..', 'game-unity', 'Builds', 'DotBoard.apk');
  const apkUrl = process.env.APK_URL;
  app.get('/download/DotBoard.apk', (_req: Request, res: Response) => {
    if (!existsSync(apk)) return apkUrl ? res.redirect(302, apkUrl) : res.status(404).json({ code: 'APK_NOT_BUILT' });
    res.setHeader('Content-Type', 'application/vnd.android.package-archive');
    res.setHeader('Cache-Control', 'no-cache');
    res.download(apk, 'DotBoard.apk');
  });
  app.get(['/download', '/download/'], (_req: Request, res: Response) => {
    const st = existsSync(apk) ? statSync(apk) : null;
    res.setHeader('Content-Type', 'text/html; charset=utf-8');
    res.setHeader('Cache-Control', 'no-cache');
    res.send(page(st ? { mb: st.size / 1048576, at: st.mtime } : null, !!apkUrl));
  });
}

function page(apk: { mb: number; at: Date } | null, remote = false) {
  const ist = (o: Intl.DateTimeFormatOptions) => apk!.at.toLocaleString('en-IN', { ...o, timeZone: 'Asia/Kolkata' });
  // e.g. "Sun 27 Dec 2026, 10:44 PM"
  const when = apk
    ? `${ist({ weekday: 'short' })} ${ist({ day: 'numeric' })} ${ist({ month: 'short' })} ${ist({ year: 'numeric' })}, ${ist({ hour: 'numeric', minute: '2-digit', hour12: true }).toUpperCase()}`
    : '';
  return `<!doctype html><html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Dot Board app</title><link rel="icon" href="/admin/favicon.png">
<style>
@font-face{font-family:Outfit;src:url(/admin/fonts/Outfit-Regular.ttf)}
@font-face{font-family:Outfit;font-weight:700;src:url(/admin/fonts/Outfit-Bold.ttf)}
*{box-sizing:border-box}body{margin:0;font-family:Outfit,system-ui,sans-serif;background:#171E27 url(/admin/stone.png);color:#F6F1E7}
main{max-width:480px;margin:0 auto;padding:16px}
.banner{width:100%;border-radius:16px;display:block;border:3px solid #D9A93A}
.card{background:#F6F1E7;color:#171E27;border-radius:16px;padding:20px;margin-top:16px}
h1{margin:0 0 4px;font-size:26px}.muted{color:#5d6672;margin:0}
.btn{display:block;text-align:center;background:#F26A21;color:#fff;text-decoration:none;font-weight:700;font-size:20px;padding:16px;border-radius:30px;margin:18px 0 6px}
.btn.off{background:#9aa1a9;pointer-events:none}
ol{padding-left:20px;margin:8px 0 0;line-height:1.55}li{margin-bottom:6px}.ta{color:#5d6672;font-size:14px;display:block}
.logo{display:flex;align-items:center;gap:12px}.logo img{width:56px;height:56px}
footer{text-align:center;font-size:13px;opacity:.7;margin:18px 0}
</style></head><body><main>
<img class="banner" src="/admin/banner.jpg" alt="Dot Board: Shawarma, BBQ, Loaded fries, Juice, Ice cream">
<div class="card">
  <div class="logo"><img src="/admin/logo-wrap.png" alt=""><div><h1>Dot Board</h1><p class="muted">Run, collect golden shawarmas, save up to ₹99.</p></div></div>
  ${!apk && remote ? `<a class="btn" href="/download/DotBoard.apk">Download the app</a><p class="muted">Android</p>` : apk ? `<a class="btn" href="/download/DotBoard.apk" download>Download the app</a><p class="muted">Android · ${apk.mb.toFixed(0)} MB · updated ${when}</p>` : `<span class="btn off">Coming soon</span><p class="muted">Ask at the counter.</p>`}
</div>
<div class="card">
  <h2 style="margin:0 0 4px;font-size:20px">How to install</h2>
  <ol>
    <li>Tap <b>Download the app</b>.</li>
    <li>Open <b>DotBoard.apk</b> from the notification or Downloads.</li>
    <li>If asked, tap <b>Settings → Allow from this source</b>, then go back.</li>
    <li>Tap <b>Install</b>, then <b>Open</b>. Sign in with your mobile number and name.</li>
  </ol>
</div>
<footer>3 runs a day · every shawarma = ₹1 off · show your code at the counter</footer>
</main></body></html>`;
}
