import { describe, expect, it } from 'vitest';

import { ApiError, isTransient, wasRefused } from './api-error';

describe.each([
  // status, code, refused, transient
  [400, 'validation_error', true, false],
  [404, 'order_not_found', true, false],
  [500, 'internal_error', false, true],
  [502, 'invalid_response', false, true],
  [201, 'invalid_response', false, false],
  [null, 'network_error', false, true],
  [null, 'timeout', false, true],
])('status %s with code %s', (status, code, refused, transient) => {
  const error = new ApiError({ status, code });

  it(`${refused ? 'was' : 'may not have been'} refused`, () => {
    expect(wasRefused(error)).toBe(refused);
  });

  it(`is ${transient ? '' : 'not '}transient`, () => {
    expect(isTransient(error)).toBe(transient);
  });
});
