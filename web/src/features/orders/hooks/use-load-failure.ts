import type { UseQueryResult } from '@tanstack/react-query';
import { type RefObject, useEffect, useRef, useState } from 'react';

/**
 * The failure to show in place of data that never loaded. TanStack Query clears the error at each new
 * attempt, which would alternate the screen between the error and the skeleton at every polling cycle.
 *
 * When a retry asked by the user works, its button leaves the page, and the focus goes to the heading.
 */
export function useLoadFailure(
  { data, error, refetch }: Pick<UseQueryResult, 'data' | 'error' | 'refetch'>,
  heading: RefObject<HTMLHeadingElement | null>,
) {
  const [lastError, setLastError] = useState(error);
  const [retrying, setRetrying] = useState(false);
  const [failedRetries, setFailedRetries] = useState(0);

  if (error && error !== lastError) {
    setLastError(error);
  }

  const retryButton = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const button = retryButton.current;
    if (retrying || !button) {
      return;
    }

    retryButton.current = null;
    // Anything else in focus was chosen by the user in the meantime.
    if (!button.isConnected && document.activeElement === document.body) {
      heading.current?.focus();
    }
  }, [retrying, heading]);

  async function retry(button: HTMLButtonElement) {
    retryButton.current = button;
    setRetrying(true);
    const result = await refetch();
    setRetrying(false);
    if (result.isError) {
      setFailedRetries((count) => count + 1);
    }
  }

  return {
    error: data === undefined ? (error ?? lastError) : null,
    retry: (button: HTMLButtonElement) => void retry(button),
    /** Only for attempts the user asked for; the automatic ones stay silent. */
    retrying,
    failedRetries,
  };
}
