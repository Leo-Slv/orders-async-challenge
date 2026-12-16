import { Brand } from '@/components/brand';
import { env } from '@/lib/env';

export function SiteHeader() {
  return (
    <header className="flex h-16 items-center justify-between gap-4 border-b bg-background px-4 sm:px-8 xl:sticky xl:top-0 xl:z-40">
      <Brand />
      <a
        href={`${env.apiUrl}/scalar`}
        className="text-sm font-medium text-primary underline underline-offset-4 hover:text-primary-hover"
      >
        Documentação da API
      </a>
    </header>
  );
}
