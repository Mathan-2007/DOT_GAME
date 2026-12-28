import { useCallback, useEffect, useState } from 'react';
import { RejectedRun, UserDetail, UserRow, WeeklyWinners, api, errorText, fmtDate, fmtDateTime, fmtDuration, fmtPhone } from '../api';
import { Confirm, Empty, ErrorLine, VoucherCard, usePoll, useToast } from '../ui/kit';

type Action = { title: string; body: string; yes: string; danger?: boolean; patch?: Parameters<typeof api.patchUser>[1]; remove?: boolean; done: string };

function PlayerDetail({ id, meId, onChanged, onRemoved }: { id: string; meId: string; onChanged: () => void; onRemoved: () => void }) {
  const [d, setD] = useState<UserDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [ask, setAsk] = useState<Action | null>(null);
  const toast = useToast();

  const load = useCallback(async () => {
    try {
      setD(await api.user(id));
      setError(null);
    } catch (e) {
      setError(errorText(e));
    }
  }, [id]);
  useEffect(() => {
    setD(null);
    load();
  }, [load]);

  if (error) return <ErrorLine text={error} />;
  if (!d) return <div className="muted">Loading…</div>;

  const actions: Action[] = [
    {
      title: `Move ${d.name} to a new phone?`,
      body: 'Use this when the customer changed or reset their phone. Their old phone is signed out, and the next phone that signs in with this number becomes theirs.',
      yes: 'Reset device',
      patch: { resetDevice: true },
      done: 'Device reset. They can sign in on the new phone now.',
    },
    d.flagged
      ? { title: `Clear the flag on ${d.name}?`, body: 'They show on the leaderboards again.', yes: 'Clear flag', patch: { flagged: false }, done: 'Flag cleared.' }
      : {
          title: `Flag ${d.name}?`,
          body: 'Flagged players are hidden from the leaderboards and marked at the counter. Use it when a run looks like cheating.',
          yes: 'Flag player',
          danger: true,
          patch: { flagged: true },
          done: 'Player flagged.',
        },
    d.role === 'admin'
      ? { title: `Remove admin from ${d.name}?`, body: 'They can no longer open this panel.', yes: 'Remove admin', danger: true, patch: { role: 'customer' }, done: 'Admin removed.' }
      : {
          title: `Make ${d.name} an admin?`,
          body: 'Admins can sign in to this panel with their phone and the shop password, and give rewards away. Only do this for shop staff.',
          yes: 'Make admin',
          danger: true,
          patch: { role: 'admin' },
          done: 'Now an admin.',
        },
    {
      title: `Remove ${d.name} and all their data?`,
      body: 'Deletes this player: runs, coins, vouchers and their place on the boards. Their phone goes back to the sign-in page, and the number can sign up again as a new player. This cannot be undone.',
      yes: 'Remove player',
      danger: true,
      remove: true,
      done: `${d.name} was removed.`,
    },
  ];

  return (
    <div className="detail">
      <header className="detail-head">
        <div>
          <div className="customer-name">{d.name}</div>
          <div className="customer-phone">{fmtPhone(d.phone)}</div>
          <div className="muted small">Joined {fmtDate(d.createdAt)}</div>
        </div>
        <div className="customer-tags">
          {d.role === 'admin' && <span className="tag gold">Admin</span>}
          {d.flagged && <span className="tag bad">Flagged</span>}
          <span className="tag">{d.hasDevice ? 'Phone linked' : 'No phone linked'}</span>
        </div>
      </header>

      <div className="tiles small-tiles">
        <div className="tile">
          <div className="tile-value">{3 - d.today.livesUsed}</div>
          <div className="tile-label">lives left today</div>
        </div>
        <div className="tile orange">
          <div className="tile-value">{d.today.best}</div>
          <div className="tile-label">best today{d.today.locked ? ' · locked' : ''}</div>
        </div>
        <div className="tile gold">
          <div className="tile-value">{d.weekCoins}</div>
          <div className="tile-label">coins this week</div>
        </div>
      </div>

      <div className="row gap wrap">
        {actions.map((a) => (
          <button key={a.yes} className={`btn ghost ${a.danger ? 'danger-ghost' : ''}`} disabled={(a.patch?.role === 'customer' || a.remove) && d.id === meId} onClick={() => setAsk(a)}>
            {a.yes}
          </button>
        ))}
      </div>

      {d.weeklyWins.length > 0 && (
        <>
          <h3>Weekly coin prizes won</h3>
          <ul className="wins">
            {d.weeklyWins.map((w) => (
              <li key={w.week}>
                <span className="medal">{['🥇', '🥈', '🥉'][w.rank - 1] ?? `#${w.rank}`}</span>
                <span>
                  Week of {weekLabel(w.week)} · <b>{w.coins} coins</b>
                </span>
                <span className="muted small">{prizeState(w)}</span>
              </li>
            ))}
          </ul>
        </>
      )}

      <h3>Rewards</h3>
      {d.vouchers.length === 0 ? (
        <Empty>No rewards yet.</Empty>
      ) : (
        <div className="vouchers">
          {d.vouchers.map((v) => (
            <VoucherCard key={v.id} v={v} customer={d.name} onGiven={() => load()} />
          ))}
        </div>
      )}

      <h3>Last runs</h3>
      {d.runs.length === 0 ? (
        <Empty>No runs yet.</Empty>
      ) : (
        <table className="table">
          <thead>
            <tr>
              <th>When</th>
              <th>Time</th>
              <th>Shawarmas</th>
              <th>Coins</th>
              <th>Result</th>
            </tr>
          </thead>
          <tbody>
            {d.runs.map((r) => (
              <tr key={r.id} className={r.status === 'rejected' ? 'row-bad' : ''}>
                <td>{fmtDateTime(r.startedAt)}</td>
                <td>{fmtDuration(r.durationMs)}</td>
                <td>{r.score}</td>
                <td>{r.coins}</td>
                <td>{r.status === 'valid' ? 'OK' : r.status === 'active' ? 'Playing / not sent' : `Rejected: ${r.rejectReason ?? ''}`}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {ask && (
        <Confirm
          title={ask.title}
          body={<p>{ask.body}</p>}
          yes={ask.yes}
          danger={ask.danger}
          onClose={() => setAsk(null)}
          onYes={async () => {
            try {
              if (ask.remove) {
                await api.deleteUser(d.id);
                toast(ask.done);
                setAsk(null);
                onChanged();
                onRemoved();
                return;
              }
              await api.patchUser(d.id, ask.patch!);
              toast(ask.done);
              setAsk(null);
              await load();
              onChanged();
            } catch (e) {
              toast(errorText(e), 'bad');
              setAsk(null);
            }
          }}
        />
      )}
    </div>
  );
}

/** "28 Dec – 3 Jan"; a round the admin ended early ("2026-12-28#2") adds "(ended early)". */
const weekLabel = (round: string) => {
  const [monday, early] = round.split('#');
  const a = new Date(monday + 'T00:00:00Z');
  const e = new Date(a.getTime() + 6 * 864e5);
  const f = (d: Date) => d.toLocaleDateString('en-IN', { day: 'numeric', month: 'short', timeZone: 'UTC' });
  return `${f(a)} – ${f(e)}${early ? ' (ended early)' : ''}`;
};
const prizeState = (w: { redeemedAt: string | null; redeemedItem: string | null; expiresAt: string }) =>
  w.redeemedAt ? `Given${w.redeemedItem ? `: ${w.redeemedItem}` : ''}` : new Date(w.expiresAt) < new Date() ? 'Expired, not collected' : 'Not collected yet';

/** Every week's top 3 (kept forever) + the manual "give prizes" button. */
function WeeklyWinnersCard({ onOpen }: { onOpen: (id: string) => void }) {
  const list = usePoll(api.winners, 120_000);
  const [ask, setAsk] = useState(false);
  const toast = useToast();
  return (
    <div className="weekly">
      <header className="row between">
        <h2>Weekly coin winners</h2>
        <button className="btn ghost small-btn" onClick={() => setAsk(true)}>
          End this week now
        </button>
      </header>
      <p className="muted small">
        Every Monday at 12:00 AM the top 3 coin players of the week get “Any 1 item” (48 hours) and everyone's coins start again from 0.
        “End this week now” does the same straight away; the Monday prize then counts only coins collected after it.
      </p>
      <ErrorLine text={list.error} />
      {list.data && list.data.length === 0 && <Empty>No weekly winners yet. The first prizes are given next Monday at 12:00 AM.</Empty>}
      {list.data?.map((w: WeeklyWinners) => (
        <div key={w.week} className="week-block">
          <div className="week-head">Week of {weekLabel(w.week)}</div>
          <ul className="wins">
            {w.winners.map((x) => (
              <li key={x.userId}>
                <span className="medal">{['🥇', '🥈', '🥉'][x.rank - 1] ?? `#${x.rank}`}</span>
                <button className="link" onClick={() => onOpen(x.userId)}>
                  {x.name} ··{x.phone.slice(-4)}
                </button>
                <b>{x.coins} coins</b>
                <span className="muted small">{prizeState(x)}</span>
              </li>
            ))}
          </ul>
        </div>
      ))}
      {ask && (
        <Confirm
          title="End this week now?"
          body={<p>This week's top 3 coin players each get “Any 1 item” (valid 48 hours), and every player's coins go back to 0. This cannot be undone.</p>}
          yes="End week and give prizes"
          onClose={() => setAsk(false)}
          onYes={async () => {
            try {
              const r = await api.endWeekNow();
              toast(r.issued ? `${r.issued} prizes given. Everyone's coins are back to 0.` : `No one had coins this week. Coins are back to 0.`);
              list.refresh();
            } catch (e) {
              toast(errorText(e), 'bad');
            }
            setAsk(false);
          }}
        />
      )}
    </div>
  );
}

export function Players({ openId, meId, onOpen }: { openId: string | null; meId: string; onOpen: (id: string | null) => void }) {
  const [q, setQ] = useState('');
  const [rows, setRows] = useState<UserRow[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const search = useCallback(async (text: string) => {
    try {
      setRows(await api.users(text));
      setError(null);
    } catch (e) {
      setError(errorText(e));
    }
  }, []);
  useEffect(() => {
    const t = setTimeout(() => search(q.trim()), 250);
    return () => clearTimeout(t);
  }, [q, search]);

  return (
    <div className={`players ${openId ? 'has-detail' : ''}`}>
      <section className="card list-pane">
        <input className="text-input" placeholder="Search name or phone" value={q} onChange={(e) => setQ(e.target.value)} />
        <ErrorLine text={error} />
        {rows && rows.length === 0 && <Empty>No players match.</Empty>}
        <ul className="people">
          {rows?.map((u) => (
            <li key={u.id}>
              <button className={`person ${openId === u.id ? 'on' : ''}`} onClick={() => onOpen(u.id)}>
                <span className="person-name">
                  {u.name}
                  {u.role === 'admin' && <span className="tag gold tiny">Admin</span>}
                  {u.flagged && <span className="tag bad tiny">Flagged</span>}
                </span>
                <span className="muted">{fmtPhone(u.phone)}</span>
              </button>
            </li>
          ))}
        </ul>
        {rows && rows.length === 50 && <div className="muted small">Showing the newest 50. Type to narrow down.</div>}
      </section>
      <section className="card detail-pane">
        {openId ? (
          <>
            <button className="btn ghost small-btn back-btn" onClick={() => onOpen(null)}>
              ← All players
            </button>
            <PlayerDetail id={openId} meId={meId} onChanged={() => search(q.trim())} onRemoved={() => onOpen(null)} />
          </>
        ) : (
          <WeeklyWinnersCard onOpen={(id) => onOpen(id)} />
        )}
      </section>
    </div>
  );
}

export function Suspicious({ onOpenPlayer }: { onOpenPlayer: (id: string) => void }) {
  const runs = usePoll(api.rejected, 60_000);
  return (
    <section className="card">
      <header className="row between">
        <h2>Rejected runs</h2>
        <span className="muted small">The server throws out runs that do not match the level. Score 0, player flagged.</span>
      </header>
      <ErrorLine text={runs.error} />
      {runs.data && runs.data.length === 0 && <Empty>No rejected runs. All good.</Empty>}
      {runs.data && runs.data.length > 0 && (
        <table className="table">
          <thead>
            <tr>
              <th>When</th>
              <th>Player</th>
              <th>Reason</th>
              <th className="hide-sm">Run time</th>
            </tr>
          </thead>
          <tbody>
            {runs.data.map((r: RejectedRun) => (
              <tr key={r.id}>
                <td>{r.endedAt ? fmtDateTime(r.endedAt) : r.day}</td>
                <td>
                  <button className="link" onClick={() => onOpenPlayer(r.userId)}>
                    {r.name} ··{r.phone.slice(-4)}
                  </button>
                  {r.flagged && <span className="tag bad tiny">Flagged</span>}
                </td>
                <td className="mono small">{r.rejectReason}</td>
                <td className="hide-sm">{fmtDuration(r.durationMs)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
