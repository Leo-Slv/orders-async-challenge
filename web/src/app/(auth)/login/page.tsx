import type { Metadata } from 'next';

import { AuthScreen } from '@/features/auth/components/auth-screen';
import { LoginForm } from '@/features/auth/components/login-form';
import { StatusBadge } from '@/features/orders/components/status-badge';
import { routes } from '@/lib/routes';

export const metadata: Metadata = { title: 'Entrar' };

const STEPS = [
  { status: 'Pending', text: 'O pedido entra na fila' },
  { status: 'Processing', text: 'O worker assume o trabalho' },
  { status: 'Completed', text: 'A tela atualiza sozinha' },
] as const;

export default function LoginPage() {
  return (
    <AuthScreen
      title="Entrar"
      description="Use seu e-mail e sua senha para ver os pedidos."
      headline="Cada pedido, do início ao fim."
      presentation={
        <>
          <p className="text-lg/7 text-muted-foreground">
            Crie, acompanhe e finalize pedidos com atualização automática de
            status.
          </p>
          <ol className="space-y-3">
            {STEPS.map(({ status, text }) => (
              <li
                key={status}
                className="flex items-center gap-3 text-sm text-muted-foreground"
              >
                <StatusBadge status={status} />
                {text}
              </li>
            ))}
          </ol>
        </>
      }
      other={{
        question: 'Ainda não tem conta?',
        label: 'Criar conta',
        href: routes.register,
      }}
    >
      <LoginForm />
    </AuthScreen>
  );
}
