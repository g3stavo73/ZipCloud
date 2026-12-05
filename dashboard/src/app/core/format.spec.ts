import { describe, expect, it } from 'vitest';
import {
  formatBytes,
  formatClock,
  formatDuration,
  formatHours,
  formatMoney,
  formatPercent,
  formatRelative,
} from './format';

describe('format helpers', () => {
  it('formats money and hours for the dashboard', () => {
    expect(formatMoney(4.5)).toBe('$4.50');
    expect(formatMoney(1234.5)).toBe('$1,234.50');
    expect(formatHours(3.45)).toBe('3.5 h');
    expect(formatPercent(64.2)).toBe('64%');
    expect(formatBytes(4_294_967_296)).toBe('4.0 GiB');
    expect(formatBytes(524_288_000)).toBe('500 MiB');
  });

  it('formats durations and clocks', () => {
    expect(formatDuration(0)).toBe('0s');
    expect(formatDuration(59)).toBe('59s');
    expect(formatDuration(3_661)).toBe('1h 1m');
    expect(formatClock(3_661)).toBe('01:01:01');
  });

  it('formats relative timestamps', () => {
    const now = Date.parse('2026-12-05T12:00:00Z');
    expect(formatRelative(new Date(now - 20_000).toISOString(), now)).toBe('just now');
    expect(formatRelative(new Date(now - 5 * 60_000).toISOString(), now)).toBe('5m ago');
    expect(formatRelative(new Date(now - 3 * 3_600_000).toISOString(), now)).toBe('3h ago');
    expect(formatRelative(undefined, now)).toBe('—');
  });
});
