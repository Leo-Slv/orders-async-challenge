import { z } from 'zod';

const MIN_PASSWORD_LENGTH = 8;
const email = z.email();

const emailField = z
  .string()
  .trim()
  .superRefine((text, context) => {
    if (text === '') {
      context.addIssue({
        code: 'custom',
        message: 'O e-mail não pode ficar em branco.',
      });
    } else if (!email.safeParse(text).success) {
      context.addIssue({
        code: 'custom',
        message: 'Informe um e-mail válido, como voce@empresa.com.',
      });
    }
  });

// Not trimmed: spaces are part of a password.
const passwordField = z.string().min(1, 'A senha não pode ficar em branco.');

/** Says nothing about the length, which is a rule for new passwords. */
export const loginSchema = z.object({
  email: emailField,
  password: passwordField,
});

export const registerSchema = z.object({
  name: z.string().trim().min(1, 'O nome não pode ficar em branco.'),
  email: emailField,
  password: passwordField.refine(
    // Spreading counts code points: an emoji is one character, not two.
    (text) => text === '' || [...text].length >= MIN_PASSWORD_LENGTH,
    `A senha deve ter pelo menos ${MIN_PASSWORD_LENGTH} caracteres.`,
  ),
});

export type LoginValues = z.output<typeof loginSchema>;
export type RegisterValues = z.output<typeof registerSchema>;
