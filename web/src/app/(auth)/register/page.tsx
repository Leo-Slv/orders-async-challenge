import type { Metadata } from 'next';

import { AuthScreen } from '@/features/auth/components/auth-screen';
import { RegisterForm } from '@/features/auth/components/register-form';
import { routes } from '@/lib/routes';

export const metadata: Metadata = { title: 'Criar conta' };

export default function RegisterPage() {
  return (
    <AuthScreen
      title="Criar conta"
      description="Preencha os dados abaixo. Todos os campos são obrigatórios."
      headline="Crie sua conta em um minuto."
      presentation={
        <p className="text-lg/7 text-muted-foreground">
          Sem confirmação por e-mail: depois de criar a conta, você já entra e
          acompanha seus pedidos.
        </p>
      }
      other={{
        question: 'Já tem conta?',
        label: 'Entrar',
        href: routes.login,
      }}
    >
      <RegisterForm />
    </AuthScreen>
  );
}
