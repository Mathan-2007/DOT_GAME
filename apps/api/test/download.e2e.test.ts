// /download install page + APK file (no database needed).
import express from 'express';
import request from 'supertest';
import { mkdtempSync, writeFileSync, rmSync } from 'fs';
import { tmpdir } from 'os';
import { join } from 'path';
import { mountDownload } from '../src/download/download';

describe('/download', () => {
  const dir = mkdtempSync(join(tmpdir(), 'dl-'));
  const apk = join(dir, 'DotBoard.apk');
  const app = express();
  beforeAll(() => {
    process.env.APK_PATH = apk;
    mountDownload(app, __dirname);
  });
  afterAll(() => {
    delete process.env.APK_PATH;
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

  it('prints a poster whose QR points at this server', async () => {
    const page = await request(app).get('/poster').set('Host', 'shop.example.com');
    expect(page.status).toBe(200);
    expect(page.text).toContain('http://shop.example.com/download');
    expect(page.text).toContain('<svg');
    const svg = await request(app).get('/download/qr.svg');
    expect(svg.headers['content-type']).toContain('image/svg+xml');
  });
});
