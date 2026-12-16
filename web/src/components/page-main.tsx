import type { ReactNode } from 'react';

export function PageMain({ children }: { children: ReactNode }) {
  return <main className="min-w-0 flex-1 px-4 py-6 sm:p-8">{children}</main>;
}
