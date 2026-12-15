import Link from 'next/link';

import { env } from '@/lib/env';
import { routes } from '@/lib/routes';

export function SiteHeader() {
  return (
    <header className="border-b bg-card">
      <div className="mx-auto flex h-14 max-w-6xl items-center justify-between gap-4 px-4">
        <Link
          href={routes.orders}
          className="text-lg font-semibold tracking-tight"
        >
          OrderFlow
        </Link>
        <a
          href={`${env.apiUrl}/scalar`}
          className="text-sm text-primary underline-offset-4 hover:underline"
        >
          Documentação da API
        </a>
      </div>
    </header>
  );
}
