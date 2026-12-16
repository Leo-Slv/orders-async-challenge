'use client';

import { useRef, useState } from 'react';

import { noticeVariants } from '@/components/notice';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { leave, useSession } from '@/lib/auth/session';
import { cn } from '@/lib/utils';

/** Who is in, and the way out. Empty without a session. */
export function UserMenu() {
  const session = useSession();
  const [leaving, setLeaving] = useState(false);
  const [failure, setFailure] = useState<unknown>(null);
  const leaveButton = useRef<HTMLButtonElement>(null);

  if (session.status !== 'active') {
    return null;
  }

  async function handleLeave() {
    if (leaving) {
      return;
    }

    setLeaving(true);
    setFailure(null);
    try {
      await leave();
    } catch (error) {
      setFailure(error);
    } finally {
      setLeaving(false);
    }
  }

  return (
    <>
      <span title={session.userName} className="min-w-0 truncate text-sm">
        {session.userName}
      </span>
      <button
        ref={leaveButton}
        type="button"
        // Unlike disabled, it keeps the keyboard focus on the button.
        aria-disabled={leaving}
        onClick={() => void handleLeave()}
        className="h-9 shrink-0 rounded-md text-sm font-semibold text-primary hover:text-primary-hover aria-disabled:cursor-progress aria-disabled:text-muted-foreground"
      >
        {leaving ? 'Saindo…' : 'Sair'}
      </button>
      {failure !== null && (
        // Over the page, so it has to be possible to take it out of the way.
        <div
          className={cn(
            noticeVariants({ variant: 'error' }),
            'absolute top-full right-4 z-40 mt-2 flex max-w-[calc(100%-2rem)] items-start gap-3 sm:right-8',
          )}
        >
          <p role="alert">
            Não foi possível sair: você continua na sua conta.{' '}
            {getErrorMessage(failure)}
          </p>
          <button
            type="button"
            onClick={() => {
              setFailure(null);
              leaveButton.current?.focus();
            }}
            className="shrink-0 font-semibold underline underline-offset-4"
          >
            Fechar
          </button>
        </div>
      )}
    </>
  );
}
