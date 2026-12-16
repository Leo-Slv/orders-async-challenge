'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';

import { TextField } from '@/components/text-field';

import { register } from '../api/auth';
import { registerSchema, type RegisterValues } from '../schemas/credentials';
import { AuthForm } from './auth-form';
import { PasswordField } from './password-field';

export function RegisterForm() {
  const form = useForm<RegisterValues>({
    resolver: zodResolver(registerSchema),
    defaultValues: { name: '', email: '', password: '' },
  });
  const { errors, isSubmitting } = form.formState;

  return (
    <AuthForm
      form={form}
      submitLabel="Criar conta"
      pendingLabel="Criando conta…"
      send={register}
    >
      <TextField
        id="name"
        label="Nome"
        autoComplete="name"
        error={errors.name?.message}
        readOnly={isSubmitting}
        {...form.register('name')}
      />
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
        autoComplete="new-password"
        hint="Use pelo menos 8 caracteres."
        error={errors.password?.message}
        readOnly={isSubmitting}
        {...form.register('password')}
      />
    </AuthForm>
  );
}
