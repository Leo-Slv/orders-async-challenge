export const routes = {
  orders: '/',
  order: (id: string) => `/orders/${id}`,
  login: '/login',
  register: '/register',
};

const NEXT = 'next';
const ORDER_PATH = /^\/orders\/[\w-]+$/;

/** The login that goes back to the page afterwards. */
export function loginFrom(path: string): string {
  return ORDER_PATH.test(path)
    ? `${routes.login}?${NEXT}=${encodeURIComponent(path)}`
    : routes.login;
}

/** Where to go after the login. Anyone can write the address, so it only leads to the pages of the orders. */
export function pageAfterLogin(search: string): string {
  const next = new URLSearchParams(search).get(NEXT) ?? '';

  return ORDER_PATH.test(next) ? next : routes.orders;
}
