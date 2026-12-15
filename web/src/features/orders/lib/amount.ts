export type ParsedAmount =
  { ok: true; value: string } | { ok: false; error: string };

// A thousands group never starts with zero, so that "0.123" is not read as 123.
const BRAZILIAN = /^(\d+|[1-9]\d{0,2}(?:\.\d{3})+)(?:,(\d{1,2}))?$/;
const DOT_AS_DECIMAL = /^(\d+)\.(\d{1,2})$/;
const TOO_MANY_DECIMALS = /^(?:[\d.]*\d,|\d+\.)\d{3,}$/;

/** The limit of 999,999,999.99 is the largest amount with this many digits before the decimals. */
const MAX_INTEGER_DIGITS = 9;

/**
 * Reads what the user typed as a decimal text, such as "1234.50". It stays as text so that nothing is
 * rounded; within the limit, converting the result to a number is exact.
 */
export function parseAmount(input: string): ParsedAmount {
  const text = input.trim();
  if (text === '') {
    return invalid('Informe o valor.');
  }

  const match = BRAZILIAN.exec(text) ?? DOT_AS_DECIMAL.exec(text);
  if (!match) {
    return invalid(
      TOO_MANY_DECIMALS.test(text)
        ? 'O valor deve ter no máximo duas casas decimais.'
        : 'Informe um valor como 1.234,56.',
    );
  }

  const integer = (match[1] ?? '').replaceAll('.', '').replace(/^0+(?=\d)/, '');
  const decimals = (match[2] ?? '').padEnd(2, '0');

  if (integer === '0' && decimals === '00') {
    return invalid('O valor deve ser maior que zero.');
  }

  if (integer.length > MAX_INTEGER_DIGITS) {
    return invalid('O valor deve ser de no máximo 999.999.999,99.');
  }

  return { ok: true, value: `${integer}.${decimals}` };
}

/** Rewrites a valid amount in full, as in "1.234,00", and leaves anything else as it was typed. */
export function normalizeAmountInput(input: string): string {
  const amount = parseAmount(input);
  if (!amount.ok) {
    return input;
  }

  const [integer = '', decimals = ''] = amount.value.split('.');

  return `${integer.replace(/\B(?=(?:\d{3})+$)/g, '.')},${decimals}`;
}

function invalid(error: string): ParsedAmount {
  return { ok: false, error };
}
