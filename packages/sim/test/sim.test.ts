import {
  DEFAULT_CONFIG,
  LEGACY_CONFIG_V2,
  LEGACY_CONFIG_V3,
  stripMotion,
  vehicleReach,
  meetTime,
  MOTION_DEFAULT,
  WEAVES,
  oncomingLead,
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
    const v3 = new Level(42, LEGACY_CONFIG_V3).ensure(20000);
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
    const lv = new Level(8, LEGACY_CONFIG_V3).ensure(distAt(900));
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
    const rep = perfectReport(9, 240_000, LEGACY_CONFIG_V3);
    expect(rep.powers!.length).toBeGreaterThan(5);
    expect(rep.air!.length).toBeGreaterThan(10);
    const v = validateRun(9, rep, 241_000, LEGACY_CONFIG_V3);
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

describe('moving vehicles, landing strips and weaves (config v4)', () => {
  const C = DEFAULT_CONFIG;
  const m = C.motion!;
  it('v3 tracks are unchanged by the v4 code', () => {
    const a = new Level(31, LEGACY_CONFIG_V3).ensure(20000);
    const b = new Level(31, stripMotion(C)).ensure(20000);
    expect(b.rows).toEqual(a.rows);
    expect(b.coins).toEqual(a.coins);
    expect(b.shawarmas).toEqual(a.shawarmas);
    expect(b.powers).toEqual(a.powers);
    expect(a.rows.some((r) => r.speeds)).toBe(false);
  });
  it('makes oncoming trams, trucks driving away, weaves and a shawarma at the end of every flight', () => {
    const lv = new Level(5).ensure(distAt(600));
    const speeds = lv.rows.flatMap((r) => (r.speeds ?? []).map((u, l) => ({ u, k: r.lanes[l], t: timeAtDist(r.z) })));
    const trams = speeds.filter((s) => s.u > 0);
    const trucks = speeds.filter((s) => s.u < 0);
    expect(trams.length).toBeGreaterThan(10);
    expect(trucks.length).toBeGreaterThan(10);
    for (const s of trams) {
      expect(s.k).toBe('train');
      expect(s.u).toBeGreaterThanOrEqual(m.tramSpeed);
      expect(s.u).toBeLessThanOrEqual(m.tramSpeed + m.tramJitter);
    }
    for (const s of trucks) {
      expect(s.k).toBe('truck');
      expect(-s.u).toBeLessThanOrEqual(0.3 * speedAt(s.t) + 1e-9);
    }
    const jets = lv.powers.filter((p) => p.kind === 'jetpack');
    expect(jets.length).toBeGreaterThan(2);
    for (const j of jets) {
      const tEnd = timeAtDist(j.z) + C.powerups!.jetpackS;
      const sky = lv.shawarmas.find((s) => s.sky && Math.abs(timeAtDist(s.z) - (tEnd - 0.4)) < 1e-6);
      expect(sky).toBeDefined();
      const trail = lv.air.filter((a) => a.z < sky!.z);
      expect(trail[trail.length - 1].lane).toBe(sky!.lane); // the trail leads straight to it
    }
    // weave rows: five coins in the lane pattern, each far enough apart to change lane
    let weaves = 0;
    for (let i = 0; i + 4 < lv.coins.length; i++) {
      const five = lv.coins.slice(i, i + 5);
      if (!WEAVES.some((p) => p.every((l, k) => five[k].lane === l))) continue;
      const gap = timeAtDist(five[1].z) - timeAtDist(five[0].z);
      if (gap < m.weaveGap - 0.01) continue;
      weaves++;
    }
    expect(weaves).toBeGreaterThan(3);
  });
  it('the jetpack lands on empty road: no obstacle anywhere in the landing strip', () => {
    for (const seed of [1, 2, 3, 4, 5, 6, 7, 8]) {
      const lv = new Level(seed).ensure(distAt(900));
      for (const j of lv.powers.filter((p) => p.kind === 'jetpack')) {
        const tEnd = timeAtDist(j.z) + C.powerups!.jetpackS;
        const a = distAt(tEnd - 0.5), b = distAt(tEnd + m.landClear);
        for (const r of lv.rows)
          for (let l = 0; l < 3; l++) {
            if (!r.lanes[l]) continue;
            const end = r.z + vehicleReach(r, l, C);
            expect(end < a || r.z >= b).toBe(true);
          }
      }
    }
  });
  it('an oncoming tram never drives through anything, and a truck driving away never drives into anything', () => {
    for (const seed of [11, 12, 13, 14]) {
      const lv = new Level(seed).ensure(distAt(900));
      lv.rows.forEach((r, i) => {
        for (let l = 0; l < 3; l++) {
          const u = r.speeds ? r.speeds[l] : 0;
          if (!u) continue;
          const tm = timeAtDist(r.z), tv = timeAtDist(Math.max(0, r.z - 180));
          if (u > 0) {
            // everything it drives over while on screen: from its meeting point to where it was first drawn
            const far = r.z + u * oncomingLead(tm, speedAt(tm), u, C) + C.trains!.len;
            for (let k = i + 1; k < lv.rows.length && lv.rows[k].z < far; k++) expect(lv.rows[k].lanes[l]).toBeNull();
            for (const it of [...lv.coins, ...lv.shawarmas, ...lv.powers])
              if (it.lane === l && !it.u && !(it as any).sky && it.z > r.z && it.z < far) throw new Error(`item inside an oncoming tram's path at ${it.z}`);
          } else {
            const from = r.z + u * (tm - tv) - 1;
            for (let k = i - 1; k >= 0 && lv.rows[k].z + 18 >= from; k--) expect(lv.rows[k].lanes[l]).toBeNull();
          }
          // the next row starts after the runner has passed it
          if (lv.rows[i + 1]) expect(lv.rows[i + 1].z).toBeGreaterThan(r.z + vehicleReach(r, l, C));
        }
      });
    }
  });
  it('coins on a moving tram roof meet the runner on the roof', () => {
    const lv = new Level(5).ensure(distAt(900));
    const moving = lv.coins.filter((c) => c.u);
    expect(moving.length).toBeGreaterThan(0);
    for (const c of moving) {
      const row = lv.rows.find((r) => r.speeds && r.speeds[c.lane] === c.u && r.lanes[c.lane] === 'train' && c.z > r.z && c.z < r.z + vehicleReach(r, c.lane, C))!;
      expect(row).toBeDefined();
      // where the tram is when the runner reaches the coin: the coin is on its roof
      const tc = timeAtDist(c.z);
      const near = row.z + c.u! * (timeAtDist(row.z) - tc);
      expect(c.z - near).toBeGreaterThan(1);
      expect(c.z - near).toBeLessThan(C.trains!.len);
    }
  });
  it('meetTime solves the meeting exactly', () => {
    for (const [z, u, tm] of [[300, 8, 20], [900, -5, 50], [120, 0, 7]]) {
      const t = meetTime(z, u, tm, C);
      expect(distAt(t) - (z + u * (tm - t))).toBeCloseTo(0, 6);
    }
  });
  it('item lists stay sorted; a perfect v4 run validates and an old app gets the v3 track', () => {
    const lv = new Level(44).ensure(distAt(600));
    for (const list of [lv.air, lv.powers, lv.shawarmas]) for (let i = 1; i < list.length; i++) expect(list[i].z).toBeGreaterThanOrEqual(list[i - 1].z);
    for (let i = 1; i < lv.coins.length; i++) expect(lv.coins[i].z).toBeGreaterThan(lv.coins[i - 1].z - 2);
    const rep = perfectReport(44, 400_000);
    expect(rep.pickups.some((p) => lv.shawarmas[p.i]?.sky)).toBe(true);
    expect(validateRun(44, rep, 401_000).reasons).toEqual([]);
    expect(upgradeConfig({ ...LEGACY_CONFIG_V3, version: 31 }).motion).toEqual(MOTION_DEFAULT);
    expect(stripFeatures(C).motion).toBeUndefined();
  });
});
