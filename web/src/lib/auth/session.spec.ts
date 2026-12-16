import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { sessionBody } from '@/test/session';

let session: typeof import('./session');
let fetchMock: ReturnType<typeof stubFetch>;

// The session belongs to the page, so each test loads the module again.
beforeEach(async () => {
  vi.resetModules();
  session = await import('./session');
  fetchMock = stubFetch();
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

const answer = (body: object, status = 200) =>
  fetchMock.mockResolvedValueOnce(jsonResponse(body, status));
const refuse = (code: string, status: number) =>
  answer({ code, status }, status);
const addresses = () =>
  fetchMock.mock.calls.map(([address]) =>
    String(address).slice('http://localhost:8080'.length),
  );
const enter = async (token = 'first', expiresIn?: number) => {
  answer(sessionBody(token, expiresIn));
  await session.enter('/auth/login', {});
};

describe('loading the page', () => {
  it('recovers the session of the cookie', async () => {
    answer(sessionBody());
    await session.restoreSession();

    expect(session.getAccessToken()).toBe('first');
    expect(fetchMock.mock.calls[0]?.[1]).toMatchObject({
      method: 'POST',
      credentials: 'include',
      keepalive: true,
    });
    // Anything else would make the browser ask for permission first.
    expect(fetchMock.mock.calls[0]?.[1]).not.toHaveProperty('headers');
    expect(fetchMock.mock.calls[0]?.[1]).not.toHaveProperty('body');
  });

  it('asks only once, even if React mounts twice', async () => {
    answer(sessionBody());
    await Promise.all([session.restoreSession(), session.restoreSession()]);

    expect(fetchMock).toHaveBeenCalledTimes(1);
  });
});

describe('renewal', () => {
  it('waits for the cookie of another tab, and tries once more', async () => {
    await enter();
    refuse('refresh_conflict', 409);
    answer(sessionBody('second'));

    const renewing = session.renewAfter('first');
    await vi.advanceTimersByTimeAsync(999);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    await vi.advanceTimersByTimeAsync(1);

    await expect(renewing).resolves.toBe('second');
  });

  it('ends the session after a second conflict', async () => {
    await enter();
    refuse('refresh_conflict', 409);
    refuse('refresh_conflict', 409);

    const renewing = expect(session.renewAfter('first')).rejects.toMatchObject({
      code: 'refresh_conflict',
    });
    await vi.advanceTimersByTimeAsync(1_000);
    await renewing;

    expect(session.getAccessToken()).toBeNull();
  });

  it('ends the session that the API refuses, and asks nothing else', async () => {
    await enter();
    refuse('session_expired', 401);

    await expect(session.renewAfter('first')).rejects.toThrow();
    await expect(session.renewAfter('first')).rejects.toMatchObject({
      code: 'session_expired',
    });

    expect(addresses()).toEqual(['/auth/login', '/auth/refresh']);
  });

  it.each([
    ['no network', () => Promise.reject(networkFailure())],
    [
      'a failure of the API',
      () => Promise.resolve(jsonResponse({ code: 'internal_error' }, 500)),
    ],
    ['an unexpected answer', () => Promise.resolve(new Response('<html>'))],
  ])('keeps the session with %s, and tries again later', async (_, failure) => {
    await enter();
    fetchMock.mockImplementationOnce(failure);
    await expect(session.renewAfter('first')).rejects.toThrow();
    expect(session.getAccessToken()).toBe('first');

    answer(sessionBody('second'));
    await expect(session.renewAfter('first')).resolves.toBe('second');
  });

  it('renews the token of a connection only close to its end', async () => {
    await enter('first', 60);
    await vi.advanceTimersByTimeAsync(29_999);
    await expect(session.getFreshAccessToken()).resolves.toBe('first');

    await vi.advanceTimersByTimeAsync(1);
    answer(sessionBody('second', 60));
    await expect(session.getFreshAccessToken()).resolves.toBe('second');
  });

  it('takes turns with the other tabs where the browser allows it', async () => {
    const request = vi.fn((_: string, task: () => Promise<unknown>) => task());
    vi.stubGlobal('navigator', { locks: { request } });

    await enter();
    answer(sessionBody('second'));
    await session.renewAfter('first');
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));
    await session.leave();

    expect(request.mock.calls.map(([name]) => name)).toEqual([
      'orderflow-session',
      'orderflow-session',
      'orderflow-session',
    ]);
  });
});

describe('leaving', () => {
  it('ends the session on the server and in the other tabs', async () => {
    vi.useRealTimers();
    await enter();
    vi.resetModules();
    const otherTab = await import('./session');
    answer(sessionBody('of the other tab'));
    await otherTab.restoreSession();

    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));
    await session.leave();

    expect(addresses().at(-1)).toBe('/auth/logout');
    expect(session.getAccessToken()).toBeNull();
    await vi.waitFor(() => expect(otherTab.getAccessToken()).toBeNull());
  });

  it('keeps the session when the API does not answer', async () => {
    await enter();
    fetchMock.mockRejectedValueOnce(networkFailure());

    await expect(session.leave()).rejects.toMatchObject({
      code: 'network_error',
    });
    expect(session.getAccessToken()).toBe('first');
  });

  it('discards a renewal that arrives after it', async () => {
    await enter();
    const late = Promise.withResolvers<Response>();
    fetchMock.mockReturnValueOnce(late.promise);
    const renewing = expect(session.renewAfter('first')).rejects.toThrow();
    session.endSession('left');
    late.resolve(jsonResponse(sessionBody('second')));
    await renewing;

    expect(session.getAccessToken()).toBeNull();
  });

  it('can be followed by another login', async () => {
    await enter();
    session.endSession('left');
    await enter('second');

    expect(session.getAccessToken()).toBe('second');
  });
});
