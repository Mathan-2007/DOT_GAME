import { FormEvent, useState } from 'react';
import { Session, api, errorText } from '../api';
import { bannerSrc } from '../ui/kit';

export function Login({ onDone }: { onDone: (s: Session) => void }) {
  const [phone, setPhone] = useState('');
  const [staffId, setStaffId] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const digits = phone.replace(/\D/g, '');
  const ok = /^[6-9]\d{9}$/.test(digits) && staffId.trim().length > 0;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!ok || busy) return;
    setBusy(true);
    setError(null);
    try {
      onDone(await api.login(digits, staffId.trim()));
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="login">
      <img className="login-banner" src={bannerSrc} alt="Dot Board: Shawarma, BBQ, Loaded fries, Juice, Ice cream" />
      <form className="card login-card" onSubmit={submit}>
        <h1>Counter sign-in</h1>
        <label className="label" htmlFor="sid">
          Staff ID
        </label>
        <input id="sid" className="text-input" type="password" autoComplete="current-password" placeholder="Name@year" value={staffId} onChange={(e) => setStaffId(e.target.value)} autoFocus />
        <label className="label" htmlFor="ph">
          Phone number
        </label>
        <div className="search-row">
          <span className="prefix">+91</span>
          <input id="ph" className="text-input" inputMode="numeric" autoComplete="username" placeholder="98765 43210" maxLength={11} value={phone} onChange={(e) => setPhone(e.target.value.replace(/[^\d ]/g, ''))} />
        </div>
        {error && <div className="error-line">{error}</div>}
        <button className="btn wide big" disabled={!ok || busy}>
          {busy ? 'Signing in…' : 'Sign in'}
        </button>
        <p className="muted small">For Dot Board staff only. In the Dot Board app, type your Staff ID as the name to open this panel.</p>
      </form>
    </div>
  );
}
