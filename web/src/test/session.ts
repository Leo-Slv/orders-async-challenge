import { enter } from '@/lib/auth/session';

import { jsonResponse, type stubFetch } from './http';

export const sessionBody = (accessToken = 'first', expiresIn = 900) => ({
  accessToken,
  expiresIn,
  user: { name: 'Maria Silva' },
});

/** Opens a session in the application, as the login does. */
export async function signIn(
  fetchMock: ReturnType<typeof stubFetch>,
  accessToken?: string,
  expiresIn?: number,
) {
  fetchMock.mockResolvedValueOnce(
    jsonResponse(sessionBody(accessToken, expiresIn)),
  );
  await enter('/auth/login', {});
  fetchMock.mockClear();
}
