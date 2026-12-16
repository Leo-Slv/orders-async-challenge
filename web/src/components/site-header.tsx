import type { ReactNode } from 'react';

import { Brand } from '@/components/brand';
import { env } from '@/lib/env';

/** @param children Who is in, after the links. */
export function SiteHeader({ children }: { children?: ReactNode }) {
  return (
    <header className="relative flex h-16 items-center justify-between gap-4 border-b bg-background px-4 sm:px-8 xl:sticky xl:top-0 xl:z-40">
      <Brand className="shrink-0" />
      <div className="flex min-w-0 items-center gap-4 sm:gap-6">
        <a
          href={`${env.apiUrl}/scalar`}
          className="shrink-0 text-sm font-medium text-primary underline underline-offset-4 hover:text-primary-hover"
        >
          <span className="max-sm:sr-only">Documentação da</span> API
        </a>
        {children}
      </div>
    </header>
  );
}
