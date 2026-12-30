// GET /play/ -> the web version of the game (iPhone / any browser): the Unity WebGL build.
// Files: WEB_DIST, else apps/api/web (Render: unpacked from the GitHub release by scripts/fetch-web.mjs),
// else apps/game-unity/Builds/Web (a local `Dot Board > Build Web`).
// Build/*.gz are sent as they are with Content-Encoding: gzip (the phone unpacks them natively).
import express, { type Express, type Request, type Response } from 'express';
import { existsSync } from 'fs';
import { join } from 'path';

const TYPES: Record<string, string> = {
  '.wasm': 'application/wasm',
  '.js': 'application/javascript; charset=utf-8',
  '.data': 'application/octet-stream',
  '.symbols.json': 'application/json',
};

export function webDir(root: string): string | null {
  const dirs = process.env.WEB_DIST ? [process.env.WEB_DIST] : [join(root, '..', 'web'), join(root, '..', '..', 'game-unity', 'Builds', 'Web')];
  return dirs.find((d) => existsSync(join(d, 'index.html'))) ?? null;
}

export function mountWeb(app: Express, root: string) {
  const statics = new Map<string, express.Handler>();
  app.use('/play', (req: Request, res: Response, next) => {
    // /play -> /play/ (the page loads Build/... relative to itself)
    const [path, query] = req.originalUrl.split('?');
    if (path === '/play') return res.redirect(301, '/play/' + (query ? '?' + query : ''));
    const dir = webDir(root);
    if (!dir) {
      if (req.path !== '/' && req.path !== '/index.html') return res.status(404).end();
      res.setHeader('Content-Type', 'text/html; charset=utf-8');
      res.setHeader('Cache-Control', 'no-cache');
      return res.send(comingSoon());
    }
    let serve = statics.get(dir);
    if (!serve) {
      serve = express.static(dir, {
        index: 'index.html',
        fallthrough: false,
        setHeaders(r, path) {
          if (path.endsWith('.gz')) {
            const base = path.slice(0, -3);
            const ext = Object.keys(TYPES).find((e) => base.endsWith(e));
            r.setHeader('Content-Encoding', 'gzip');
            r.setHeader('Content-Type', ext ? TYPES[ext] : 'application/octet-stream');
          } else if (path.endsWith('.wasm')) r.setHeader('Content-Type', 'application/wasm');
          // Build/ file names change with every build (hashes): keep them a year; the page itself never
          r.setHeader('Cache-Control', /[\\/]Build[\\/]/.test(path) ? 'public, max-age=31536000, immutable' : 'no-cache');
        },
      });
      statics.set(dir, serve);
    }
    serve(req, res, next);
  });
}

function comingSoon() {
  return `<!doctype html><html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>Dot Board</title>
<style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#171E27;color:#F6F1E7;font:18px system-ui,sans-serif;text-align:center;padding:20px}</style>
</head><body><div><h1>Dot Board</h1><p>The iPhone version is coming soon.<br>Ask at the counter.</p></div></body></html>`;
}
