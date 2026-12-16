import { render, screen } from '@testing-library/react';
import { expect, it } from 'vitest';

import { SiteHeader } from './site-header';

it('links to the orders and to the API documentation at the configured URL', () => {
  render(<SiteHeader>Maria</SiteHeader>);

  expect(screen.getByRole('link', { name: 'OrderFlow' })).toHaveAttribute(
    'href',
    '/',
  );
  expect(
    screen.getByRole('link', { name: 'Documentação da API' }),
  ).toHaveAttribute('href', 'http://localhost:8080/scalar');
  expect(screen.getByText('Maria')).toBeInTheDocument();
});
