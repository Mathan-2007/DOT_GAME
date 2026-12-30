// /download install page + APK file (no database needed).
import express from 'express';
import request from 'supertest';
import { mkdirSync, mkdtempSync, writeFileSync, rmSync } from 'fs';
import { gzipSync } from 'zlib';
import { tmpdir } from 'os';
import { join } from 'path';
import { mountDownload } from '../src/download/download';

describe('/download', () => {
  const dir = mkdtempSync(join(tmpdir(), 'dl-'));
  const apk = join(dir, 'DotBoard.apk');
  const app = express();
  const web = join(dir, 'web');
  beforeAll(() => {
    process.env.APK_PATH = apk;
    process.env.WEB_DIST = web; // empty until the web test builds it
    mountDownload(app, __dirname);
  });
  afterAll(() => {
    delete process.env.APK_PATH;
    delete process.env.WEB_DIST;
    rmSync(dir, { recursive: true, force: true });
  });

  it('says "coming soon" before the APK is built', async () => {
    const page = await request(app).get('/download');
    expect(page.status).toBe(200);
    expect(page.text).toContain('Coming soon');
    expect((await request(app).get('/download/DotBoard.apk')).body.code).toBe('APK_NOT_BUILT');
  });

  it('serves the page and the APK once it exists', async () => {
    writeFileSync(apk, Buffer.alloc(2 * 1048576, 1));
    const page = await request(app).get('/download/');
    expect(page.text).toContain('href="/download/DotBoard.apk"');
    expect(page.text).toContain('2 MB');
    expect(page.text).toMatch(/updated \w{3} \d{1,2} \w{3} \d{4}, \d{1,2}:\d{2} (AM|PM)/);
    const file = await request(app).get('/download/DotBoard.apk');
    expect(file.status).toBe(200);
    expect(file.headers['content-type']).toBe('application/vnd.android.package-archive');
    expect(file.headers['content-disposition']).toContain('DotBoard.apk');
  });

  it('redirects to APK_URL on a cloud server without the file', async () => {
    process.env.APK_PATH = join(dir, 'missing.apk');
    process.env.APK_URL = 'https://example.com/releases/latest/download/DotBoard.apk';
    const cloud = express();
    mountDownload(cloud, __dirname);
    delete process.env.APK_URL;
    process.env.APK_PATH = apk;
    expect((await request(cloud).get('/download')).text).toContain('Download the app');
    const file = await request(cloud).get('/download/DotBoard.apk');
    expect(file.status).toBe(302);
    expect(file.headers.location).toBe('https://example.com/releases/latest/download/DotBoard.apk');
  });

  it('tells the app the latest version for in-app updates', async () => {
    delete process.env.APP_REPO;
    expect((await request(app).get('/download/latest.json').set('Host', 'shop.example.com')).body).toEqual({ version: null, url: null });
    process.env.APP_VERSION = '1.2.3';
    const r = await request(app).get('/download/latest.json').set('Host', 'shop.example.com');
    delete process.env.APP_VERSION;
    expect(r.body).toEqual({ version: '1.2.3', url: 'http://shop.example.com/download/DotBoard.apk' });
  });

  it('serves the web game at /play/ and sends iPhones there', async () => {
    const iphone = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148 Safari/604.1';
    const android = 'Mozilla/5.0 (Linux; Android 14; SM-A146B) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36';
    // not built yet: iPhones stay on the page, /play says coming soon
    expect((await request(app).get('/download').set('User-Agent', iphone)).status).toBe(200);
    expect((await request(app).get('/play/')).text).toContain('coming soon');
    expect((await request(app).get('/play/Build/x.wasm.gz')).status).toBe(404);

    mkdirSync(join(web, 'Build'), { recursive: true });
    writeFileSync(join(web, 'index.html'), '<!doctype html><title>Dot Board</title><canvas id="game"></canvas>');
    writeFileSync(join(web, 'Build', 'abc.wasm.gz'), gzipSync(Buffer.from('wasm!')));
    writeFileSync(join(web, 'Build', 'abc.framework.js.gz'), gzipSync(Buffer.from('var x=1')));

    const go = await request(app).get('/download').set('User-Agent', iphone);
    expect(go.status).toBe(302);
    expect(go.headers.location).toBe('/play/');
    const page = await request(app).get('/download').set('User-Agent', android);
    expect(page.status).toBe(200);
    expect(page.text).toContain('href="/play/"');

    expect((await request(app).get('/play')).headers.location).toBe('/play/');
    const index = await request(app).get('/play/');
    expect(index.status).toBe(200);
    expect(index.text).toContain('<canvas id="game">');
    expect(index.headers['cache-control']).toBe('no-cache');
    const wasm = await request(app).get('/play/Build/abc.wasm.gz');
    expect(wasm.headers['content-encoding']).toBe('gzip');
    expect(wasm.headers['content-type']).toBe('application/wasm');
    expect(wasm.headers['cache-control']).toContain('immutable');
    const js = await request(app).get('/play/Build/abc.framework.js.gz');
    expect(js.headers['content-type']).toContain('application/javascript');
    expect(js.text).toBe('var x=1'); // unpacked by the client, as a browser does
    expect((await request(app).get('/play/Build/missing.data.gz')).status).toBe(404);
  });

  it('prints a poster whose QR points at this server', async () => {
    const page = await request(app).get('/poster').set('Host', 'shop.example.com');
    expect(page.status).toBe(200);
    expect(page.text).toContain('http://shop.example.com/download');
    expect(page.text).toContain('<svg');
    const svg = await request(app).get('/download/qr.svg');
    expect(svg.headers['content-type']).toContain('image/svg+xml');
  });
});
