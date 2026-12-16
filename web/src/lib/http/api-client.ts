import { z } from 'zod';

import { env } from '@/lib/env';

import { ApiError, type ClientErrorCode } from './api-error';

export const REQUEST_TIMEOUT_MS = 10_000;

const problemSchema = z.object({
  code: z.string(),
  errors: z.record(z.string(), z.array(z.string())).nullish(),
});

interface RequestOptions<T> {
  schema: z.ZodType<T>;
  signal?: AbortSignal;
  /** Only for what may take longer than usual. */
  timeoutMs?: number;
}

export function apiGet<T>(
  path: string,
  options: RequestOptions<T>,
): Promise<T> {
  return send(path, { method: 'GET' }, options);
}

export function apiPost<T>(
  path: string,
  body: unknown,
  options: RequestOptions<T>,
): Promise<T> {
  return send(
    path,
    {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    },
    options,
  );
}

async function send<T>(
  path: string,
  init: RequestInit,
  { schema, signal, timeoutMs = REQUEST_TIMEOUT_MS }: RequestOptions<T>,
): Promise<T> {
  const { status, ok, text } = await exchange(path, init, timeoutMs, signal);
  const body = parseJson(text);

  if (!ok) {
    const problem = problemSchema.safeParse(body);
    throw problem.success
      ? new ApiError({
          status,
          code: problem.data.code,
          fieldErrors: problem.data.errors ?? undefined,
        })
      : clientError('invalid_response', status);
  }

  const result = schema.safeParse(body);
  if (!result.success) {
    throw clientError('invalid_response', status, result.error);
  }

  return result.data;
}

/** Reads the body here too, because the timeout and the network failures also apply to it. */
async function exchange(
  path: string,
  init: RequestInit,
  timeoutMs: number,
  signal?: AbortSignal,
) {
  const timeout = AbortSignal.timeout(timeoutMs);

  try {
    const response = await fetch(`${env.apiUrl}${path}`, {
      ...init,
      cache: 'no-store',
      signal: signal ? AbortSignal.any([signal, timeout]) : timeout,
    });

    return {
      status: response.status,
      ok: response.ok,
      text: await response.text(),
    };
  } catch (cause) {
    // Cancelled by the caller, which is not a failure to report.
    if (signal?.aborted) {
      throw cause;
    }

    throw clientError(
      timeout.aborted ? 'timeout' : 'network_error',
      null,
      cause,
    );
  }
}

function parseJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    // Undefined matches no schema, so it becomes an invalid response.
    return undefined;
  }
}

function clientError(
  code: ClientErrorCode,
  status: number | null,
  cause?: unknown,
) {
  return new ApiError({ status, code, cause });
}
