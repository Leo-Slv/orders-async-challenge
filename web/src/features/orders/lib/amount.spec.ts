import { describe, expect, it } from 'vitest';

import { normalizeAmountInput, parseAmount } from './amount';

describe('amount', () => {
  it.each([
    ['199,9', '199.90', '199,90'],
    ['199.90', '199.90', '199,90'],
    ['199.9', '199.90', '199,90'],
    ['1.234', '1234.00', '1.234,00'],
    ['1.234,00', '1234.00', '1.234,00'],
    ['1234', '1234.00', '1.234,00'],
    ['1234,5', '1234.50', '1.234,50'],
    ['1.234.567,89', '1234567.89', '1.234.567,89'],
    [' 10 ', '10.00', '10,00'],
    ['007', '7.00', '7,00'],
    ['0,01', '0.01', '0,01'],
    ['999.999.999,99', '999999999.99', '999.999.999,99'],
  ])('reads %j as %s and shows it as %s', (input, value, shown) => {
    expect(parseAmount(input)).toEqual({ ok: true, value });
    expect(normalizeAmountInput(input)).toBe(shown);
    // What was rewritten has to mean the same.
    expect(parseAmount(shown)).toEqual({ ok: true, value });
  });

  it.each([
    ['', 'Informe o valor.'],
    ['1,234', 'O valor deve ter no máximo duas casas decimais.'],
    ['0.123', 'O valor deve ter no máximo duas casas decimais.'],
    ['1234.567', 'O valor deve ter no máximo duas casas decimais.'],
    ['12.34,5', 'Informe um valor como 1.234,56.'],
    ['1,234.56', 'Informe um valor como 1.234,56.'],
    ['1.23.456', 'Informe um valor como 1.234,56.'],
    ['1,', 'Informe um valor como 1.234,56.'],
    [',5', 'Informe um valor como 1.234,56.'],
    ['-5', 'Informe um valor como 1.234,56.'],
    ['1e3', 'Informe um valor como 1.234,56.'],
    ['abc', 'Informe um valor como 1.234,56.'],
    ['0', 'O valor deve ser maior que zero.'],
    ['0,00', 'O valor deve ser maior que zero.'],
    ['1.000.000.000', 'O valor deve ser de no máximo 999.999.999,99.'],
  ])('refuses %j and keeps it as typed', (input, error) => {
    expect(parseAmount(input)).toEqual({ ok: false, error });
    expect(normalizeAmountInput(input)).toBe(input);
  });

  it('is exact at the limit when sent as JSON', () => {
    const amount = parseAmount('999.999.999,99');

    expect(JSON.stringify(amount.ok && Number(amount.value))).toBe(
      '999999999.99',
    );
  });
});
