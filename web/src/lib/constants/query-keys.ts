export const queryKeys = {
  assistant: ['assistant'] as const,
  orders: {
    all: ['orders'] as const,
    list: ['orders', 'list'] as const,
    /** The API accepts an id in any case, and the address may have it in upper case. */
    detail: (id: string) => ['orders', 'detail', id.toLowerCase()] as const,
  },
};
