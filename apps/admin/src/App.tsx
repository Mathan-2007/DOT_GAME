import { useEffect, useState } from 'react';
import { Session, adoptHashToken, loadSession, saveSession, setSignedOutHandler } from './api';
import { Logo, ToastHost } from './ui/kit';
import { Login } from './pages/Login';
import { Counter } from './pages/Counter';
import { Today } from './pages/Today';
import { Players, Suspicious } from './pages/Players';
import { Settings } from './pages/Settings';

type Tab = 'counter' | 'today' | 'players' | 'runs' | 'settings';
const TABS: { id: Tab; label: string; icon: string }[] = [
  { id: 'counter', label: 'Counter', icon: '🎁' },
  { id: 'today', label: 'Today', icon: '📊' },
  { id: 'players', label: 'Players', icon: '👥' },
  { id: 'runs', label: 'Suspicious', icon: '⚠️' },
  { id: 'settings', label: 'Settings', icon: '⚙️' },
];

/** Opened from the Dot Board app (?inapp=1): show "Play game", which the app catches (dotboard://play).
 *  From the web game (?inapp=web, iPhone): "Play game" goes back to /play/ in the same tab. */
const IN_APP: '' | 'app' | 'web' = (() => {
  const q = new URLSearchParams(location.search).get('inapp');
  const v = q === null ? null : q === 'web' ? 'web' : 'app';
  try {
    if (v) sessionStorage.setItem('dotboard_inapp', v);
    const s = sessionStorage.getItem('dotboard_inapp');
    return s === 'web' ? 'web' : s ? 'app' : '';
  } catch {
    return v ?? '';
  }
})();

/** Hash routes (#/counter, #/players/<id>) so the API only has to serve static files. */
function readHash(): { tab: Tab; id: string | null } {
  const [, tab, id] = location.hash.split('/');
  return { tab: (TABS.some((t) => t.id === tab) ? tab : 'counter') as Tab, id: id || null };
}

export function App() {
  const handoff = location.hash.startsWith('#/auth/');
  const [session, setSession] = useState<Session | null>(() => (handoff ? null : loadSession()));
  const [adopting, setAdopting] = useState(handoff);
  const [route, setRoute] = useState(readHash);

  useEffect(() => {
    if (handoff) adoptHashToken().then((s) => { setSession(s ?? loadSession()); setAdopting(false); setRoute(readHash()); });
    setSignedOutHandler(() => setSession(null));
    const h = () => setRoute(readHash());
    window.addEventListener('hashchange', h);
    return () => window.removeEventListener('hashchange', h);
  }, []);
  // the 12 h admin session ends by itself
  useEffect(() => {
    if (!session) return;
    const t = setInterval(() => !loadSession() && setSession(null), 60_000);
    return () => clearInterval(t);
  }, [session]);

  const go = (tab: Tab, id?: string | null) => {
    location.hash = `/${tab}${id ? '/' + id : ''}`;
  };
  const signOut = () => {
    saveSession(null);
    setSession(null);
  };

  return (
    <ToastHost>
      {adopting ? (
        <div className="login"><Logo /><p className="muted">Opening the counter…</p></div>
      ) : !session ? (
        <Login onDone={setSession} />
      ) : (
        <div className="shell">
          <header className="top">
            <Logo />
            <nav className="tabs" aria-label="Sections">
              {TABS.map((t) => (
                <button key={t.id} className={`tab ${route.tab === t.id ? 'on' : ''}`} onClick={() => go(t.id)}>
                  <span className="tab-icon" aria-hidden>
                    {t.icon}
                  </span>
                  <span className="tab-label">{t.label}</span>
                </button>
              ))}
            </nav>
            {IN_APP && (
              // the panel sign-in goes with it, so the game opens as this staff member (Counter button, practice runs)
              <a
                className="btn small-btn play-game"
                href={IN_APP === 'web' ? `/play/#t=${encodeURIComponent(session.accessToken)}` : `dotboard://play?t=${encodeURIComponent(session.accessToken)}`}
              >
                ▶ Play game
              </a>
            )}
            <div className="who muted small">{session.user.name}</div>
          </header>
          <main className="main">
            {route.tab === 'counter' && <Counter onOpenPlayer={(id) => go('players', id)} />}
            {route.tab === 'today' && <Today />}
            {route.tab === 'players' && <Players openId={route.id} meId={session.user.id} onOpen={(id) => go('players', id)} />}
            {route.tab === 'runs' && <Suspicious onOpenPlayer={(id) => go('players', id)} />}
            {route.tab === 'settings' && <Settings session={session} onSignOut={signOut} />}
          </main>
        </div>
      )}
    </ToastHost>
  );
}
