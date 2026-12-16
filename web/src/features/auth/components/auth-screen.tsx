import Link from 'next/link';
import type { ReactNode } from 'react';

import { Brand } from '@/components/brand';

interface AuthScreenProps {
  title: string;
  description: string;
  /** The presentation beside the form, only when there is room for both. */
  headline: string;
  presentation: ReactNode;
  other: { question: string; label: string; href: string };
  children: ReactNode;
}

export function AuthScreen({
  title,
  description,
  headline,
  presentation,
  other,
  children,
}: AuthScreenProps) {
  return (
    <div className="grid min-h-dvh lg:grid-cols-2">
      <aside
        aria-label="Apresentação"
        className="hidden flex-col justify-between gap-12 bg-panel px-16 py-14 lg:flex"
      >
        <Brand className="text-2xl" />
        <div className="max-w-115 space-y-8">
          <p className="text-[2.75rem]/13 font-bold tracking-tight">
            {headline}
          </p>
          {presentation}
        </div>
        <p className="text-[0.8125rem] text-muted-foreground">
          Desafio técnico · .NET, RabbitMQ e Next.js
        </p>
      </aside>
      <main className="flex flex-col gap-12 px-4 py-6 sm:px-8 lg:items-center lg:justify-center lg:py-14">
        <Brand className="lg:hidden" />
        <div className="mx-auto w-full max-w-100 space-y-8">
          <div className="space-y-2">
            <h1 className="text-[2rem]/10 font-semibold tracking-tight">
              {title}
            </h1>
            <p className="text-muted-foreground">{description}</p>
          </div>
          {children}
          <p className="text-center text-[0.9375rem] text-muted-foreground">
            {other.question}{' '}
            <Link
              href={other.href}
              className="font-semibold text-primary underline underline-offset-4 hover:text-primary-hover"
            >
              {other.label}
            </Link>
          </p>
          <p className="text-center text-[0.8125rem] text-muted-foreground">
            Por enquanto, os pedidos são abertos: não é preciso entrar para
            vê-los.
          </p>
        </div>
      </main>
    </div>
  );
}
