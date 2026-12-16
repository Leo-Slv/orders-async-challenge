import { endSession, getAccessToken, renewAfter } from '@/lib/auth/session';

import { ApiError } from './api-error';
import { jsonPost, request, type RequestOptions } from './request';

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
  return send(path, jsonPost(body), options);
}

/**
 * With an expired token, renews the session once and repeats the request. It is safe even for what creates
 * something, because the API refused the first one before doing anything.
 */
async function send<T>(
  path: string,
  init: RequestInit,
  options: RequestOptions<T>,
): Promise<T> {
  const token = getAccessToken();
  try {
    return await request(path, withToken(init, token), options);
  } catch (error) {
    if (!isUnauthenticated(error)) {
      throw error;
    }
  }

  const renewed = await renewAfter(token);
  try {
    return await request(path, withToken(init, renewed), options);
  } catch (error) {
    if (isUnauthenticated(error)) {
      endSession('expired');
    }
    throw error;
  }
}

function withToken(init: RequestInit, token: string | null): RequestInit {
  return token === null
    ? init
    : {
        ...init,
        headers: { ...init.headers, Authorization: `Bearer ${token}` },
      };
}

function isUnauthenticated(error: unknown) {
  return error instanceof ApiError && error.status === 401;
}
