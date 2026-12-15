function parseApiUrl(value: string | undefined): string {
  const raw = value?.trim();

  if (!raw) {
    throw new Error(
      'NEXT_PUBLIC_API_URL is required. Set it to the API URL reachable from the browser, e.g. http://localhost:8080.',
    );
  }

  const url = URL.canParse(raw) ? new URL(raw) : null;

  if (
    !url ||
    !['http:', 'https:'].includes(url.protocol) ||
    url.username ||
    url.password ||
    url.search ||
    url.hash
  ) {
    // The value is not echoed: it could contain credentials.
    throw new Error(
      'NEXT_PUBLIC_API_URL is invalid. Expected an absolute http(s) URL without credentials, query string or fragment, e.g. http://localhost:8080.',
    );
  }

  return url.href.replace(/\/+$/, '');
}

export const env = {
  // Next.js only inlines NEXT_PUBLIC_ variables accessed by their literal name.
  apiUrl: parseApiUrl(process.env.NEXT_PUBLIC_API_URL),
};
