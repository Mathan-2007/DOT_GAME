import { useEffect, useRef, useState } from 'react';
import { Customer, Voucher, api, errorText, fmtPhone } from '../api';
import { Empty, ErrorLine, VoucherCard, usePoll } from '../ui/kit';

/** The counter: everyone with a reward ready to give is listed; type a phone number to find one person. */
export function Counter({ onOpenPlayer }: { onOpenPlayer: (id: string) => void }) {
  const [q, setQ] = useState('');
  const [found, setFound] = useState<Customer[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const seq = useRef(0);
  const ready = usePoll(api.eligible, 15_000);

  const digits = q.replace(/\D/g, '');

  useEffect(() => {
    if (digits.length < 4) {
      setFound(null);
      setError(null);
      return;
    }
    const my = ++seq.current;
    setBusy(true);
    const t = setTimeout(async () => {
      try {
        const r = await api.customers(digits);
        if (my === seq.current) {
          setFound(r);
          setError(null);
        }
      } catch (e) {
        if (my === seq.current) setError(errorText(e));
      } finally {
        if (my === seq.current) setBusy(false);
      }
    }, 250);
    return () => clearTimeout(t);
  }, [digits]);

  const onGiven = (c: Customer, v: Voucher) => {
    setFound((list) => list?.map((x) => (x.id !== c.id ? x : { ...x, vouchers: x.vouchers.map((y) => (y.id === v.id ? v : y)) })) ?? null);
    ready.refresh();
  };

  const clear = () => {
    setQ('');
    input.current?.focus();
  };

  return (
    <div className="counter">
      <section className="search card">
        <label htmlFor="phone" className="label">
          Customer's phone number
        </label>
        <div className="search-row">
          <span className="prefix">+91</span>
          <input
            id="phone"
            ref={input}
            className="search-input"
            inputMode="numeric"
            autoComplete="off"
            autoFocus
            placeholder="Full number or last 4 digits"
            value={q}
            maxLength={14}
            onChange={(e) => setQ(e.target.value.replace(/[^\d ]/g, ''))}
          />
          {q && (
            <button className="btn ghost small-btn" onClick={clear} aria-label="Clear">
              Clear
            </button>
          )}
        </div>
        <div className="muted small">
          {digits.length === 0
            ? 'Ask the customer for their number. Their rewards show here.'
            : digits.length < 4
              ? `${4 - digits.length} more digit${digits.length === 3 ? '' : 's'}…`
              : busy
                ? 'Searching…'
                : found
                  ? `${found.length} customer${found.length === 1 ? '' : 's'} found`
                  : ''}
        </div>
      </section>

      <ErrorLine text={error} />

      {found && found.length === 0 && !busy && <Empty>No customer has a number with “{digits}”. Check the digits again.</Empty>}

      {found?.map((c) => (
        <CustomerCard key={c.id} c={c} onOpenPlayer={onOpenPlayer} onGiven={onGiven} />
      ))}

      {digits.length < 4 && (
        <section className="ready">
          <header className="row between section-head">
            <h2>Ready to give</h2>
            <span className="muted small">
              {ready.data ? `${ready.data.length} customer${ready.data.length === 1 ? '' : 's'} · soonest to expire first` : 'Loading…'}
            </span>
          </header>
          <ErrorLine text={ready.error} />
          {ready.data && ready.data.length === 0 && <Empty>No rewards waiting right now. They show here as soon as a customer finishes a run.</Empty>}
          {ready.data?.map((c) => (
            <CustomerCard key={c.id} c={c} onOpenPlayer={onOpenPlayer} onGiven={onGiven} />
          ))}
        </section>
      )}

    </div>
  );
}

function CustomerCard({ c, onOpenPlayer, onGiven }: { c: Customer; onOpenPlayer: (id: string) => void; onGiven: (c: Customer, v: Voucher) => void }) {
  const active = c.vouchers.filter((v) => v.status === 'active').length;
  return (
    <section className="customer card">
      <header className="customer-head">
        <div>
          <div className="customer-name">{c.name}</div>
          <div className="customer-phone">{fmtPhone(c.phone)}</div>
        </div>
        <div className="customer-tags">
          {c.flagged && <span className="tag bad">Flagged: check before giving</span>}
          <span className={`tag ${active ? 'ok' : ''}`}>{active ? `${active} to give` : 'Nothing to give'}</span>
          <button className="btn ghost small-btn" onClick={() => onOpenPlayer(c.id)}>
            Player
          </button>
        </div>
      </header>
      {c.vouchers.length === 0 ? (
        <Empty>No rewards yet. A reward comes after the customer's first run (₹1 off per shawarma) or for top 3 in weekly coins.</Empty>
      ) : (
        <div className="vouchers">
          {c.vouchers.map((v) => (
            <VoucherCard key={v.id} v={v} customer={c.name} onGiven={(nv) => onGiven(c, nv)} />
          ))}
        </div>
      )}
    </section>
  );
}
