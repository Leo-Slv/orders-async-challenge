import { expect, it } from 'vitest';

import { ApiError } from '@/lib/http/api-error';

import { getErrorMessage } from './error-message';

it('chooses the message by the code', () => {
  expect(getErrorMessage(new ApiError({ status: null, code: 'timeout' }))).toBe(
    'A API demorou demais para responder.',
  );
});

it.each([
  new ApiError({ status: 418, code: 'unknown_code' }),
  new Error('SELECT * FROM orders'),
])('hides the details of an unknown failure: %s', (error) => {
  expect(getErrorMessage(error)).toBe('Ocorreu um erro inesperado.');
});
