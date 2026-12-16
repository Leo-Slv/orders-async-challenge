'use client';

import { useEffect } from 'react';

import { PageMain } from '@/components/page-main';
import { ErrorState } from '@/features/errors/components/error-state';

export default function PageError({
  error,
  retry,
}: {
  error: unknown;
  retry: () => void;
}) {
  useEffect(() => {
    console.error(error);
  }, [error]);

  return (
    <PageMain>
      <ErrorState
        title="Algo deu errado"
        message="Não foi possível mostrar esta página."
        onRetry={() => retry()}
      />
    </PageMain>
  );
}
