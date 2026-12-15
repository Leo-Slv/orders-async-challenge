import { QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import type { ReactElement, ReactNode } from 'react';

import { createQueryClient } from '@/lib/query/query-client';

export function createWrapper() {
  const client = createQueryClient();

  return function Wrapper({ children }: { children: ReactNode }) {
    return (
      <QueryClientProvider client={client}>{children}</QueryClientProvider>
    );
  };
}

/** Uses the same QueryClient settings as the application. */
export function renderWithQuery(element: ReactElement) {
  return render(element, { wrapper: createWrapper() });
}
