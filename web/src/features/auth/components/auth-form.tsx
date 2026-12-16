'use client';

import { type ReactNode, useState, useSyncExternalStore } from 'react';
import type { FieldValues, UseFormReturn } from 'react-hook-form';

import { Notice } from '@/components/notice';
import { Button } from '@/components/ui/button';

interface AuthFormProps<Values extends FieldValues> {
  form: UseFormReturn<Values>;
  submitLabel: string;
  /** Shown when the fields are valid: there is no authentication yet, and the form does not pretend. */
  unavailable: string;
  children: ReactNode;
}

const noUpdates = () => () => {};
const focus = (element: HTMLElement | null) => element?.focus();

export function AuthForm<Values extends FieldValues>({
  form,
  submitLabel,
  unavailable,
  children,
}: AuthFormProps<Values>) {
  /** How many times valid fields were sent since the last change. */
  const [attempts, setAttempts] = useState(0);
  const hydrated = useSyncExternalStore(
    noUpdates,
    () => true,
    () => false,
  );

  return (
    <form
      noValidate
      className="grid gap-5"
      onChange={() => setAttempts(0)}
      onSubmit={(event) =>
        void form.handleSubmit(() => setAttempts((count) => count + 1))(event)
      }
    >
      {children}
      {attempts > 0 && (
        // The key makes each attempt a new notice, which is announced and receives the focus again.
        <Notice
          key={attempts}
          ref={focus}
          variant="error"
          role="alert"
          tabIndex={-1}
        >
          {unavailable}
        </Notice>
      )}
      {/* Before the hydration, the browser itself would send the form, with the password in the URL. */}
      <Button type="submit" disabled={!hydrated}>
        {submitLabel}
      </Button>
    </form>
  );
}
