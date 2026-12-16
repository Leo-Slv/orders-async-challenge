import Link from 'next/link';

import { routes } from '@/lib/routes';
import { cn } from '@/lib/utils';

export function Brand({ className }: { className?: string }) {
  return (
    <Link
      href={routes.orders}
      className={cn(
        'inline-flex w-fit items-center gap-2.5 text-[1.375rem] font-bold tracking-tight',
        className,
      )}
    >
      <span aria-hidden className="size-[1.2em] rounded-lg bg-primary" />
      OrderFlow
    </Link>
  );
}
