import { describe, expect, it, vi } from 'vitest';

import { formatCurrency } from '@/lib/format-currency';

import { shortId } from './format';

describe.each(['UTC', 'Asia/Tokyo'])('in a browser at %s', (timeZone) => {
  it('formats instants in America/Sao_Paulo', async () => {
    vi.stubEnv('TZ', timeZone);
    // The formatters are created when the module loads, and take the time zone of that moment.
    vi.resetModules();
    const { formatDateTime, formatDateTimeWithSeconds, formatTime } =
      await import('./format');
    expect(new Date(0).getHours()).toBe(timeZone === 'UTC' ? 0 : 9);

    // In São Paulo it is still the day before.
    const instant = '2026-12-15T01:45:30.123456Z';
    expect(formatDateTime(instant)).toBe('14/12/2026, 22:45');
    expect(formatDateTimeWithSeconds(instant)).toBe('14/12/2026, 22:45:30');
    expect(formatTime(Date.parse(instant))).toBe('22:45:30');
  });
});

it('formats amounts in BRL', () => {
  // Intl separates the symbol with a no-break space.
  expect(formatCurrency(999_999_999.99)).toBe('R$ 999.999.999,99');
  expect(formatCurrency(199.9)).toBe('R$ 199,90');
});

it('shortens the id to its last 8 characters', () => {
  expect(shortId('0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47')).toBe('8e1b0c47');
});
