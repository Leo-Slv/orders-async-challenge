import { z } from 'zod';

import { parseAmount } from '../lib/amount';

const MAX_TEXT_LENGTH = 200;

/** The same rules as the API, which checks everything again. */
export const createOrderSchema = z.object({
  customer: textField('cliente'),
  product: textField('produto'),
  amount: z.string().transform((text, context) => {
    const amount = parseAmount(text);
    if (amount.ok) {
      return Number(amount.value);
    }

    context.addIssue({ code: 'custom', message: amount.error });
    return z.NEVER;
  }),
});

export type CreateOrderFormValues = z.input<typeof createOrderSchema>;
export type CreateOrderRequest = z.output<typeof createOrderSchema>;

function textField(label: string) {
  return z
    .string()
    .trim()
    .superRefine((text, context) => {
      const message = checkText(text, label);
      if (message) {
        context.addIssue({ code: 'custom', message });
      }
    });
}

function checkText(text: string, label: string): string | null {
  if (text === '') {
    return `O ${label} não pode ficar em branco.`;
  }

  // Spreading counts code points, as the API does: an emoji is one character, not two.
  if ([...text].length > MAX_TEXT_LENGTH) {
    return `O ${label} deve ter no máximo ${MAX_TEXT_LENGTH} caracteres.`;
  }

  return /\p{Cc}/u.test(text)
    ? `O ${label} não pode ter caracteres de controle.`
    : null;
}
