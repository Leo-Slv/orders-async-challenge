import { beforeEach, describe, expect, it, vi } from 'vitest';

async function loadEnv(apiUrl: string | undefined) {
  vi.stubEnv('NEXT_PUBLIC_API_URL', apiUrl);
  return (await import('./env')).env;
}

describe('env', () => {
  // The variable is read when the module loads.
  beforeEach(() => {
    vi.resetModules();
  });

  it.each([
    ['http://localhost:8080', 'http://localhost:8080'],
    ['https://api.example.com', 'https://api.example.com'],
    ['http://localhost:8080/', 'http://localhost:8080'],
    ['https://example.com/api/', 'https://example.com/api'],
    ['  http://localhost:8080  ', 'http://localhost:8080'],
  ])('reads "%s" as "%s"', async (value, expected) => {
    expect((await loadEnv(value)).apiUrl).toBe(expected);
  });

  it.each([undefined, '', '   '])(
    'rejects a missing value: %j',
    async (value) => {
      await expect(loadEnv(value)).rejects.toThrow(
        'NEXT_PUBLIC_API_URL is required',
      );
    },
  );

  it.each([
    'localhost:8080',
    '/api',
    'ftp://localhost',
    'http://localhost:8080?debug=1',
    'http://localhost:8080#top',
  ])('rejects an invalid value: %s', async (value) => {
    await expect(loadEnv(value)).rejects.toThrow(
      'NEXT_PUBLIC_API_URL is invalid',
    );
  });

  it('rejects credentials without exposing them in the message', async () => {
    const error = await loadEnv('http://user:secret@localhost:8080').catch(
      (reason: unknown) => reason,
    );

    expect(error).toBeInstanceOf(Error);
    expect(String(error)).toContain('NEXT_PUBLIC_API_URL is invalid');
    expect(String(error)).not.toContain('secret');
  });
});
