// Puts the web version of the game (iPhone / browser) in apps/api/web, which the API serves at /play/.
// The web build is not in git (tens of MB per version): it is the DotBoardWeb.tar asset of the latest
// GitHub release of APP_REPO, next to DotBoard.apk. Runs at the end of `npm run build`, but only on
// Render (RENDER=true) or when FETCH_WEB=1; never fails the build (the game page just stays "coming soon").
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const out = join(root, 'apps', 'api', 'web');
const repo = process.env.APP_REPO;
const url = process.env.WEB_TAR_URL ?? (repo ? `https://github.com/${repo}/releases/latest/download/DotBoardWeb.tar` : null);

if (!(process.env.RENDER || process.env.FETCH_WEB)) process.exit(0);
if (!url) { console.warn('[fetch-web] no APP_REPO / WEB_TAR_URL: skipped'); process.exit(0); }

try {
  const res = await fetch(url, { redirect: 'follow', signal: AbortSignal.timeout(120_000) });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  const tar = join(root, 'apps', 'api', 'web.tar');
  writeFileSync(tar, Buffer.from(await res.arrayBuffer()));
  const tmp = out + '.new';
  rmSync(tmp, { recursive: true, force: true });
  mkdirSync(tmp, { recursive: true });
  execFileSync('tar', ['-xf', tar, '-C', tmp, '--no-same-owner']);
  rmSync(tar, { force: true });
  if (!existsSync(join(tmp, 'index.html'))) throw new Error('no index.html in the archive');
  rmSync(out, { recursive: true, force: true });
  renameSync(tmp, out);
  console.log(`[fetch-web] web game ready in ${out}`);
} catch (e) {
  console.warn(`[fetch-web] could not fetch the web game (${e.message}): /play stays "coming soon"`);
}
