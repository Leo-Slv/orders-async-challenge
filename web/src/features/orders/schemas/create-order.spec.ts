import { describe, expect, it } from 'vitest';

import { createOrderSchema } from './create-order';

const valid = { customer: 'Maria Silva', product: 'Teclado', amount: '199,90' };

function errorsOf(values: Partial<typeof valid>) {
  const result = createOrderSchema.safeParse({ ...valid, ...values });

  return result.error?.issues.map((issue) => [issue.path[0], issue.message]);
}

describe('createOrderSchema', () => {
  it('trims the texts and converts the amount to a number', () => {
    expect(
      createOrderSchema.parse({
        customer: '  Maria Silva ',
        product: '\tTeclado\n',
        amount: ' 1.234,5 ',
      }),
    ).toEqual({ customer: 'Maria Silva', product: 'Teclado', amount: 1234.5 });
  });

  it.each(['', '   '])('refuses a blank text: %j', (customer) => {
    expect(errorsOf({ customer })).toEqual([
      ['customer', 'O cliente não pode ficar em branco.'],
    ]);
  });

  it('counts up to 200 characters without the spaces around them', () => {
    expect(errorsOf({ product: `  ${'a'.repeat(200)}  ` })).toBeUndefined();
    expect(errorsOf({ product: 'a'.repeat(201) })).toEqual([
      ['product', 'O produto deve ter no máximo 200 caracteres.'],
    ]);
  });

  it('counts an emoji as one character', () => {
    expect(errorsOf({ customer: '😀'.repeat(200) })).toBeUndefined();
    expect(errorsOf({ customer: '😀'.repeat(201) })).toHaveLength(1);
  });

  it.each(['a\tb', 'a\u0000b', 'a\u0085b'])(
    'refuses control characters: %j',
    (customer) => {
      expect(errorsOf({ customer })).toEqual([
        ['customer', 'O cliente não pode ter caracteres de controle.'],
      ]);
    },
  );

  it('reports every invalid field at once', () => {
    expect(errorsOf({ customer: '', product: '', amount: '' })).toEqual([
      ['customer', 'O cliente não pode ficar em branco.'],
      ['product', 'O produto não pode ficar em branco.'],
      ['amount', 'Informe o valor.'],
    ]);
  });
});
