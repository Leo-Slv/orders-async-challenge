import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { IDLE_POLLING_MS } from '@/lib/constants/polling';
import { readGolden } from '@/test/goldens';
import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { renderWithQuery } from '@/test/render';

import { AskAssistant } from './ask-assistant';

let fetchMock: ReturnType<typeof stubFetch>;
let answerAvailability: () => Promise<Response>;
let answerQuestion: (signal: AbortSignal) => Promise<Response>;

beforeEach(() => {
  answerAvailability = () => Promise.resolve(jsonResponse({ available: true }));
  answerQuestion = () =>
    Promise.resolve(jsonResponse(readGolden('Assistant_answer')));
  fetchMock = stubFetch();
  fetchMock.mockImplementation((_, init) =>
    init?.method === 'POST'
      ? answerQuestion(init.signal!)
      : answerAvailability(),
  );
});

const opener = () =>
  screen.queryByRole('button', { name: 'Perguntar sobre os pedidos' });
const question = () => screen.getByLabelText('Pergunta');
const submit = () => screen.getByRole('button', { name: 'Perguntar' });
const questions = () =>
  fetchMock.mock.calls
    .filter(([, init]) => init?.method === 'POST')
    .map(([, init]) => JSON.parse(String(init?.body)) as unknown);

async function openDialog() {
  const user = userEvent.setup();
  renderWithQuery(<AskAssistant />);
  await user.click(
    await screen.findByRole('button', { name: 'Perguntar sobre os pedidos' }),
  );

  return user;
}

const problem = (status: number, code: string) => () =>
  Promise.resolve(jsonResponse({ status, code }, status));

describe('availability', () => {
  it('shows nothing when the assistant is turned off', async () => {
    answerAvailability = () =>
      Promise.resolve(jsonResponse({ available: false }));
    const { container } = renderWithQuery(<AskAssistant />);

    await waitFor(() => expect(fetchMock).toHaveBeenCalledOnce());
    await act(async () => {});
    expect(container).toBeEmptyDOMElement();
  });

  it('shows nothing while it is unknown, and asks again until it is known', async () => {
    vi.useFakeTimers();
    try {
      answerAvailability = () => Promise.reject(networkFailure());
      const { container } = renderWithQuery(<AskAssistant />);
      await act(() => vi.advanceTimersByTimeAsync(100));
      expect(container).toBeEmptyDOMElement();

      answerAvailability = () =>
        Promise.resolve(jsonResponse({ available: true }));
      await act(() => vi.advanceTimersByTimeAsync(IDLE_POLLING_MS));
      expect(opener()).toBeInTheDocument();

      const calls = fetchMock.mock.calls.length;
      await act(() => vi.advanceTimersByTimeAsync(IDLE_POLLING_MS * 3));
      expect(fetchMock).toHaveBeenCalledTimes(calls);
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('questions', () => {
  it('fills the field with an example, sends it and shows the answer with the data', async () => {
    const user = await openDialog();
    await user.click(
      screen.getByRole('button', { name: 'Quantos pedidos temos hoje?' }),
    );
    expect(question()).toHaveFocus();
    expect(question()).toHaveValue('Quantos pedidos temos hoje?');
    expect(questions()).toHaveLength(0);

    await user.keyboard('{Enter}');

    expect(
      await screen.findByText('Resposta escrita pelo modelo.'),
    ).toBeInTheDocument();
    expect(questions()).toEqual([{ question: 'Quantos pedidos temos hoje?' }]);
    const data = screen.getByRole('region', { name: 'Dados consultados' });
    expect(data).toHaveTextContent('Pedidos criados hoje2');
    expect(data).toHaveTextContent('5,25 s');
    expect(data).toHaveTextContent(/R\$\s199,90/);
  });

  it('shows only the text when no query answers the question', async () => {
    answerQuestion = () =>
      Promise.resolve(jsonResponse(readGolden('Assistant_out_of_scope')));
    const user = await openDialog();
    await user.type(question(), 'Vai chover?{Enter}');

    expect(
      await screen.findByText(/^Não consigo responder a essa pergunta/),
    ).toBeInTheDocument();
    expect(screen.queryByText('Dados consultados')).not.toBeInTheDocument();
  });

  it('shows the markup of an answer as text', async () => {
    const answer = '<img src="x" alt="injected"> **2** pedidos';
    answerQuestion = () => Promise.resolve(jsonResponse({ answer, data: [] }));
    const user = await openDialog();
    await user.type(question(), 'Quantos?{Enter}');

    expect(await screen.findByText(answer)).toBeInTheDocument();
    expect(screen.queryByAltText('injected')).not.toBeInTheDocument();
  });

  it('sends nothing while the question is invalid', async () => {
    const user = await openDialog();
    await user.click(submit());

    await waitFor(() => expect(question()).toBeInvalid());
    expect(question()).toHaveAccessibleDescription(
      'A pergunta não pode ficar em branco.',
    );
    expect(questions()).toHaveLength(0);
  });

  it('sends a question only once while it waits, and keeps the focus', async () => {
    const { promise, resolve } = Promise.withResolvers<Response>();
    answerQuestion = () => promise;
    const user = await openDialog();
    await user.type(question(), 'Quantos?');
    await user.dblClick(submit());

    expect(await screen.findByText('Consultando os pedidos…')).toBeVisible();
    await user.click(submit());
    expect(submit()).toHaveAttribute('aria-disabled', 'true');
    expect(submit()).toHaveFocus();
    expect(question()).toHaveAttribute('readonly');
    expect(questions()).toHaveLength(1);

    resolve(jsonResponse(readGolden('Assistant_answer')));
    expect(
      await screen.findByText('Resposta escrita pelo modelo.'),
    ).toBeVisible();
  });

  it.each([
    [502, 'assistant_failed', /não conseguiu responder/],
    [504, 'assistant_timeout', /demorou demais/],
    [429, 'assistant_rate_limited', /Aguarde um minuto/],
    [503, 'assistant_unavailable', /foi desativado/],
  ])('explains a %s and keeps the question', async (status, code, message) => {
    answerQuestion = problem(status, code);
    const user = await openDialog();
    await user.type(question(), 'Quantos?{Enter}');

    expect(await screen.findByRole('alert')).toHaveTextContent(message);
    expect(question()).toHaveValue('Quantos?');
    expect(questions()).toHaveLength(1);
  });

  it('shows the error of the field given by the API', async () => {
    answerQuestion = () =>
      Promise.resolve(
        jsonResponse(
          { code: 'validation_error', errors: { question: ['Muito longa.'] } },
          400,
        ),
      );
    const user = await openDialog();
    await user.type(question(), 'Quantos?{Enter}');

    await waitFor(() =>
      expect(question()).toHaveAccessibleDescription('Muito longa.'),
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('cancels the question when closing, without reporting a failure', async () => {
    let sent: AbortSignal | undefined;
    answerQuestion = (signal) => {
      sent = signal;
      return new Promise((_, reject) =>
        signal.addEventListener('abort', () =>
          reject(signal.reason as DOMException),
        ),
      );
    };
    const user = await openDialog();
    await user.type(question(), 'Quantos?{Enter}');
    await waitFor(() => expect(sent).toBeDefined());

    await user.click(screen.getByRole('button', { name: 'Fechar' }));

    expect(sent?.aborted).toBe(true);
    expect(opener()).toHaveFocus();
    await user.click(opener()!);
    expect(question()).toHaveValue('Quantos?');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(
      screen.queryByText('Consultando os pedidos…'),
    ).not.toBeInTheDocument();
  });
});
