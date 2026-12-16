import { act } from '@testing-library/react';
import { vi } from 'vitest';

/** Replaces matchMedia, which jsdom does not have. Every query has the same answer. */
export function stubViewport(initial: { wide: boolean }) {
  let matches = initial.wide;
  const listeners = new Set<() => void>();
  vi.stubGlobal('matchMedia', () => ({
    get matches() {
      return matches;
    },
    addEventListener: (_: string, listener: () => void) =>
      listeners.add(listener),
    removeEventListener: (_: string, listener: () => void) =>
      listeners.delete(listener),
  }));

  return {
    setWide(wide: boolean) {
      matches = wide;
      act(() => listeners.forEach((notify) => notify()));
    },
  };
}
