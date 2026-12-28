import { useEffect, useMemo, useState } from 'react';
import { GameConfig, Rewards, ScoreStats, Session, api, errorText, fmtPhone } from '../api';
import { ErrorLine, useToast } from '../ui/kit';

/* ------------------------------------------------------------------ difficulty presets
 * Two simple choices instead of 20 numbers:
 *   how hard the road is (5 steps) and how often shawarmas come (3 steps).
 * "Normal" + "Normal" = the tuned default where most players stop around 30.
 * Every choice saves straight away (no Save button).
 */
const LEVELS = [
  { id: -2, name: 'Very easy', note: 'Speed climbs slowly, lots of free lanes' },
  { id: -1, name: 'Easy', note: 'A bit slower, fewer blocked lanes' },
  { id: 0, name: 'Normal', note: 'Tuned: most players stop around 30' },
  { id: 1, name: 'Hard', note: 'Speed climbs faster, more blocked lanes' },
  { id: 2, name: 'Very hard', note: 'Fast and crowded, very few pass 30' },
];
const FREQ = [
  { id: -1, name: 'More often', note: 'Higher scores, bigger discounts' },
  { id: 0, name: 'Normal', note: 'Default' },
  { id: 1, name: 'Less often', note: 'Lower scores, smaller discounts' },
];
const r3 = (x: number) => Math.round(x * 1000) / 1000;
/** Speed rises in a straight line: start speed + a steady gain every second (gain 0 = no early jump). */
function presetValues(level: number, freq: number): Record<string, number> {
  return {
    'speed.base': r3(13 + 1 * level),
    'speed.gain': 0,
    'speed.drift': r3(0.1 + 0.025 * level),
    'density.twoLaneGain': r3(0.5 + 0.08 * level),
    'density.tripleGain': r3(0.35 + 0.08 * level),
    'density.rowGapBase': r3(1.25 - 0.08 * level),
    'shawarma.gapBase': r3(3.6 + 0.6 * freq),
    'shawarma.gapPerShawarma': r3(0.1 + 0.03 * freq),
  };
}
const LEVEL_KEYS = ['speed.base', 'speed.gain', 'speed.drift', 'density.twoLaneGain', 'density.tripleGain', 'density.rowGapBase'];
const FREQ_KEYS = ['shawarma.gapBase', 'shawarma.gapPerShawarma'];

const get = (cfg: any, path: string): number => path.split('.').reduce((o, k) => o?.[k], cfg);
function detect(cfg: GameConfig, keys: string[], options: { id: number }[], kind: 'level' | 'freq'): number | null {
  for (const o of options) {
    const want = kind === 'level' ? presetValues(o.id, 0) : presetValues(0, o.id);
    if (keys.every((k) => Math.abs(get(cfg, k) - want[k]) < 1e-6)) return o.id;
  }
  return null; // hand-tuned numbers
}
function unflatten(entries: [string, number][]) {
  const out: any = {};
  for (const [path, v] of entries) {
    const keys = path.split('.');
    let o = out;
    keys.slice(0, -1).forEach((k) => (o = o[k] ??= {}));
    o[keys[keys.length - 1]] = v;
  }
  return out;
}

/* ------------------------------------------------------------------ plain-words maths */
/** Seconds a player who never crashes needs to collect n shawarmas. */
function secondsFor(n: number, c: { firstAt: number; gapBase: number; gapPer: number }) {
  return c.firstAt + (n - 1) * c.gapBase + (c.gapPer * (n - 1) * n) / 2;
}
const kmh = (ms: number) => Math.round(ms * 3.6);
function speedAt(t: number, s: { base: number; gain: number; tau: number; drift: number }) {
  return s.base + s.gain * (1 - Math.exp(-t / s.tau)) + s.drift * t;
}
const mins = (sec: number) => `${Math.floor(sec / 60)} min ${String(Math.round(sec % 60)).padStart(2, '0')} s`;

function Summary({ cfg, rewards }: { cfg: GameConfig; rewards: Rewards | null }) {
  const sp = { base: get(cfg, 'speed.base'), gain: get(cfg, 'speed.gain'), tau: get(cfg, 'speed.tau'), drift: get(cfg, 'speed.drift') };
  const sh = { firstAt: get(cfg, 'shawarma.firstAt'), gapBase: get(cfg, 'shawarma.gapBase'), gapPer: get(cfg, 'shawarma.gapPerShawarma') };
  const price = rewards?.price ?? 99;
  const cost = rewards?.cost ?? 35;
  return (
    <ul className="facts">
      <li>
        Starts at <b>{kmh(speedAt(0, sp))} km/h</b>, after 1 minute <b>{kmh(speedAt(60, sp))} km/h</b>, after 5 minutes <b>{kmh(speedAt(300, sp))} km/h</b>.
      </li>
      <li>
        A player who never crashes has <b>20 shawarmas after {mins(secondsFor(20, sh))}</b> (at {kmh(speedAt(secondsFor(20, sh), sp))} km/h) and{' '}
        <b>30 after {mins(secondsFor(30, sh))}</b> (at {kmh(speedAt(secondsFor(30, sh), sp))} km/h). The speed keeps climbing every second, so high scores get very hard.
      </li>
      <li>
        At 30 the customer pays <b>₹{price - 30}</b> for a ₹{price} shawarma (it costs you ₹{cost} to make).
      </li>
    </ul>
  );
}

export function RealPlayers({ stats }: { stats: ScoreStats | null }) {
  if (!stats) return <div className="muted">Loading…</div>;
  if (stats.runs === 0) return <div className="muted">No runs in this time yet. Come back after customers play.</div>;
  const max = Math.max(1, ...stats.buckets.map((b) => b.n));
  const verdict =
    stats.median > 30
      ? { tone: 'bad', text: `Half the runs pass ${stats.median}. Too easy: choose Hard or "Less often".` }
      : stats.p90 < 10
        ? { tone: 'warn', text: 'Most runs end before 10 shawarmas. If customers find it too hard, choose Easy.' }
        : { tone: 'ok', text: `Good: half the runs end before ${stats.median}, 9 in 10 before ${stats.p90}.` };
  return (
    <div className="real">
      <p>
        <b>{stats.runs} runs</b>. Half end before <b>{stats.median}</b> shawarmas, 9 in 10 before <b>{stats.p90}</b>. Best run: <b>{stats.best}</b>. Average discount:{' '}
        <b>₹{stats.avgOff}</b>.
      </p>
      <div className="bars" role="img" aria-label="How many runs ended in each score range">
        {stats.buckets.map((b) => (
          <div key={b.label} className="bar-col">
            <div className="bar-n">{b.n}</div>
            <div className="bar-track">
              <div className="bar" style={{ height: `${Math.max(3, (100 * b.n) / max)}%` }} />
            </div>
            <div className="bar-label">{b.label}</div>
          </div>
        ))}
      </div>
      <div className="muted small center">shawarmas in a run</div>
      <div className={`verdict verdict-${verdict.tone}`}>{verdict.text}</div>
    </div>
  );
}

/** The raw numbers, folded away. */
const LABELS: Record<string, string> = {
  'speed.base': 'Start speed (m/s)',
  'speed.gain': 'Extra speed it builds up to (m/s)',
  'speed.tau': 'How fast speed builds (s)',
  'speed.drift': 'Slow extra speed per second',
  'density.tau': 'How fast obstacles get busier (s)',
  'density.twoLaneBase': 'Two-lane walls at the start (0-1)',
  'density.twoLaneGain': 'Two-lane walls added later (0-1)',
  'density.tripleGain': 'Hard rows added later (0-1)',
  'density.rowGapBase': 'Gap between rows at the start (s)',
  'density.rowGapGain': 'Gap shrinks by (s)',
  'density.truckExtra': 'Extra gap after a truck (m)',
  'density.truckLen': 'Truck length (m)',
  'shawarma.firstAt': 'First shawarma at (s)',
  'shawarma.gapBase': 'Time between shawarmas at the start (s)',
  'shawarma.gapPerShawarma': 'Each shawarma makes the next one later by (s)',
  'shawarma.leadFraction': 'Shawarma placement lead (0-1)',
  'coins.chance': 'Chance a row has coins (0-1)',
  'coins.perRow': 'Coins in a coin line',
  'coins.spacing': 'Space between coins (m)',
  'coins.dailyCap': 'Most coins a player can earn in a day',
};
function flatten(o: any, prefix = ''): [string, number][] {
  return Object.entries(o).flatMap(([k, v]) =>
    typeof v === 'object' && v !== null ? flatten(v, prefix + k + '.') : typeof v === 'number' ? ([[prefix + k, v]] as [string, number][]) : [],
  );
}

function Difficulty({ rewards }: { rewards: Rewards | null }) {
  const [cfg, setCfg] = useState<GameConfig | null>(null);
  const [stats, setStats] = useState<ScoreStats | null>(null);
  const [days, setDays] = useState(7);
  const [edit, setEdit] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const toast = useToast();

  useEffect(() => {
    api.config().then(setCfg, (e) => setError(errorText(e)));
  }, []);
  useEffect(() => {
    api.scores(days).then(setStats, () => setStats(null));
  }, [days]);

  const curLevel = useMemo(() => (cfg ? detect(cfg, LEVEL_KEYS, LEVELS, 'level') : null), [cfg]);
  const curFreq = useMemo(() => (cfg ? detect(cfg, FREQ_KEYS, FREQ, 'freq') : null), [cfg]);
  const fields = useMemo(
    () => (cfg ? flatten(cfg).filter(([k]) => k.includes('.') && !k.startsWith('validation.') && k !== 'shawarma.max') : []),
    [cfg],
  );

  if (error) return <ErrorLine text={error} />;
  if (!cfg) return <div className="muted">Loading…</div>;

  /** Saves straight away: every phone uses it from its next run. */
  const save = async (entries: [string, number][], what: string) => {
    if (saving || !entries.length) return;
    setSaving(true);
    try {
      const next = await api.publishConfig(unflatten(entries));
      setCfg(next);
      setEdit({});
      toast(`${what} saved. Every player gets it from their next run.`);
    } catch (e) {
      toast(errorText(e), 'bad');
    }
    setSaving(false);
  };
  const pickLevel = (id: number) => id !== curLevel && save(LEVEL_KEYS.map((k) => [k, presetValues(id, 0)[k]]), `Road: ${LEVELS.find((l) => l.id === id)!.name}`);
  const pickFreq = (id: number) => id !== curFreq && save(FREQ_KEYS.map((k) => [k, presetValues(0, id)[k]]), `Shawarmas: ${FREQ.find((f) => f.id === id)!.name}`);
  const saveField = (k: string, v: number) => {
    const raw = edit[k];
    if (raw === undefined) return;
    const n = Number(raw);
    if (raw.trim() === '' || !Number.isFinite(n)) return setEdit(({ [k]: _, ...rest }) => rest);
    if (n !== v) save([[k, n]], LABELS[k] ?? k);
    else setEdit(({ [k]: _, ...rest }) => rest);
  };

  return (
    <section className="card">
      <header className="row between">
        <h2>How hard is the game?</h2>
        <span className="muted small">{saving ? 'Saving…' : `Saved · version ${cfg.version}`}</span>
      </header>
      <p className="muted small">Tap a choice: it saves at once and every player gets it from their next run (a run already going keeps its rules).</p>

      <div className="choice-label">Road</div>
      <div className="choices five">
        {LEVELS.map((l) => (
          <button key={l.id} className={`choice ${curLevel === l.id ? 'on' : ''}`} disabled={saving} onClick={() => pickLevel(l.id)}>
            <span className="choice-name">{l.name}</span>
            <span className="choice-note">{l.note}</span>
          </button>
        ))}
      </div>
      {curLevel === null && <div className="muted small">The road numbers were changed by hand (Custom). Tap a level to reset them.</div>}

      <div className="choice-label">Shawarmas</div>
      <div className="choices three">
        {FREQ.map((f) => (
          <button key={f.id} className={`choice ${curFreq === f.id ? 'on' : ''}`} disabled={saving} onClick={() => pickFreq(f.id)}>
            <span className="choice-name">{f.name}</span>
            <span className="choice-note">{f.note}</span>
          </button>
        ))}
      </div>

      <h3>What this means</h3>
      <Summary cfg={cfg} rewards={rewards} />

      <div className="row between real-head">
        <h3>How far real players get</h3>
        <span className="day-pick">
          {[1, 7, 30].map((d) => (
            <button key={d} className={`chip ${days === d ? 'on' : ''}`} onClick={() => setDays(d)}>
              {d === 1 ? 'Today' : `${d} days`}
            </button>
          ))}
        </span>
      </div>
      <RealPlayers stats={stats} />

      <details className="advanced">
        <summary>Advanced numbers (for the developer)</summary>
        <p className="muted small">Each number saves when you leave the box (or press Enter).</p>
        {fields.map(([k, v]) => (
          <label key={k} className="cfg-row">
            <span>{LABELS[k] ?? k}</span>
            <input
              className={`text-input num ${edit[k] !== undefined ? 'changed' : ''}`}
              inputMode="decimal"
              value={edit[k] ?? String(v)}
              onChange={(e) => setEdit({ ...edit, [k]: e.target.value })}
              onBlur={() => saveField(k, v)}
              onKeyDown={(e) => e.key === 'Enter' && (e.target as HTMLInputElement).blur()}
            />
          </label>
        ))}
      </details>
    </section>
  );
}

export function Settings({ session, onSignOut }: { session: Session; onSignOut: () => void }) {
  const [rewards, setRewards] = useState<Rewards | null>(null);
  useEffect(() => {
    api.rewards().then(setRewards, () => {});
  }, []);
  const examples = [1, 10, 25, 40, 53];

  return (
    <div className="settings">
      <section className="card">
        <h2>Rewards</h2>
        {rewards && (
          <>
            <p>
              Every shawarma collected in the day's best run takes <b>₹{rewards.perShawarma} off</b> the ₹{rewards.price} shawarma. {rewards.price} or more ={' '}
              <b>1 free shawarma</b> (max {rewards.freeDailyCap} a day for the whole shop, then ₹{rewards.price - 1} off).
            </p>
            <table className="table">
              <thead>
                <tr>
                  <th>Best run</th>
                  <th>Discount</th>
                  <th>Customer pays</th>
                </tr>
              </thead>
              <tbody>
                {examples.map((n) => (
                  <tr key={n}>
                    <td>{n} shawarma{n === 1 ? '' : 's'}</td>
                    <td>₹{n * rewards.perShawarma} off</td>
                    <td>
                      <b>₹{rewards.price - n * rewards.perShawarma}</b>
                    </td>
                  </tr>
                ))}
                <tr>
                  <td>{rewards.price}+ shawarmas</td>
                  <td>Free</td>
                  <td>
                    <b>₹0</b>
                  </td>
                </tr>
                <tr>
                  <td>Weekly coins, top {rewards.weekly.top}</td>
                  <td colSpan={2}>
                    <b>{rewards.weekly.reward}</b>: {rewards.weekly.items.join(', ')}
                  </td>
                </tr>
              </tbody>
            </table>
            <p className="muted small">
              Score rewards last {rewards.scoreVoucherHours} hours, weekly prizes {rewards.weekly.validHours} hours. To change the price or the ₹ per shawarma, ask the
              developer (apps/api/src/game/config.service.ts).
            </p>
          </>
        )}
      </section>

      <Difficulty rewards={rewards} />

      <section className="card">
        <h2>Signed in</h2>
        <p>
          {session.user.name} · {fmtPhone(session.user.phone)}
        </p>
        <p className="muted small">
          The panel signs you out after 12 hours. Staff sign in with their own phone number and Staff ID. In the app, staff tap “Play game” in this panel for unlimited
          practice runs.
        </p>
        <button className="btn ghost" onClick={onSignOut}>
          Sign out
        </button>
      </section>

    </div>
  );
}
