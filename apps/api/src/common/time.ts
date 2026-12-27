import { Injectable } from '@nestjs/common';

/** All "days" and "weeks" are in India time, whatever the server's timezone. */
const IST_MS = 5.5 * 60 * 60 * 1000;

/** Injectable clock so tests can move time forward. */
@Injectable()
export class Clock {
  now(): Date {
    return new Date();
  }
}

export function istDay(d: Date): string {
  return new Date(d.getTime() + IST_MS).toISOString().slice(0, 10);
}

/** Monday (IST) of the week containing d. */
export function istWeek(d: Date): string {
  const local = new Date(d.getTime() + IST_MS);
  const dow = (local.getUTCDay() + 6) % 7; // Monday = 0
  local.setUTCDate(local.getUTCDate() - dow);
  return local.toISOString().slice(0, 10);
}

export function previousWeek(week: string): string {
  const d = new Date(week + 'T00:00:00Z');
  d.setUTCDate(d.getUTCDate() - 7);
  return d.toISOString().slice(0, 10);
}

/** Instant when the IST week that starts on `week` ends (Sunday 23:59:59.999 IST). */
export function weekEndsAt(week: string): Date {
  return new Date(new Date(week + 'T00:00:00Z').getTime() + 7 * 864e5 - IST_MS - 1);
}

/** Next IST midnight after d. */
export function nextIstMidnight(d: Date): Date {
  const day = istDay(d);
  return new Date(new Date(day + 'T00:00:00Z').getTime() + 864e5 - IST_MS);
}

/** Instant when the IST day `day` (YYYY-MM-DD) starts. */
export function istDayStart(day: string): Date {
  return new Date(new Date(day + 'T00:00:00Z').getTime() - IST_MS);
}
