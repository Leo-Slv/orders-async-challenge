import type { ComponentProps } from 'react';

import { cn } from '@/lib/utils';

function Badge({ className, ...props }: ComponentProps<'span'>) {
  return (
    <span
      data-slot="badge"
      className={cn(
        'inline-flex h-7 w-fit shrink-0 items-center justify-center gap-1.5 rounded-full px-3 text-[0.8125rem] font-semibold whitespace-nowrap [&>svg]:size-3.5',
        className,
      )}
      {...props}
    />
  );
}

export { Badge };
