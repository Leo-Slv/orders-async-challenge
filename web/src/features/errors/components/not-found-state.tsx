import Link from 'next/link';
import type { Ref } from 'react';

import { buttonVariants } from '@/components/ui/button';
import { routes } from '@/lib/routes';

interface NotFoundStateProps {
  title: string;
  message: string;
  headingRef?: Ref<HTMLHeadingElement>;
}

export function NotFoundState({
  title,
  message,
  headingRef,
}: NotFoundStateProps) {
  return (
    <div className="flex flex-col items-center gap-4 py-16 text-center">
      <h1
        ref={headingRef}
        tabIndex={-1}
        className="text-[2rem]/10 font-semibold tracking-tight"
      >
        {title}
      </h1>
      <p className="text-muted-foreground">{message}</p>
      <Link href={routes.orders} className={buttonVariants()}>
        Ver todos os pedidos
      </Link>
    </div>
  );
}
