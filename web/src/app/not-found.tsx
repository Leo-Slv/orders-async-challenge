import { PageMain } from '@/components/page-main';
import { SiteHeader } from '@/components/site-header';
import { NotFoundState } from '@/features/errors/components/not-found-state';

export default function NotFound() {
  return (
    <>
      <SiteHeader />
      <PageMain>
        <NotFoundState
          title="Página não encontrada"
          message="O endereço acessado não existe."
        />
      </PageMain>
    </>
  );
}
