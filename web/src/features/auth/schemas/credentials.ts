import { z } from 'zod';

const MAX_NAME_LENGTH = 100;
const MAX_EMAIL_LENGTH = 254;
const MIN_PASSWORD_LENGTH = 8;
const MAX_PASSWORD_LENGTH = 128;
const email = z.email();

// Spreading counts code points, as the API does: an emoji is one character, not two.
const lengthOf = (text: string) => [...text].length;

const emailField = z
  .string()
  .trim()
  .superRefine((text, context) => {
    if (text === '') {
      context.addIssue({
        code: 'custom',
        message: 'O e-mail não pode ficar em branco.',
      });
    } else if (lengthOf(text) > MAX_EMAIL_LENGTH) {
      context.addIssue({
        code: 'custom',
        message: `O e-mail deve ter no máximo ${MAX_EMAIL_LENGTH} caracteres.`,
      });
    } else if (!email.safeParse(text).success) {
      context.addIssue({
        code: 'custom',
        message: 'Informe um e-mail válido, como voce@empresa.com.',
      });
    }
  });

// Not trimmed: spaces are part of a password.
const passwordField = z
  .string()
  .min(1, 'A senha não pode ficar em branco.')
  .refine(
    (text) => lengthOf(text) <= MAX_PASSWORD_LENGTH,
    `A senha deve ter no máximo ${MAX_PASSWORD_LENGTH} caracteres.`,
  );

/** Says nothing about the minimum length, which is a rule for new passwords. */
export const loginSchema = z.object({
  email: emailField,
  password: passwordField,
});

export const registerSchema = z.object({
  name: z
    .string()
    .trim()
    .min(1, 'O nome não pode ficar em branco.')
    .refine(
      (text) => lengthOf(text) <= MAX_NAME_LENGTH,
      `O nome deve ter no máximo ${MAX_NAME_LENGTH} caracteres.`,
    ),
  email: emailField,
  password: passwordField.refine(
    (text) => text === '' || lengthOf(text) >= MIN_PASSWORD_LENGTH,
    `A senha deve ter pelo menos ${MIN_PASSWORD_LENGTH} caracteres.`,
  ),
});

export type LoginValues = z.output<typeof loginSchema>;
export type RegisterValues = z.output<typeof registerSchema>;
