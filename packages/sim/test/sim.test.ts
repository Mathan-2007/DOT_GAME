import {
  DEFAULT_CONFIG,
  LEGACY_CONFIG_V2,
  Level,
  distAt,
  timeAtDist,
  speedAt,
  validateRun,
  perfectReport,
  difficulty,
  mergeConfig,
  obstacleLength,
  upgradeConfig,
  stripFeatures,
  powerWindows,
} from '../src';

describe('curves', () => {
  it('speed rises smoothly with no jumps', () => {
    let prev = speedAt(0);
    for (let t = 0.1; t < 600; t += 0.1) {
      const s = speedAt(t);
      expect(s).toBeGreaterThan(prev);
      expect(s - prev).toBeLessThan(0.03); // never more than 0.3 m/s per second
      prev = s;
    }
  });
  it('timeAtDist inverts distAt', () => {
    for (const t of [0.5, 7, 45, 200, 700]) expect(timeAtDist(distAt(t))).toBeCloseTo(t, 5);
  });
  it('difficulty goes 0 -> 1', () => {
    expect(difficulty(0)).toBe(0);
    expect(difficulty(1000)).toBeGreaterThan(0.99);
  });
});

describe('level generator', () => {
  it('is deterministic for a seed', () => {
    const a = new Level(7).ensure(5000);
    const b = new Level(7).ensure(5000);
    expect(a.rows).toEqual(b.rows);
    expect(a.shawarmas).toEqual(b.shawarmas);
  });
  it('always leaves a passable lane', () => {
    const lv = new Level(99).ensure(20000);
    for (const r of lv.rows) expect(r.lanes.some((k) => k !== 'truck')).toBe(true);
  });
  it('the run is endless: shawarmas keep coming, just rarer', () => {
    const lv = new Level(3).ensure(200000);
    expect(lv.shawarmas.length).toBeGreaterThan(100);
    expect(lv.shawarmas.length).toBeLessThan(DEFAULT_CONFIG.shawarma.max);
  });
  it('shawarma gaps grow smoothly', () => {
    const lv = new Level(11).ensure(60000);
    const times = lv.shawarmas.map((s) => timeAtDist(s.z));
    const gaps = times.slice(1).map((t, i) => t - times[i]);
    const early = gaps.slice(0, 5).reduce((a, b) => a + b) / 5;
    const late = gaps.slice(-5).reduce((a, b) => a + b) / 5;
    expect(late).toBeGreaterThan(early);
  });
});

describe('validator', () => {
  it('accepts a perfect run', () => {
    const rep = perfectReport(5, 90_000);
    const v = validateRun(5, rep, 91_000);
    expect(v.reasons).toEqual([]);
    expect(v.ok).toBe(true);
    expect(v.score).toBe(rep.pickups.length);
    expect(v.score).toBeGreaterThan(5);
  });
  it('accepts a run that missed some shawarmas', () => {
    const rep = perfectReport(5, 90_000);
    rep.pickups = rep.pickups.filter((_, i) => i % 2 === 0);
    expect(validateRun(5, rep, 91_000).ok).toBe(true);
  });
  it('rejects a speed hack (duration longer than real time)', () => {
    const rep = perfectReport(5, 90_000);
    expect(validateRun(5, rep, 40_000).reasons).toContain('duration_exceeds_wall_clock');
  });
  it('rejects fake timing', () => {
    const rep = perfectReport(5, 90_000);
    rep.pickups[2].tMs += 2000;
    expect(validateRun(5, rep, 91_000).reasons).toContain('shawarma_bad_timing');
  });
  it('rejects wrong lane', () => {
    const rep = perfectReport(5, 90_000);
    rep.pickups[1].lane = (rep.pickups[1].lane + 1) % 3;
    expect(validateRun(5, rep, 91_000).reasons).toContain('shawarma_wrong_lane');
  });
  it('rejects duplicated pickups', () => {
    const rep = perfectReport(5, 90_000);
    rep.pickups.push(rep.pickups[0]);
    expect(validateRun(5, rep, 91_000).ok).toBe(false);
  });
  it('rejects a log built for another seed', () => {
    const rep = perfectReport(6, 90_000);
    expect(validateRun(5, rep, 91_000).ok).toBe(false);
  });
});

describe('config merge', () => {
  it('only changes known keys with the right type', () => {
    const c = mergeConfig(DEFAULT_CONFIG, { shawarma: { gapPerShawarma: 0.25, evil: 1 }, speed: { base: 'x' } });
    expect(c.shawarma.gapPerShawarma).toBe(0.25);
    expect((c.shawarma as any).evil).toBeUndefined();
    expect(c.speed.base).toBe(DEFAULT_CONFIG.speed.base); // a wrong type is ignored
  });
});

describe('trams and power-ups (config v3)', () => {
  it('v2 tracks are unchanged by the v3 code (no trams, no power-ups)', () => {
    const lv = new Level(42, LEGACY_CONFIG_V2).ensure(20000);
    expect(lv.rows.some((r) => r.lanes.includes('train'))).toBe(false);
    expect(lv.powers.length).toBe(0);
    expect(lv.air.length).toBe(0);
    // same main random stream: every v3 row that has no tram matches the v2 kinds up to the first tram
    const v3 = new Level(42).ensure(20000);
    const firstTrain = v3.rows.findIndex((r) => r.lanes.includes('train'));
    expect(firstTrain).toBeGreaterThan(0);
    expect(v3.rows.slice(0, firstTrain)).toEqual(lv.rows.slice(0, firstTrain));
  });
  it('makes trams, all four power-ups and a sky trail for every jetpack', () => {
    const lv = new Level(5).ensure(distAt(600));
    expect(lv.rows.filter((r) => r.lanes.includes('train')).length).toBeGreaterThan(50);
    for (const k of ['jetpack', 'shoes', 'magnet', 'shield']) expect(lv.powers.some((p) => p.kind === k)).toBe(true);
    const jets = lv.powers.filter((p) => p.kind === 'jetpack');
    for (const j of jets) {
      const t = timeAtDist(j.z);
      const trail = lv.air.filter((a) => a.z > j.z && a.z < distAt(t + DEFAULT_CONFIG.powerups!.jetpackS));
      expect(trail.length).toBeGreaterThan(10);
    }
  });
  it('nothing is placed inside a tram, and the next row starts after it', () => {
    const lv = new Level(8).ensure(distAt(900));
    for (let i = 0; i + 1 < lv.rows.length; i++) {
      const r = lv.rows[i];
      for (let l = 0; l < 3; l++) if (r.lanes[l] === 'train') expect(lv.rows[i + 1].z).toBeGreaterThan(r.z + obstacleLength('train', DEFAULT_CONFIG));
    }
    const inTram = (lane: number, z: number) =>
      lv.rows.some((r) => r.lanes[lane] === 'train' && z >= r.z && z <= r.z + obstacleLength('train', DEFAULT_CONFIG));
    for (const s of lv.shawarmas) expect(inTram(s.lane, s.z)).toBe(false);
    for (const p of lv.powers) expect(inTram(p.lane, p.z)).toBe(false);
  });
  it('power-ups never come during a flight; item lists stay sorted by distance', () => {
    const lv = new Level(77).ensure(distAt(900));
    const c = DEFAULT_CONFIG.powerups!;
    for (let i = 0; i + 1 < lv.powers.length; i++) {
      const gap = timeAtDist(lv.powers[i + 1].z) - timeAtDist(lv.powers[i].z);
      expect(gap).toBeGreaterThan(lv.powers[i].kind === 'jetpack' ? c.jetpackS : c.gapBase - 1);
    }
    for (const list of [lv.coins, lv.air, lv.powers, lv.shawarmas]) for (let i = 1; i < list.length; i++) expect(list[i].z).toBeGreaterThanOrEqual(list[i - 1].z);
  });
  it('accepts a perfect v3 run with power-ups and sky coins', () => {
    const rep = perfectReport(9, 240_000);
    expect(rep.powers!.length).toBeGreaterThan(5);
    expect(rep.air!.length).toBeGreaterThan(10);
    const v = validateRun(9, rep, 241_000);
    expect(v.reasons).toEqual([]);
    expect(v.coins).toBe(rep.coins.length + rep.air!.length);
  });
  it('sky coins without the jetpack are rejected', () => {
    const rep = perfectReport(9, 240_000);
    const lv = new Level(9).ensure(distAt(240));
    rep.powers = rep.powers!.filter((p) => lv.powers[p.i].kind !== 'jetpack');
    expect(validateRun(9, rep, 241_000).reasons).toContain('air_not_allowed');
  });
  it('coin magnet: coins from another lane count only while the magnet is on', () => {
    const seed = 21;
    const lv = new Level(seed).ensure(distAt(400));
    const mag = lv.powers.find((p) => p.kind === 'magnet')!;
    expect(mag).toBeDefined();
    const rep = perfectReport(seed, 400_000);
    const w = powerWindows(lv, rep.powers!, DEFAULT_CONFIG).magnet[0];
    const inside = rep.coins.find((c) => c.tMs > w[0] + 500 && c.tMs < w[1] - 500)!;
    const outside = rep.coins.find((c) => c.tMs > w[1] + 2000)!;
    inside.lane = (inside.lane + 1) % 3;
    expect(validateRun(seed, rep, 401_000).reasons).toEqual([]);
    outside.lane = (outside.lane + 1) % 3;
    expect(validateRun(seed, rep, 401_000).reasons).toContain('coin_wrong_lane');
    // no magnet picked up = no lane freedom
    const rep2 = perfectReport(seed, 400_000);
    rep2.powers = rep2.powers!.filter((p) => p.i !== mag.i);
    const c2 = rep2.coins.find((c) => c.tMs > w[0] + 500 && c.tMs < w[1] - 500)!;
    c2.lane = (c2.lane + 1) % 3;
    expect(validateRun(seed, rep2, 401_000).reasons).toContain('coin_wrong_lane');
  });
  it('fake power-up pickups are rejected', () => {
    const rep = perfectReport(9, 240_000);
    rep.powers![0].tMs += 3000;
    expect(validateRun(9, rep, 241_000).reasons).toContain('power_bad_timing');
  });
  it('power-ups sent for a v2 run are unknown', () => {
    const rep = perfectReport(9, 120_000, LEGACY_CONFIG_V2);
    expect(validateRun(9, rep, 121_000, LEGACY_CONFIG_V2).ok).toBe(true);
    rep.powers = [{ i: 0, tMs: 9000, lane: 1 }];
    expect(validateRun(9, rep, 121_000, LEGACY_CONFIG_V2).reasons).toContain('power_unknown_index');
  });
  it('upgradeConfig adds the v3 sections, stripFeatures removes them', () => {
    const up = upgradeConfig({ ...LEGACY_CONFIG_V2, version: 30 });
    expect(up.version).toBe(30);
    expect(up.trains).toEqual(DEFAULT_CONFIG.trains);
    expect(up.powerups).toEqual(DEFAULT_CONFIG.powerups);
    const keep = upgradeConfig({ ...DEFAULT_CONFIG, trains: { ...DEFAULT_CONFIG.trains!, chance: 0.9 } });
    expect(keep.trains!.chance).toBe(0.9);
    const st = stripFeatures(DEFAULT_CONFIG);
    expect(st.trains).toBeUndefined();
    expect(new Level(3, st).ensure(5000).rows).toEqual(new Level(3, LEGACY_CONFIG_V2).ensure(5000).rows);
  });
});
