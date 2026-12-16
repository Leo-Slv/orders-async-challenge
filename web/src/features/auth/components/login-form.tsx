'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';

import { TextField } from '@/components/text-field';

import { login } from '../api/auth';
import { loginSchema, type LoginValues } from '../schemas/credentials';
import { AuthForm } from './auth-form';
import { PasswordField } from './password-field';

export function LoginForm() {
  const form = useForm<LoginValues>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: '', password: '' },
  });
  const { errors, isSubmitting } = form.formState;

  return (
    <AuthForm
      form={form}
      submitLabel="Entrar"
      pendingLabel="Entrando…"
      send={login}
    >
      <TextField
        id="email"
        label="E-mail"
        type="email"
        autoComplete="email"
        placeholder="voce@empresa.com"
        error={errors.email?.message}
        readOnly={isSubmitting}
        {...form.register('email')}
      />
      <PasswordField
        id="password"
        label="Senha"
        autoComplete="current-password"
        error={errors.password?.message}
        readOnly={isSubmitting}
        {...form.register('password')}
      />
    </AuthForm>
  );
}
