import { env } from '@/lib/env';

export default function HomePage() {
  return (
    <main className="mx-auto flex min-h-dvh max-w-2xl flex-col items-start justify-center gap-6 px-6 py-16">
      <h1 className="text-4xl font-semibold tracking-tight">OrderFlow</h1>
      <p className="text-lg text-muted-foreground">
        Sistema de gestão de pedidos com processamento assíncrono.
      </p>
      <a
        href={`${env.apiUrl}/scalar`}
        className="rounded-md bg-primary px-4 py-2 font-medium text-primary-foreground hover:bg-primary-hover"
      >
        Documentação da API
      </a>
    </main>
  );
}
