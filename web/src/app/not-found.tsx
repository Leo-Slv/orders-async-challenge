import { NotFoundState } from '@/features/errors/components/not-found-state';

export default function NotFound() {
  return (
    <NotFoundState
      title="Página não encontrada"
      message="O endereço acessado não existe."
    />
  );
}
