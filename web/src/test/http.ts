import { vi } from 'vitest';

/** Replaces fetch. Each test says what each call answers. */
export function stubFetch() {
  const fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal('fetch', fetchMock);

  return fetchMock;
}

export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status });
}

/** What fetch throws when the server cannot be reached. */
export function networkFailure(): TypeError {
  return new TypeError('Failed to fetch');
}
