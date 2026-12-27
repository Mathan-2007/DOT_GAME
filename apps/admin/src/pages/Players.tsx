import { useCallback, useEffect, useState } from 'react';
import { RejectedRun, UserDetail, UserRow, api, errorText, fmtDate, fmtDateTime, fmtDuration, fmtPhone } from '../api';
import { Confirm, Empty, ErrorLine, VoucherCard, usePoll, useToast } from '../ui/kit';

type Action = { title: string; body: string; yes: string; danger?: boolean; patch: Parameters<typeof api.patchUser>[1]; done: string };

function PlayerDetail({ id, meId, onChanged }: { id: string; meId: string; onChanged: () => void }) {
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
          <button key={a.yes} className={`btn ghost ${a.danger ? 'danger-ghost' : ''}`} disabled={a.patch.role === 'customer' && d.id === meId} onClick={() => setAsk(a)}>
            {a.yes}
          </button>
        ))}
      </div>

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
              await api.patchUser(d.id, ask.patch);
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
            <PlayerDetail id={openId} meId={meId} onChanged={() => search(q.trim())} />
          </>
        ) : (
          <Empty>Pick a player to see their day, rewards and runs.</Empty>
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
