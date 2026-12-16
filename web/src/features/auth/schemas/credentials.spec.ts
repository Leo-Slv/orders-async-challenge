import { expect, it } from 'vitest';

import { loginSchema, registerSchema } from './credentials';

const valid = { name: 'Maria', email: 'a@b.com', password: '12345678' };
const errorsOf = (changes: Partial<typeof valid>) =>
  registerSchema
    .safeParse({ ...valid, ...changes })
    .error?.issues.map((issue) => issue.message);

it.each([
  [{ name: '  ' }, 'O nome não pode ficar em branco.'],
  [{ email: ' ' }, 'O e-mail não pode ficar em branco.'],
  [{ email: 'voce@' }, 'Informe um e-mail válido, como voce@empresa.com.'],
  [{ password: '' }, 'A senha não pode ficar em branco.'],
  [{ password: '1234567' }, 'A senha deve ter pelo menos 8 caracteres.'],
  [{ password: '😀'.repeat(7) }, 'A senha deve ter pelo menos 8 caracteres.'],
])('refuses %j with a single message', (changes, message) => {
  expect(errorsOf(changes)).toEqual([message]);
});

it('trims the name and the e-mail, never the password', () => {
  expect(
    registerSchema.parse({
      name: ' Maria ',
      email: ' a@b.com ',
      password: '        ',
    }),
  ).toEqual({ name: 'Maria', email: 'a@b.com', password: '        ' });
});

it('does not tell the minimum length at the login', () => {
  expect(
    loginSchema.safeParse({ email: 'a@b.com', password: '1' }).success,
  ).toBe(true);
});
