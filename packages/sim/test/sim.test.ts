import { DEFAULT_CONFIG, Level, distAt, timeAtDist, speedAt, validateRun, perfectReport, difficulty, mergeConfig } from '../src';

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
