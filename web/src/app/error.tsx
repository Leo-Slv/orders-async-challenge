'use client';

import { useEffect } from 'react';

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
    <ErrorState
      title="Algo deu errado"
      message="Não foi possível mostrar esta página."
      onRetry={() => retry()}
    />
  );
}
