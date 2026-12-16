import type { ComponentProps } from 'react';

import { cn } from '@/lib/utils';

function Input({ className, ...props }: ComponentProps<'input'>) {
  return (
    <input
      data-slot="input"
      className={cn(
        // Below 16 px, iOS zooms the page when the field receives focus.
        'h-11 w-full min-w-0 rounded-lg border border-input bg-card px-3 text-base placeholder:text-muted-foreground read-only:border-border read-only:bg-muted aria-invalid:border-destructive aria-invalid:ring-1 aria-invalid:ring-destructive aria-invalid:ring-inset',
        className,
      )}
      {...props}
    />
  );
}

export { Input };
