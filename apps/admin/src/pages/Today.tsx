import { Board, api, fmtDate, fmtTime } from '../api';
import { Empty, ErrorLine, usePoll } from '../ui/kit';
import { RealPlayers } from './Settings';

function Tile({ label, value, note, tone }: { label: string; value: number | string; note?: string; tone?: 'orange' | 'gold' | 'bad' }) {
  return (
    <div className={`tile ${tone ?? ''}`}>
      <div className="tile-value">{value}</div>
      <div className="tile-label">{label}</div>
      {note && <div className="tile-note">{note}</div>}
    </div>
  );
}

function BoardCard({ title, sub, board, unit, prizeTop }: { title: string; sub: string; board: Board | null; unit: string; prizeTop?: number }) {
  return (
    <section className="card board">
      <header className="row between">
        <h2>{title}</h2>
        <span className="muted small">{sub}</span>
      </header>
      {!board ? (
        <div className="muted">Loading…</div>
      ) : board.rows.length === 0 ? (
        <Empty>No scores yet.</Empty>
      ) : (
        <ol className="board-list">
          {board.rows.map((r) => (
            <li key={r.userId} className={prizeTop && r.rank <= prizeTop ? 'prize' : ''}>
              <span className="board-rank">#{r.rank}</span>
              <span className="board-name">{r.name}</span>
              <span className="board-score">
                {r.score} <span className="muted small">{unit}</span>
              </span>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

export function Today() {
  const stats = usePoll(api.stats, 30_000);
  const shaw = usePoll(api.shawarmaBoard, 30_000);
  const coins = usePoll(api.coinBoard, 60_000);
  const scores = usePoll(() => api.scores(1), 60_000);
  const given = usePoll(api.given, 30_000);
  const s = stats.data;
  const free = s?.freeShawarmas;
  const weekEnd = coins.data?.week ? new Date(new Date(coins.data.week + 'T00:00:00Z').getTime() + 6 * 864e5 + 12 * 3600e3).toISOString() : null;

  return (
    <div className="today">
      <ErrorLine text={stats.error} />
      <header className="row between page-head">
        <h1>Today {s ? <span className="muted">· {fmtDate(s.day + 'T06:00:00Z')}</span> : null}</h1>
        <button className="btn ghost small-btn" onClick={() => (stats.refresh(), shaw.refresh(), coins.refresh(), given.refresh())}>
          Refresh
        </button>
      </header>
      <div className="tiles">
        <Tile label="Played today" value={s?.players ?? '–'} note={s ? `${s.newPlayers} new sign-ups` : undefined} tone="orange" />
        <Tile label="Runs" value={s?.runs ?? '–'} note={s && s.rejectedRuns ? `${s.rejectedRuns} rejected` : 'none rejected'} />
        <Tile label="Rewards won" value={s?.vouchersIssued ?? '–'} />
        <Tile label="Given today" value={s?.vouchersRedeemed ?? '–'} tone="gold" />
        <Tile label="Waiting to be used" value={s?.vouchersActive ?? '–'} note="not given, not expired" />
        <Tile label="Players in total" value={s?.totalPlayers ?? '–'} />
      </div>

      {free && (
        <section className="card free-meter">
          <div className="row between">
            <h2>Free shawarmas today</h2>
            <b>
              {free.used} / {free.cap}
            </b>
          </div>
          <div className="meter">
            {Array.from({ length: free.cap }, (_, i) => (
              <span key={i} className={i < free.used ? 'on' : ''} />
            ))}
          </div>
          <div className="muted small">
            {free.used >= free.cap ? 'Limit reached: more 99+ runs get ₹98 off instead.' : `${free.cap - free.used} left. A run of 99+ shawarmas wins one.`}
          </div>
        </section>
      )}

      <section className="card given">
        <header className="row between">
          <h2>Given today</h2>
          <span className="muted small">{given.data ? `${given.data.length} reward${given.data.length === 1 ? '' : 's'}` : ''}</span>
        </header>
        <ErrorLine text={given.error} />
        {given.data && given.data.length === 0 && <Empty>Nothing given yet today.</Empty>}
        {given.data && given.data.length > 0 && (
          <table className="table">
            <thead>
              <tr>
                <th>Time</th>
                <th>Customer</th>
                <th>Reward</th>
                <th>Code</th>
                <th className="hide-sm">By</th>
              </tr>
            </thead>
            <tbody>
              {given.data.map((g) => (
                <tr key={g.id}>
                  <td>{g.redeemedAt ? fmtTime(g.redeemedAt) : ''}</td>
                  <td>
                    {g.customer.name} <span className="muted">··{g.customer.phone.slice(-4)}</span>
                  </td>
                  <td>
                    {g.reward}
                    {g.redeemedItem ? `: ${g.redeemedItem}` : ''}
                  </td>
                  <td className="mono">#{g.code}</td>
                  <td className="hide-sm muted">{g.givenBy ?? ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section className="card">
        <h2>How far players got today</h2>
        <RealPlayers stats={scores.data} />
      </section>

      <div className="two-col">
        <BoardCard title="Shawarma · today" sub={shaw.data ? `${shaw.data.total} players` : ''} board={shaw.data} unit="shawarmas" />
        <BoardCard
          title="Coins · this week"
          sub={weekEnd ? `Top 3 win on ${fmtDate(weekEnd)} 11:59 PM` : ''}
          board={coins.data}
          unit="coins"
          prizeTop={3}
        />
      </div>
    </div>
  );
}
