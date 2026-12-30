// GET /poster          -> printable A4 shop poster with a QR code to this server's /download
// GET /download/qr.svg  -> just the QR code
// GET /download        -> install page (logo, button, steps). iPhone / iPad -> /play/ (the web game), when it is built
// GET /play/            -> the web version of the game (web.ts)
// GET /download/latest.json -> {version, url}: the app compares version with its own and offers
//   an in-app update (APP_VERSION env, else the tag of the latest GitHub release of APP_REPO)
// GET /download/DotBoard.apk -> the signed APK (APK_PATH, default apps/game-unity/Builds/DotBoard.apk)
//   or, on a cloud server without the file, a redirect to APK_URL (e.g. a GitHub release asset)
import type { Express, Request, Response } from 'express';
import { existsSync, statSync } from 'fs';
import { join } from 'path';
import QRCode from 'qrcode';
import { mountWeb, webDir } from './web';

export function mountDownload(app: Express, root: string) {
  const apk = process.env.APK_PATH ?? join(root, '..', '..', 'game-unity', 'Builds', 'DotBoard.apk');
  const apkUrl = process.env.APK_URL;
  app.get('/download/DotBoard.apk', (_req: Request, res: Response) => {
    if (!existsSync(apk)) return apkUrl ? res.redirect(302, apkUrl) : res.status(404).json({ code: 'APK_NOT_BUILT' });
    res.setHeader('Content-Type', 'application/vnd.android.package-archive');
    res.setHeader('Cache-Control', 'no-cache');
    res.download(apk, 'DotBoard.apk');
  });
  // the QR always points at the server it was printed from (https on Render via trust proxy)
  const installUrl = (req: Request) => process.env.PUBLIC_URL?.replace(/\/$/, '') ?? `${req.protocol}://${req.get('host')}`;
  app.get('/download/latest.json', async (req: Request, res: Response) => {
    res.setHeader('Cache-Control', 'no-cache');
    const version = await latestVersion();
    res.json({ version, url: version ? installUrl(req) + '/download/DotBoard.apk' : null });
  });
  const qr = (url: string) => QRCode.toString(url, { type: 'svg', margin: 1, errorCorrectionLevel: 'M', color: { dark: '#171E27', light: '#FFFFFF' } });
  app.get('/download/qr.svg', async (req: Request, res: Response) => {
    res.setHeader('Content-Type', 'image/svg+xml');
    res.send(await qr(installUrl(req) + '/download'));
  });
  app.get('/poster', async (req: Request, res: Response) => {
    const url = installUrl(req) + '/download';
    res.setHeader('Content-Type', 'text/html; charset=utf-8');
    res.send(poster(url, await qr(url)));
  });
  app.get(['/download', '/download/'], (req: Request, res: Response) => {
    const web = !!webDir(root);
    res.setHeader('Cache-Control', 'no-cache');
    // the same QR for everyone: iPhones cannot install the APK, so they play in Safari
    if (web && isApple(req.get('user-agent') ?? '')) return res.redirect(302, '/play/');
    const st = existsSync(apk) ? statSync(apk) : null;
    res.setHeader('Content-Type', 'text/html; charset=utf-8');
    res.send(page(st ? { mb: st.size / 1048576, at: st.mtime } : null, !!apkUrl, web));
  });
  mountWeb(app, root);
}

/** iPhone / iPad / iPod (iPadOS Safari says "Macintosh": the page checks that one itself). */
export const isApple = (ua: string) => /iPhone|iPad|iPod/i.test(ua);

// Latest app version, cached 5 min so GitHub's API limit (60/h per IP) is never hit.
let cached: { at: number; version: string | null } | null = null;
export async function latestVersion(): Promise<string | null> {
  if (process.env.APP_VERSION) return process.env.APP_VERSION;
  const repo = process.env.APP_REPO;
  if (!repo) return null;
  if (cached && Date.now() - cached.at < 5 * 60_000) return cached.version;
  let version: string | null = cached?.version ?? null;
  const pick = (tag: string) => /^v?(\d+(\.\d+){1,3})$/.exec(tag)?.[1] ?? null;
  try {
    // github.com/<repo>/releases/latest redirects to .../releases/tag/vX.Y.Z (no API rate limit,
    // which shared cloud IPs often hit)
    const r = await fetch(`https://github.com/${repo}/releases/latest`, {
      method: 'HEAD', redirect: 'manual', headers: { 'User-Agent': 'dotboard-api' }, signal: AbortSignal.timeout(5000),
    });
    const tag = (r.headers.get('location') ?? '').split('/releases/tag/')[1];
    let v = tag ? pick(decodeURIComponent(tag)) : null;
    if (!v) {
      const api = await fetch(`https://api.github.com/repos/${repo}/releases/latest`, {
        headers: { Accept: 'application/vnd.github+json', 'User-Agent': 'dotboard-api' }, signal: AbortSignal.timeout(5000),
      });
      if (api.ok) v = pick(String(((await api.json()) as { tag_name?: string }).tag_name ?? ''));
    }
    if (v) version = v;
  } catch { /* keep the last known version */ }
  cached = { at: Date.now(), version };
  return version;
}

function page(apk: { mb: number; at: Date } | null, remote = false, web = false) {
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
.web{display:block;text-align:center;color:#171E27;font-weight:700;margin-top:12px}
</style>${web ? `<script>
// iPad (says "Macintosh") and any iPhone the server missed: straight to the web game
if (/iPad|iPhone|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)) location.replace('/play/');
</script>` : ''}</head><body><main>
<img class="banner" src="/admin/banner.jpg" alt="Dot Board: Shawarma, BBQ, Loaded fries, Juice, Ice cream">
<div class="card">
  <div class="logo"><img src="/admin/logo-wrap.png" alt=""><div><h1>Dot Board</h1><p class="muted">Run, collect golden shawarmas, save up to ₹99.</p></div></div>
  ${!apk && remote ? `<a class="btn" href="/download/DotBoard.apk">Download the app</a><p class="muted">Android</p>` : apk ? `<a class="btn" href="/download/DotBoard.apk" download>Download the app</a><p class="muted">Android · ${apk.mb.toFixed(0)} MB · updated ${when}</p>` : `<span class="btn off">Coming soon</span><p class="muted">Ask at the counter.</p>`}
  ${web ? `<a class="web" href="/play/">iPhone or no space? Play in the browser →</a>` : ''}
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

function poster(url: string, svg: string) {
  const esc = (t: string) => t.replace(/&/g, '&amp;').replace(/</g, '&lt;');
  return `<!doctype html><html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Dot Board poster</title><link rel="icon" href="/admin/favicon.png">
<style>
@font-face{font-family:Outfit;src:url(/admin/fonts/Outfit-Regular.ttf)}
@font-face{font-family:Outfit;font-weight:700;src:url(/admin/fonts/Outfit-Bold.ttf)}
@page{size:A4;margin:0}
*{box-sizing:border-box}
html,body{margin:0;background:#9aa1a9;font-family:Outfit,system-ui,sans-serif;-webkit-print-color-adjust:exact;print-color-adjust:exact}
.sheet{width:210mm;height:297mm;margin:10mm auto;background:#171E27 url(/admin/stone.png);color:#F6F1E7;padding:12mm;display:flex;flex-direction:column;align-items:center;text-align:center;box-shadow:0 4px 20px #0006}
.banner{width:100%;border-radius:6mm;border:1.2mm solid #D9A93A}
h1{font-size:19mm;line-height:1;margin:9mm 0 2mm;font-weight:700}
h1 .o{color:#F26A21}
.tag{font-size:7mm;margin:0;color:#D9A93A;font-weight:700}
.qr{background:#fff;border-radius:6mm;padding:5mm;margin:8mm 0 4mm;width:92mm;height:92mm;border:1.6mm solid #F26A21}
.qr svg{width:100%;height:100%;display:block}
.scan{font-size:9mm;font-weight:700;margin:0}
.url{font-size:4.2mm;opacity:.75;margin:2mm 0 0}
.rules{display:flex;gap:4mm;margin-top:auto;width:100%}
.rules div{flex:1;background:#F6F1E7;color:#171E27;border-radius:4mm;padding:4mm 3mm;font-size:4.6mm;line-height:1.25}
.rules b{display:block;font-size:7mm;color:#F26A21}
.print{position:fixed;right:16px;bottom:16px;background:#F26A21;color:#fff;border:0;border-radius:30px;padding:14px 22px;font:700 18px Outfit,sans-serif;cursor:pointer}
@media print{html,body{background:none}.sheet{margin:0;box-shadow:none}.print{display:none}}
</style></head><body>
<div class="sheet">
  <img class="banner" src="/admin/banner.jpg" alt="Dot Board">
  <h1>D<span class="o">o</span>t Board Runner</h1>
  <p class="tag">Play the game · win shawarma</p>
  <div class="qr">${svg}</div>
  <p class="scan">Scan to play · Android &amp; iPhone</p>
  <p class="url">${esc(url)}</p>
  <div class="rules">
    <div><b>3 runs</b>every day, free</div>
    <div><b>₹1 off</b>for every golden shawarma</div>
    <div><b>99 = free</b>shawarma on us</div>
    <div><b>Top 3</b>coin runners win any item weekly</div>
  </div>
</div>
<button class="print" onclick="print()">Print poster</button>
</body></html>`;
}
