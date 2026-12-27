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
});
