import { describe, expect, it, vi } from 'vitest';
import { z } from 'zod';

import { readGolden } from '@/test/goldens';
import { getAccessToken } from '@/lib/auth/session';
import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { sessionBody, signIn } from '@/test/session';

import { apiGet, apiPost } from './api-client';
import { ApiError } from './api-error';
import { REQUEST_TIMEOUT_MS } from './request';

const schema = z.object({ name: z.string() });

async function failureOf(request: Promise<unknown>): Promise<unknown> {
  return request.then(
    () => expect.fail('The request should have failed.'),
    (error: unknown) => error,
  );
}

/** Answers like the browser: rejects with the reason as soon as the signal is aborted. */
function rejectOnAbort(signal: AbortSignal | null | undefined) {
  return new Promise<never>((_, reject) => {
    signal?.addEventListener('abort', () => reject(signal.reason as Error));
  });
}

describe('api client', () => {
  it('returns the validated body and ignores unknown fields', async () => {
    const fetchMock = stubFetch();
    fetchMock.mockResolvedValue(jsonResponse({ name: 'a', extra: 1 }));

    await expect(apiGet('/things', { schema })).resolves.toEqual({ name: 'a' });
    expect(fetchMock.mock.calls[0]?.[0]).toBe('http://localhost:8080/things');
  });

  it('sends the body as JSON', async () => {
    const fetchMock = stubFetch();
    fetchMock.mockResolvedValue(jsonResponse({ name: 'a' }, 201));

    await apiPost('/things', { amount: 1234.5 }, { schema });

    expect(fetchMock.mock.calls[0]?.[1]).toMatchObject({
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: '{"amount":1234.5}',
    });
  });

  it.each([
    ['Order_not_found', 404, 'order_not_found', {}],
    [
      'Invalid_order',
      400,
      'validation_error',
      {
        customer: ['O cliente não pode ficar em branco.'],
        product: ['Informe o produto como texto.'],
        amount: ['O valor deve ser maior que zero.'],
      },
    ],
  ])(
    'converts the problem %s of the API',
    async (golden, status, code, fieldErrors) => {
      stubFetch().mockResolvedValue(jsonResponse(readGolden(golden), status));

      const error = await failureOf(apiGet('/things', { schema }));

      expect(error).toBeInstanceOf(ApiError);
      expect(error).toMatchObject({ status, code, fieldErrors });
    },
  );

  it('accepts null errors, which the OpenAPI document allows', async () => {
    stubFetch().mockResolvedValue(
      jsonResponse({ code: 'internal_error', errors: null }, 500),
    );

    expect(await failureOf(apiGet('/things', { schema }))).toMatchObject({
      code: 'internal_error',
      fieldErrors: {},
    });
  });

  it.each([
    ['a body that is not JSON', new Response('<html>', { status: 200 }), 200],
    ['an empty body', new Response(null, { status: 204 }), 204],
    ['a field out of the contract', jsonResponse({ name: 1 }), 200],
    ['an error without a problem', new Response('Bad', { status: 502 }), 502],
  ])('reports %s as an invalid response', async (_, response, status) => {
    stubFetch().mockResolvedValue(response);

    expect(await failureOf(apiGet('/things', { schema }))).toMatchObject({
      status,
      code: 'invalid_response',
    });
  });

  it('reports a network failure', async () => {
    stubFetch().mockRejectedValue(networkFailure());

    expect(await failureOf(apiGet('/things', { schema }))).toMatchObject({
      status: null,
      code: 'network_error',
    });
  });

  it('reports a connection lost while reading the body', async () => {
    const body = new ReadableStream({
      start: (controller) => controller.error(networkFailure()),
    });
    stubFetch().mockResolvedValue(new Response(body, { status: 201 }));

    expect(await failureOf(apiPost('/things', {}, { schema }))).toMatchObject({
      code: 'network_error',
    });
  });

  it.each(['the headers', 'the body'])(
    'times out after 10 seconds waiting for %s',
    async (part) => {
      const timeout = new AbortController();
      const timeoutSpy = vi
        .spyOn(AbortSignal, 'timeout')
        .mockReturnValue(timeout.signal);
      stubFetch().mockImplementation((_, init) => {
        const pending = rejectOnAbort(init?.signal);
        if (part === 'the headers') {
          return pending;
        }

        const response = new Response();
        vi.spyOn(response, 'text').mockReturnValue(pending);
        return Promise.resolve(response);
      });

      // With the signal of a query, to prove that both are in effect.
      const request = failureOf(
        apiGet('/things', { schema, signal: new AbortController().signal }),
      );
      timeout.abort();

      expect(await request).toMatchObject({ status: null, code: 'timeout' });
      expect(timeoutSpy).toHaveBeenCalledWith(REQUEST_TIMEOUT_MS);
      expect(REQUEST_TIMEOUT_MS).toBe(10_000);
    },
  );

  it('does not turn a cancellation into an API error', async () => {
    stubFetch().mockImplementation((_, init) => rejectOnAbort(init?.signal));
    const caller = new AbortController();

    const request = failureOf(
      apiGet('/things', { schema, signal: caller.signal }),
    );
    caller.abort();

    expect(await request).not.toBeInstanceOf(ApiError);
  });
});

describe('with a session', () => {
  const unauthenticated = () =>
    jsonResponse({ code: 'unauthenticated', status: 401 }, 401);
  const addressed = (fetchMock: ReturnType<typeof stubFetch>) =>
    fetchMock.mock.calls.map(
      ([address, init]) =>
        `${String(address).slice('http://localhost:8080'.length)} ${new Headers(init?.headers).get('Authorization')}`,
    );

  it('sends the token, and never the cookie', async () => {
    const fetchMock = stubFetch();
    await signIn(fetchMock);
    fetchMock.mockResolvedValue(jsonResponse({ name: 'a' }));

    await apiPost('/things', {}, { schema });

    const init = fetchMock.mock.calls[0]?.[1];
    expect(init?.headers).toEqual({
      'Content-Type': 'application/json',
      Authorization: 'Bearer first',
    });
    expect(init?.credentials).toBeUndefined();
  });

  it('renews once for every call refused together, and repeats each one', async () => {
    const fetchMock = stubFetch();
    await signIn(fetchMock);
    fetchMock.mockImplementation((address, init) => {
      if (String(address).endsWith('/auth/refresh')) {
        return Promise.resolve(jsonResponse(sessionBody('second')));
      }
      const token = new Headers(init?.headers).get('Authorization');

      return Promise.resolve(
        token === 'Bearer second'
          ? jsonResponse({ name: 'a' })
          : unauthenticated(),
      );
    });

    await expect(
      Promise.all([
        apiGet('/a', { schema }),
        apiGet('/b', { schema }),
        apiPost('/c', {}, { schema }),
      ]),
    ).resolves.toHaveLength(3);

    expect(addressed(fetchMock).sort()).toEqual([
      '/a Bearer first',
      '/a Bearer second',
      '/auth/refresh null',
      '/b Bearer first',
      '/b Bearer second',
      '/c Bearer first',
      '/c Bearer second',
    ]);
  });

  it('does not renew again when another call already did', async () => {
    const fetchMock = stubFetch();
    await signIn(fetchMock);
    const late = Promise.withResolvers<Response>();
    fetchMock.mockReturnValueOnce(late.promise);
    const request = apiGet('/late', { schema });
    await signIn(fetchMock, 'second');
    fetchMock.mockResolvedValue(jsonResponse({ name: 'a' }));
    late.resolve(unauthenticated());

    await request;

    expect(addressed(fetchMock)).toEqual(['/late Bearer second']);
  });

  it('ends the session when the repeated call is also refused', async () => {
    const fetchMock = stubFetch();
    await signIn(fetchMock);
    fetchMock
      .mockResolvedValueOnce(unauthenticated())
      .mockResolvedValueOnce(jsonResponse(sessionBody('second')))
      .mockResolvedValueOnce(unauthenticated());

    expect(await failureOf(apiGet('/things', { schema }))).toMatchObject({
      status: 401,
    });

    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(getAccessToken()).toBeNull();
  });

  it('keeps the session when the renewal does not get an answer', async () => {
    const fetchMock = stubFetch();
    await signIn(fetchMock);
    fetchMock
      .mockResolvedValueOnce(unauthenticated())
      .mockRejectedValueOnce(networkFailure());

    expect(await failureOf(apiGet('/things', { schema }))).toMatchObject({
      code: 'network_error',
    });
    expect(getAccessToken()).toBe('first');
  });
});

it('uses the time limit of the call when it has one', async () => {
  const timeoutSpy = vi.spyOn(AbortSignal, 'timeout');
  stubFetch().mockResolvedValue(jsonResponse({ name: 'a' }));

  await apiPost('/things', {}, { schema, timeoutMs: 25_000 });

  expect(timeoutSpy).toHaveBeenCalledWith(25_000);
});
