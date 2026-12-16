import { CircleAlert } from 'lucide-react';

import { Button } from '@/components/ui/button';

interface ErrorStateProps {
  title: string;
  message: string;
  onRetry: (button: HTMLButtonElement) => void;
  retrying?: boolean;
  /** How many times the user tried again in vain. Each one is announced, even with the same message. */
  failedRetries?: number;
}

export function ErrorState({
  title,
  message,
  onRetry,
  retrying = false,
  failedRetries = 0,
}: ErrorStateProps) {
  return (
    <div className="flex flex-col items-center gap-4 rounded-lg border bg-card px-4 py-12 text-center">
      <CircleAlert aria-hidden className="size-8 text-destructive" />
      <div key={failedRetries} role="alert" className="space-y-1">
        <h2 className="text-xl font-semibold">{title}</h2>
        <p className="text-sm text-muted-foreground">{message}</p>
      </div>
      <Button
        variant="outline"
        // Unlike disabled, it keeps the keyboard focus on the button.
        aria-disabled={retrying}
        className="aria-disabled:cursor-progress"
        onClick={(event) => {
          if (!retrying) {
            onRetry(event.currentTarget);
          }
        }}
      >
        {retrying ? 'Tentando novamente…' : 'Tentar novamente'}
      </Button>
    </div>
  );
}
