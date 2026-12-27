import { ReactNode, createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { Voucher, api, errorText, fmtDate, fmtDateTime, fmtLeft, fmtTime } from '../api';

const asset = (f: string) => `${import.meta.env.BASE_URL}${f}`;

/* ------------------------------------------------------------------ logo */
export function Logo({ size = 'small' }: { size?: 'small' | 'big' }) {
  return (
    <div className={`logo logo-${size}`}>
      <img className="logo-wrap" src={asset('logo-wrap.png')} alt="" />
      <div>
        <div className="logo-word">
          D<span className="logo-ring" aria-hidden />t Board
        </div>
        <div className="logo-rule" />
        <div className="logo-tag">
          SHAWARMA <i>•</i> BBQ <i>•</i> LOADED FRIES <i>•</i> JUICE <i>•</i> ICE CREAM
        </div>
      </div>
    </div>
  );
}
export const bannerSrc = asset('banner.jpg');

/* ----------------------------------------------------------------- hooks */
/** Re-render every `ms` (live countdowns). */
export function useNow(ms = 30_000) {
  const [now, setNow] = useState(Date.now());
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), ms);
    return () => clearInterval(t);
  }, [ms]);
  return now;
}

/** Load now, then every `ms` while the tab is visible. */
export function usePoll<T>(load: () => Promise<T>, ms: number, deps: unknown[] = []) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const loadRef = useRef(load);
  loadRef.current = load;
  const refresh = useCallback(async () => {
    try {
      setData(await loadRef.current());
      setError(null);
    } catch (e) {
      setError(errorText(e));
    }
  }, []);
  useEffect(() => {
    refresh();
    const t = setInterval(() => document.visibilityState === 'visible' && refresh(), ms);
    return () => clearInterval(t);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ms, refresh, ...deps]);
  return { data, error, refresh };
}

/* ----------------------------------------------------------------- toast */
type Toast = { id: number; text: string; kind: 'ok' | 'bad' };
const ToastCtx = createContext<(text: string, kind?: Toast['kind']) => void>(() => {});
export const useToast = () => useContext(ToastCtx);
export function ToastHost({ children }: { children: ReactNode }) {
  const [list, setList] = useState<Toast[]>([]);
  const push = useCallback((text: string, kind: Toast['kind'] = 'ok') => {
    const id = Date.now() + Math.random();
    setList((l) => [...l, { id, text, kind }]);
    setTimeout(() => setList((l) => l.filter((t) => t.id !== id)), kind === 'ok' ? 2600 : 5000);
  }, []);
  return (
    <ToastCtx.Provider value={push}>
      {children}
      <div className="toasts" role="status" aria-live="polite">
        {list.map((t) => (
          <div key={t.id} className={`toast toast-${t.kind}`}>
            {t.kind === 'ok' ? '✓ ' : ''}
            {t.text}
          </div>
        ))}
      </div>
    </ToastCtx.Provider>
  );
}

/* ----------------------------------------------------------------- modal */
export function Modal({ title, children, onClose }: { title: string; children: ReactNode; onClose: () => void }) {
  useEffect(() => {
    const k = (e: KeyboardEvent) => e.key === 'Escape' && onClose();
    window.addEventListener('keydown', k);
    return () => window.removeEventListener('keydown', k);
  }, [onClose]);
  return (
    <div className="modal-back" onClick={onClose}>
      <div className="modal card" role="dialog" aria-modal aria-label={title} onClick={(e) => e.stopPropagation()}>
        <h2>{title}</h2>
        {children}
      </div>
    </div>
  );
}

export function Confirm({
  title,
  body,
  yes,
  danger,
  onYes,
  onClose,
}: {
  title: string;
  body: ReactNode;
  yes: string;
  danger?: boolean;
  onYes: () => Promise<void> | void;
  onClose: () => void;
}) {
  const [busy, setBusy] = useState(false);
  return (
    <Modal title={title} onClose={() => !busy && onClose()}>
      <div className="modal-body">{body}</div>
      <div className="row gap end">
        <button className="btn ghost" disabled={busy} onClick={onClose}>
          Cancel
        </button>
        <button
          className={`btn ${danger ? 'danger' : ''}`}
          disabled={busy}
          autoFocus
          onClick={async () => {
            setBusy(true);
            try {
              await onYes();
            } finally {
              setBusy(false);
            }
          }}
        >
          {busy ? 'Please wait…' : yes}
        </button>
      </div>
    </Modal>
  );
}

/* --------------------------------------------------------------- voucher */
const ITEM_ICONS: Record<string, string> = { Shawarma: '🌯', BBQ: '🍢', 'Loaded fries': '🍟', Juice: '🧃', 'Ice cream': '🍨' };

export function VoucherCard({ v, customer, onGiven }: { v: Voucher; customer: string; onGiven: (v: Voucher) => void }) {
  const now = useNow(30_000);
  const toast = useToast();
  const [item, setItem] = useState<string | null>(null);
  const [asking, setAsking] = useState(false);
  const expired = v.status === 'expired' || (v.status === 'active' && new Date(v.expiresAt).getTime() <= now);
  const status = expired ? 'expired' : v.status;
  const what = v.kind === 'weekly' ? `Weekly prize · #${v.rank} with ${v.score} coins` : `${v.score} shawarmas · ${v.day ? fmtDate(v.day + 'T06:00:00Z') : ''}`;
  const reward = v.kind === 'weekly' && item ? `${v.reward}: ${item}` : v.reward;

  return (
    <div className={`voucher voucher-${status} ${v.free ? 'voucher-free' : ''}`}>
      <div className="voucher-main">
        <div className="voucher-reward">{v.reward}</div>
        <div className="voucher-what">{what}</div>
        {v.pay != null && v.pay > 0 && status === 'active' && <div className="voucher-pay">Customer pays ₹{v.pay}</div>}
        {status === 'active' && <div className="voucher-left">{fmtLeft(v.expiresAt, now)} · ends {fmtTime(v.expiresAt)}</div>}
        {status === 'redeemed' && v.redeemedAt && (
          <div className="voucher-left">
            Given {fmtDateTime(v.redeemedAt)}
            {v.redeemedItem ? ` · ${v.redeemedItem}` : ''}
          </div>
        )}
        {status === 'expired' && <div className="voucher-left">Ended {fmtDateTime(v.expiresAt)}</div>}
      </div>
      <div className="voucher-side">
        <div className="code" title="The same code shows in the customer's app">
          #{v.code}
        </div>
        {status === 'active' && v.kind === 'score' && (
          <button className="btn give" onClick={() => setAsking(true)}>
            Give
          </button>
        )}
      </div>
      {status === 'active' && v.kind === 'weekly' && (
        <div className="voucher-items">
          <div className="muted small">What does the customer want?</div>
          <div className="chips">
            {(v.items ?? []).map((it) => (
              <button key={it} className={`chip ${item === it ? 'on' : ''}`} onClick={() => setItem(it)}>
                <span aria-hidden>{ITEM_ICONS[it] ?? '•'}</span> {it}
              </button>
            ))}
          </div>
          <button className="btn give wide" disabled={!item} onClick={() => setAsking(true)}>
            {item ? `Give ${item}` : 'Pick an item'}
          </button>
        </div>
      )}
      {status !== 'active' && <div className={`stamp stamp-${status}`}>{status === 'redeemed' ? 'GIVEN' : 'EXPIRED'}</div>}
      {asking && (
        <Confirm
          title={`Give ${reward}?`}
          body={
            <>
              <p>
                To <b>{customer}</b>. Check the customer's app shows code <b className="code-inline">#{v.code}</b>.
              </p>
              <p className="muted small">This marks the reward as used. It cannot be undone.</p>
            </>
          }
          yes="Yes, give it"
          onClose={() => setAsking(false)}
          onYes={async () => {
            try {
              const r = await api.give(v.id, item ?? undefined);
              toast(`Given: ${reward} to ${customer}`);
              setAsking(false);
              onGiven(r);
            } catch (e) {
              toast(errorText(e), 'bad');
              setAsking(false);
            }
          }}
        />
      )}
    </div>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="empty">{children}</div>;
}
export function ErrorLine({ text }: { text: string | null }) {
  return text ? <div className="error-line">{text}</div> : null;
}
