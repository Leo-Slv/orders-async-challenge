'use client';

import { LoaderCircle } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { type ReactNode, useRef, useState, useSyncExternalStore } from 'react';
import type { FieldValues, Path, UseFormReturn } from 'react-hook-form';

import { Notice } from '@/components/notice';
import { Button } from '@/components/ui/button';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { useSession } from '@/lib/auth/session';
import { ApiError } from '@/lib/http/api-error';
import { pageAfterLogin } from '@/lib/routes';

interface AuthFormProps<Values extends FieldValues> {
  form: UseFormReturn<Values>;
  submitLabel: string;
  pendingLabel: string;
  /** Opens the session, or throws. */
  send: (values: Values) => Promise<void>;
  children: ReactNode;
}

const noUpdates = () => () => {};
const focus = (element: HTMLElement | null) => element?.focus();

export function AuthForm<Values extends FieldValues>({
  form,
  submitLabel,
  pendingLabel,
  send,
  children,
}: AuthFormProps<Values>) {
  const router = useRouter();
  const session = useSession();
  const sending = useRef(false);
  const [pending, setPending] = useState(false);
  const [failure, setFailure] = useState<{ error: unknown } | null>(null);
  const [failures, setFailures] = useState(0);
  const hydrated = useSyncExternalStore(
    noUpdates,
    () => true,
    () => false,
  );

  async function submit(values: Values) {
    // The button is only disabled on the next render, too late for the second click of a fast pair.
    if (sending.current) {
      return;
    }

    sending.current = true;
    setPending(true);
    setFailure(null);
    try {
      await send(values);
      // Still pending until the next page replaces this one.
      router.replace(pageAfterLogin(window.location.search));
    } catch (error) {
      sending.current = false;
      setPending(false);
      if (!showInFields(form, error)) {
        setFailure({ error });
        setFailures((count) => count + 1);
      }
    }
  }

  return (
    <form
      noValidate
      className="grid gap-5"
      onChange={() => setFailure(null)}
      onSubmit={(event) => void form.handleSubmit(submit)(event)}
    >
      {session.status === 'ended' && session.reason === 'expired' && (
        <Notice variant="warning" role="status">
          Sua sessão terminou. Entre de novo.
        </Notice>
      )}
      {children}
      {failure && (
        // The key makes each failure a new notice, which is announced and receives the focus again.
        <Notice
          key={failures}
          ref={focus}
          variant="error"
          role="alert"
          tabIndex={-1}
        >
          {getErrorMessage(failure.error)}
        </Notice>
      )}
      {/* Before the hydration, the browser itself would send the form, with the password in the URL. */}
      <Button type="submit" disabled={!hydrated || pending}>
        {pending && (
          <LoaderCircle
            aria-hidden
            className="animate-spin motion-reduce:animate-none"
          />
        )}
        {pending ? pendingLabel : submitLabel}
      </Button>
    </form>
  );
}

/** Returns false when the failure does not belong to any field of the form. */
function showInFields<Values extends FieldValues>(
  form: UseFormReturn<Values>,
  error: unknown,
): boolean {
  if (!(error instanceof ApiError)) {
    return false;
  }

  const fieldErrors: Record<string, string[]> =
    error.code === 'email_already_registered'
      ? { email: [getErrorMessage(error)] }
      : error.fieldErrors;
  const found = Object.keys(form.getValues()).filter(
    (field) => fieldErrors[field],
  );
  found.forEach((field, index) =>
    form.setError(
      field as Path<Values>,
      { message: fieldErrors[field]?.join(' ') },
      { shouldFocus: index === 0 },
    ),
  );

  return found.length > 0;
}
