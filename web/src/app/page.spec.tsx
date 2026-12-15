import { render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

describe('HomePage', () => {
  beforeEach(async () => {
    vi.resetModules();
    vi.stubEnv('NEXT_PUBLIC_API_URL', 'http://localhost:9090');
    const { default: HomePage } = await import('./page');
    render(<HomePage />);
  });

  it('shows the system name as the main heading', () => {
    expect(
      screen.getByRole('heading', { level: 1, name: 'OrderFlow' }),
    ).toBeInTheDocument();
  });

  it('links to the API documentation at the configured URL', () => {
    expect(
      screen.getByRole('link', { name: 'Documentação da API' }),
    ).toHaveAttribute('href', 'http://localhost:9090/scalar');
  });
});
