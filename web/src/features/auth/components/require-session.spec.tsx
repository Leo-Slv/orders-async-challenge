import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { sessionBody } from '@/test/session';

// Survives the modules, which each test loads again.
const router = vi.hoisted(() => ({ replace: vi.fn() }));
vi.mock('next/navigation', () => ({ useRouter: () => router }));

const CONTENT = 'Só para quem entrou';
let fetchMock: ReturnType<typeof stubFetch>;
let session: typeof import('@/lib/auth/session');

// The session belongs to the page, so each test loads everything again.
beforeEach(() => {
  vi.resetModules();

  vi.useFakeTimers();
  fetchMock = stubFetch();

  router.replace.mockReset();
  window.history.replaceState(null, '', '/orders/abc');
});

afterEach(() => {
  vi.useRealTimers();
});

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
const refused = (code: string, status = 401) =>
  jsonResponse({ code, status }, status);

async function renderPage() {
  session = await import('@/lib/auth/session');
  const { RequireSession } = await import('./require-session');
  const { UserMenu } = await import('./user-menu');
  render(
    <>
      <UserMenu />
      <RequireSession>
        <h1 tabIndex={-1}>{CONTENT}</h1>
      </RequireSession>
    </>,
  );
}

describe('loading the page', () => {
  it('waits for the session before showing anything', async () => {
    fetchMock.mockResolvedValue(jsonResponse(sessionBody()));
    await renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Carregando…');
    expect(screen.queryByText(CONTENT)).not.toBeInTheDocument();

    await advance(0);

    expect(screen.getByText(CONTENT)).toBeInTheDocument();
    expect(screen.getByText('Maria Silva')).toBeInTheDocument();
    expect(router.replace).not.toHaveBeenCalled();
  });

  it('goes to the login without a session, and remembers the page', async () => {
    fetchMock.mockResolvedValue(refused('session_expired'));
    await renderPage();
    await advance(0);

    expect(router.replace).toHaveBeenCalledWith('/login?next=%2Forders%2Fabc');
    expect(screen.queryByText(CONTENT)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Sair' })).toBeNull();
  });

  it('does not take a stopped API for a lost session', async () => {
    fetchMock.mockRejectedValue(networkFailure());
    await renderPage();
    await advance(0);
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Não foi possível conectar à API.',
    );

    act(() => screen.getByRole('button', { name: 'Tentar novamente' }).click());
    await advance(0);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.getByRole('alert')).toBeInTheDocument();

    fetchMock.mockResolvedValue(jsonResponse(sessionBody()));
    await advance(10_000);
    expect(screen.getByText(CONTENT)).toBeInTheDocument();
    expect(router.replace).not.toHaveBeenCalled();
  });

  it('moves the focus to the heading after a retry that works', async () => {
    fetchMock.mockRejectedValue(networkFailure());
    await renderPage();
    await advance(0);
    fetchMock.mockResolvedValue(jsonResponse(sessionBody()));
    const retry = screen.getByRole('button', { name: 'Tentar novamente' });
    retry.focus();
    act(() => retry.click());
    await advance(0);

    expect(screen.getByRole('heading', { name: CONTENT })).toHaveFocus();
  });
});

describe('end of the session', () => {
  beforeEach(async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse(sessionBody()));
    await renderPage();
    await advance(0);
  });

  it('takes an expired session to the login, which tells why', async () => {
    fetchMock.mockResolvedValue(refused('session_expired'));
    await act(() => session.renewAfter('first').catch(() => {}));

    expect(screen.queryByText(CONTENT)).not.toBeInTheDocument();
    expect(router.replace).toHaveBeenCalledWith('/login?next=%2Forders%2Fabc');

    const { LoginForm } = await import('./login-form');
    render(<LoginForm />);
    expect(
      screen.getByText('Sua sessão terminou. Entre de novo.'),
    ).toBeInTheDocument();
  });

  it('leaves only once, to a login without any notice or return', async () => {
    const answer = Promise.withResolvers<Response>();
    fetchMock.mockReturnValue(answer.promise);
    const button = screen.getByRole('button', { name: 'Sair' });
    act(() => button.click());
    act(() => button.click());
    expect(button).toHaveTextContent('Saindo…');
    answer.resolve(new Response(null, { status: 204 }));
    await advance(0);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(router.replace.mock.calls).toEqual([['/login']]);
    expect(screen.queryByText(CONTENT)).not.toBeInTheDocument();

    const { LoginForm } = await import('./login-form');
    render(<LoginForm />);
    expect(screen.queryByText(/Sua sessão terminou/)).not.toBeInTheDocument();
  });

  it('does not pretend to have left when the API does not answer', async () => {
    fetchMock.mockRejectedValue(networkFailure());
    act(() => screen.getByRole('button', { name: 'Sair' }).click());
    await advance(0);

    expect(screen.getByRole('alert')).toHaveTextContent(
      'Não foi possível sair: você continua na sua conta.',
    );
    expect(screen.getByText(CONTENT)).toBeInTheDocument();
    expect(router.replace).not.toHaveBeenCalled();

    act(() => screen.getByRole('button', { name: 'Fechar' }).click());
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sair' })).toHaveFocus();
  });
});
