'use client';

import { useRouter } from 'next/navigation';
import { type ReactNode, useEffect, useRef, useState } from 'react';

import { PageMain } from '@/components/page-main';
import { Skeleton } from '@/components/ui/skeleton';
import { ErrorState } from '@/features/errors/components/error-state';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { restoreSession, useSession } from '@/lib/auth/session';
import { IDLE_POLLING_MS } from '@/lib/constants/polling';
import { loginFrom, routes } from '@/lib/routes';

/**
 * Shows its content only with a session, and takes everyone else to the login. Without the content, there
 * is no data, reading or connection left from the last user.
 */
export function RequireSession({ children }: { children: ReactNode }) {
  const session = useSession();
  const router = useRouter();

  useEffect(() => {
    if (session.status === 'restoring') {
      void restoreSession();
    } else if (session.status === 'ended') {
      router.replace(
        session.reason === 'left'
          ? routes.login
          : loginFrom(window.location.pathname),
      );
    }
  }, [session, router]);

  return session.status === 'active' ? (
    children
  ) : (
    <PageMain>
      {session.status === 'unreachable' ? (
        <Unreachable error={session.error} />
      ) : (
        <div role="status" className="space-y-4">
          <span className="sr-only">Carregando…</span>
          <Skeleton className="h-10 w-48" />
          <Skeleton className="h-64" />
        </div>
      )}
    </PageMain>
  );
}

/** The API did not answer, which says nothing about the session. Keeps trying, like the orders do. */
function Unreachable({ error }: { error: unknown }) {
  const [retrying, setRetrying] = useState(false);
  const [failedRetries, setFailedRetries] = useState(0);
  const askedByUser = useRef(false);

  useEffect(() => {
    const timer = setInterval(() => void restoreSession(), IDLE_POLLING_MS);

    return () => {
      clearInterval(timer);
      if (askedByUser.current) {
        // The button in focus left the page, so the keyboard goes on from the heading of the next one.
        setTimeout(() => document.querySelector('h1')?.focus());
      }
    };
  }, []);

  async function retry() {
    askedByUser.current = true;
    setRetrying(true);
    await restoreSession();
    askedByUser.current = false;
    setRetrying(false);
    setFailedRetries((count) => count + 1);
  }

  return (
    <ErrorState
      title="Não foi possível abrir a sua sessão"
      message={getErrorMessage(error)}
      onRetry={() => void retry()}
      retrying={retrying}
      failedRetries={failedRetries}
    />
  );
}
