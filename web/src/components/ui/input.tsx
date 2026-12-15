import type { ComponentProps } from 'react';

import { cn } from '@/lib/utils';

function Input({ className, ...props }: ComponentProps<'input'>) {
  return (
    <input
      data-slot="input"
      className={cn(
        // Below 16 px, iOS zooms the page when the field receives focus.
        'h-10 w-full min-w-0 rounded-md border border-input bg-card px-3 py-1 text-base placeholder:text-muted-foreground aria-invalid:border-destructive md:text-sm',
        className,
      )}
      {...props}
    />
  );
}

export { Input };
