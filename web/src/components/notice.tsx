import { cva, type VariantProps } from 'class-variance-authority';
import type { ComponentProps } from 'react';

import { cn } from '@/lib/utils';

export const noticeVariants = cva(
  'rounded-lg border border-current px-3.5 py-2.5 text-sm wrap-anywhere',
  {
    variants: {
      variant: {
        success: 'bg-success text-success-foreground',
        warning: 'bg-warning text-warning-foreground',
        error: 'bg-destructive-surface text-destructive',
      },
    },
  },
);

export function Notice({
  className,
  variant,
  ...props
}: ComponentProps<'p'> &
  Required<Pick<VariantProps<typeof noticeVariants>, 'variant'>>) {
  return (
    <p className={cn(noticeVariants({ variant, className }))} {...props} />
  );
}
