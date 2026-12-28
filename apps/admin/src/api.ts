// Talks to the Dot Board API. Same origin in production (/v1), proxied in `npm run dev`.
const BASE = (import.meta.env.VITE_API as string | undefined) ?? '/v1';
const KEY = 'dotboard_admin';

export interface Session {
  accessToken: string;
  user: { id: string; name: string; phone: string; role: 'admin' };
  at: number;
}

export type VoucherStatus = 'active' | 'redeemed' | 'expired';
export interface Voucher {
  id: string;
  code: string;
  kind: 'score' | 'weekly';
  reward: string;
  score: number;
  rank: number | null;
  day: string | null;
  week: string | null;
  issuedAt: string;
  expiresAt: string;
  redeemedAt: string | null;
  redeemedItem: string | null;
  free: boolean;
  pay: number | null;
  status: VoucherStatus;
  items?: string[];
}
export interface Customer {
  id: string;
  name: string;
  phone: string;
  flagged: boolean;
  vouchers: Voucher[];
}
export interface Given extends Voucher {
  customer: { name: string; phone: string };
  givenBy: string | null;
}
export interface Stats {
  day: string;
  players: number;
  runs: number;
  rejectedRuns: number;
  vouchersIssued: number;
  vouchersRedeemed: number;
  vouchersActive: number;
  newPlayers: number;
  totalPlayers: number;
  freeShawarmas: { used: number; cap: number };
}
export interface Board {
  total: number;
  rows: { rank: number; userId: string; name: string; score: number }[];
  day?: string;
  week?: string;
}
export interface UserRow {
  id: string;
  phone: string;
  name: string;
  role: 'customer' | 'admin';
  flagged: boolean;
  hasDevice: boolean;
  createdAt: string;
}
export interface UserDetail extends UserRow {
  today: { livesUsed: number; best: number; locked: boolean; coins: number };
  weekCoins: number;
  weeklyWins: { week: string; rank: number; coins: number; redeemedAt: string | null; redeemedItem: string | null; expiresAt: string }[];
  runs: { id: string; day: string; startedAt: string; durationMs: number | null; score: number; coins: number; status: string; rejectReason: string | null }[];
  vouchers: Voucher[];
}
export interface WeeklyWinners {
  week: string;
  winners: { rank: number; coins: number; userId: string; name: string; phone: string; redeemedAt: string | null; redeemedItem: string | null; expiresAt: string }[];
}
export interface RejectedRun {
  id: string;
  day: string;
  endedAt: string | null;
  durationMs: number | null;
  rejectReason: string | null;
  userId: string;
  name: string;
  phone: string;
  flagged: boolean;
}
export interface Rewards {
  price: number;
  cost: number;
  perShawarma: number;
  freeDailyCap: number;
  scoreVoucherHours: number;
  weekly: { top: number; reward: string; validHours: number; items: string[] };
}
export interface ScoreStats {
  days: number;
  runs: number;
  median: number;
  p90: number;
  best: number;
  average: number;
  over53: number;
  avgOff: number;
  buckets: { label: string; n: number }[];
}
export type GameConfig = Record<string, unknown> & { version: number };

export class ApiError extends Error {
  constructor(public code: string, public status: number, public body: any) {
    super(code);
  }
}

let onSignedOut: () => void = () => {};
export const setSignedOutHandler = (f: () => void) => (onSignedOut = f);

export function loadSession(): Session | null {
  try {
    const s = JSON.parse(localStorage.getItem(KEY) ?? 'null') as Session | null;
    // admin tokens last 12 h; drop a little early so a give never fails half way
    if (!s || Date.now() - s.at > 11.5 * 3600_000) return null;
    return s;
  } catch {
    return null;
  }
}
export function saveSession(s: Session | null) {
  try {
    if (s) localStorage.setItem(KEY, JSON.stringify(s));
    else localStorage.removeItem(KEY);
  } catch {
    /* private mode: session lasts until the tab closes */
  }
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  const s = loadSession();
  let res: Response;
  try {
    res = await fetch(BASE + path, {
      method,
      headers: { 'Content-Type': 'application/json', ...(s ? { Authorization: `Bearer ${s.accessToken}` } : {}) },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError('NETWORK', 0, null);
  }
  const text = await res.text();
  const data = text ? JSON.parse(text) : null;
  if (!res.ok) {
    const code = data?.code ?? (res.status === 429 ? 'TOO_MANY' : `HTTP_${res.status}`);
    if (res.status === 401 && path !== '/auth/admin-login') {
      saveSession(null);
      onSignedOut();
    }
    throw new ApiError(code, res.status, data);
  }
  return data as T;
}

/** The game app hands over a fresh panel token as #/auth/<token>; check it, keep it, wipe it from the URL. */
export async function adoptHashToken(): Promise<Session | null> {
  const m = /^#\/auth\/([\w.-]+)/.exec(location.hash);
  if (!m) return null;
  history.replaceState(null, '', location.pathname + location.search + '#/counter');
  try {
    const res = await fetch(BASE + '/admin/me', { headers: { Authorization: `Bearer ${m[1]}` } });
    if (!res.ok) return null;
    const s: Session = { accessToken: m[1], user: await res.json(), at: Date.now() };
    saveSession(s);
    return s;
  } catch {
    return null;
  }
}

export const api = {
  login: (phone: string, password: string) =>
    call<Omit<Session, 'at'>>('POST', '/auth/admin-login', { phone, password }).then((r) => {
      const s = { ...r, at: Date.now() };
      saveSession(s);
      return s;
    }),
  customers: (phone: string) => call<Customer[]>('GET', `/admin/customers?phone=${encodeURIComponent(phone)}`),
  give: (id: string, item?: string) => call<Voucher>('POST', `/admin/vouchers/${id}/give`, item ? { item } : {}),
  given: () => call<Given[]>('GET', '/admin/vouchers/given'),
  eligible: () => call<Customer[]>('GET', '/admin/vouchers/eligible'),
  stats: () => call<Stats>('GET', '/admin/stats/today'),
  shawarmaBoard: () => call<Board>('GET', '/leaderboard/shawarma'),
  coinBoard: () => call<Board>('GET', '/leaderboard/coins'),
  users: (q: string) => call<UserRow[]>('GET', `/admin/users?q=${encodeURIComponent(q)}`),
  user: (id: string) => call<UserDetail>('GET', `/admin/users/${id}`),
  deleteUser: (id: string) => call<{ id: string; deleted: boolean }>('DELETE', `/admin/users/${id}`),
  patchUser: (id: string, patch: { role?: 'customer' | 'admin'; resetDevice?: boolean; flagged?: boolean }) =>
    call<{ id: string; role: string; flagged: boolean; hasDevice: boolean }>('PATCH', `/admin/users/${id}`, patch),
  rejected: () => call<RejectedRun[]>('GET', '/admin/runs/rejected'),
  rewards: () => call<Rewards>('GET', '/admin/rewards'),
  scores: (days = 7) => call<ScoreStats>('GET', `/admin/stats/scores?days=${days}`),
  config: () => call<GameConfig>('GET', '/admin/config'),
  publishConfig: (patch: unknown) => call<GameConfig>('PUT', '/admin/config', patch),
  winners: () => call<WeeklyWinners[]>('GET', '/admin/weekly/winners'),
  awardWeek: () => call<{ week: string; issued: number }>('POST', '/admin/weekly/award'),
  endWeekNow: () => call<{ week: string; issued: number; reset: number }>('POST', '/admin/weekly/end-now'),
};

/** Text for every error code the panel can see. */
const MESSAGES: Record<string, string> = {
  NETWORK: 'Cannot reach the server. Check the shop Wi-Fi and that the server is running.',
  TOO_MANY: 'Too many tries. Wait a minute and try again.',
  ADMIN_LOGIN_FAILED: 'Staff ID and phone number do not match.',
  ADMIN_LOGIN_DISABLED: 'Admin sign-in is off. Add ADMIN_LOGINS=phone:StaffId in apps/api/.env and restart the server.',
  ADMIN_ONLY: 'This account is not an admin.',
  TOKEN_EXPIRED: 'Signed out. Please sign in again.',
  NO_TOKEN: 'Please sign in.',
  PHONE_TOO_SHORT: 'Type at least 4 digits.',
  ALREADY_REDEEMED: 'Already given. This reward was used before.',
  EXPIRED: 'This reward has expired.',
  PICK_ITEM: 'Pick the item the customer wants first.',
  VOUCHER_NOT_FOUND: 'Reward not found.',
  USER_NOT_FOUND: 'Player not found.',
  CANNOT_DEMOTE_SELF: 'You cannot remove your own admin role.',
  CANNOT_DELETE_SELF: 'You cannot remove yourself.',
  VALIDATION: 'Please check what you typed.',
};
export const errorText = (e: unknown) =>
  e instanceof ApiError ? MESSAGES[e.code] ?? `Something went wrong (${e.code}).` : 'Something went wrong.';

/* ---------------------------------------------------------------- format */
const IST = 'Asia/Kolkata';
export const fmtTime = (iso: string) => new Date(iso).toLocaleTimeString('en-IN', { timeZone: IST, hour: 'numeric', minute: '2-digit' });
export const fmtDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-IN', { timeZone: IST, weekday: 'short', day: 'numeric', month: 'short' });
export const fmtDateTime = (iso: string) => `${fmtDate(iso)}, ${fmtTime(iso)}`;
export const fmtPhone = (p: string) => (p.length === 10 ? `${p.slice(0, 5)} ${p.slice(5)}` : p);
export function fmtLeft(iso: string, now = Date.now()) {
  const ms = new Date(iso).getTime() - now;
  if (ms <= 0) return 'ended';
  const m = Math.floor(ms / 60_000);
  if (m < 60) return `${m} min left`;
  const h = Math.floor(m / 60);
  return h < 48 ? `${h} h ${m % 60} min left` : `${Math.floor(h / 24)} days left`;
}
export const fmtDuration = (ms: number | null) => (ms == null ? '-' : `${Math.floor(ms / 60_000)}:${String(Math.floor(ms / 1000) % 60).padStart(2, '0')}`);
