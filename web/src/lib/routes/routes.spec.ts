import { expect, it } from 'vitest';

import { loginFrom, pageAfterLogin } from '.';

it.each([
  ['/', '/login'],
  ['/orders/0193c8f2-7a1e', '/login?next=%2Forders%2F0193c8f2-7a1e'],
  ['/orders/a%2Fb', '/login'],
])('asks for the login from %s at %s', (path, address) => {
  expect(loginFrom(path)).toBe(address);
});

it('goes back to the order', () => {
  const { search } = new URL(loginFrom('/orders/abc'), 'http://localhost');

  expect(pageAfterLogin(search)).toBe('/orders/abc');
});

it.each([
  '',
  '?next=',
  '?next=/login',
  '?next=//example.com',
  '?next=/%5Cexample.com',
  '?next=/%09/example.com',
  '?next=/orders/../../example.com',
  '?next=/orders/abc%0A',
  '?next=https://example.com/orders/abc',
  '?next=javascript:alert(1)',
])('never leaves the pages of the orders: %s', (search) => {
  expect(pageAfterLogin(search)).toBe('/');
});
