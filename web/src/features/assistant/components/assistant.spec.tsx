import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { IDLE_POLLING_MS } from '@/lib/constants/polling';
import { readGolden } from '@/test/goldens';
import { jsonResponse, networkFailure, stubFetch } from '@/test/http';
import { renderWithQuery } from '@/test/render';
import { stubViewport } from '@/test/viewport';

import { AssistantAction } from './assistant-action';
import { AssistantPanel } from './assistant-panel';
import { AssistantProvider } from './assistant-provider';

const assistant = (
  <AssistantProvider>
    <AssistantAction />
    <AssistantPanel />
  </AssistantProvider>
);

let viewport: ReturnType<typeof stubViewport>;
let fetchMock: ReturnType<typeof stubFetch>;
let answerAvailability: () => Promise<Response>;
let answerQuestion: (signal: AbortSignal) => Promise<Response>;

beforeEach(() => {
  viewport = stubViewport({ wide: true });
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

const panel = () =>
  screen.queryByRole('complementary', { name: 'Assistente de IA' });

async function showPanel() {
  const user = userEvent.setup();
  renderWithQuery(assistant);
  await screen.findByRole('complementary', { name: 'Assistente de IA' });

  return user;
}

async function openDrawer() {
  viewport.setWide(false);
  const user = userEvent.setup();
  renderWithQuery(assistant);
  await user.click(
    await screen.findByRole('button', { name: 'Perguntar sobre os pedidos' }),
  );

  return user;
}

/** Holds the answer until the request is cancelled, and tells its signal. */
function holdQuestion() {
  const sent: { signal?: AbortSignal } = {};
  answerQuestion = (signal) => {
    sent.signal = signal;
    return new Promise((_, reject) =>
      signal.addEventListener('abort', () =>
        reject(signal.reason as DOMException),
      ),
    );
  };

  return sent;
}

const problem = (status: number, code: string) => () =>
  Promise.resolve(jsonResponse({ status, code }, status));

describe('availability', () => {
  it('shows nothing when the assistant is turned off', async () => {
    answerAvailability = () =>
      Promise.resolve(jsonResponse({ available: false }));
    const { container } = renderWithQuery(assistant);

    await waitFor(() => expect(fetchMock).toHaveBeenCalledOnce());
    await act(async () => {});
    expect(container).toBeEmptyDOMElement();
  });

  it('shows nothing while it is unknown, and asks again until it is known', async () => {
    vi.useFakeTimers();
    try {
      answerAvailability = () => Promise.reject(networkFailure());
      const { container } = renderWithQuery(assistant);
      await act(() => vi.advanceTimersByTimeAsync(100));
      expect(container).toBeEmptyDOMElement();

      answerAvailability = () =>
        Promise.resolve(jsonResponse({ available: true }));
      await act(() => vi.advanceTimersByTimeAsync(IDLE_POLLING_MS));
      expect(panel()).toBeInTheDocument();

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
    const user = await showPanel();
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
    expect(
      screen.getByText('Quantos pedidos temos hoje?', { selector: 'p' }),
    ).toBeVisible();
    expect(question()).toHaveValue('');
    const data = screen.getByRole('region', { name: 'Dados consultados' });
    expect(data).toHaveTextContent('Pedidos criados hoje2');
    expect(data).toHaveTextContent('5,25 s');
    expect(data).toHaveTextContent(/R\$\s199,90/);
  });

  it('shows only the text when no query answers the question', async () => {
    answerQuestion = () =>
      Promise.resolve(jsonResponse(readGolden('Assistant_out_of_scope')));
    const user = await showPanel();
    await user.type(question(), 'Vai chover?{Enter}');

    expect(
      await screen.findByText(/^Não consigo responder a essa pergunta/),
    ).toBeInTheDocument();
    expect(screen.queryByText('Dados consultados')).not.toBeInTheDocument();
  });

  it('shows the markup of an answer as text', async () => {
    const answer = '<img src="x" alt="injected"> **2** pedidos';
    answerQuestion = () => Promise.resolve(jsonResponse({ answer, data: [] }));
    const user = await showPanel();
    await user.type(question(), 'Quantos?{Enter}');

    expect(await screen.findByText(answer)).toBeInTheDocument();
    expect(screen.queryByAltText('injected')).not.toBeInTheDocument();
  });

  it('sends nothing while the question is invalid', async () => {
    const user = await showPanel();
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
    const user = await showPanel();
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
    const user = await showPanel();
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
    const user = await showPanel();
    await user.type(question(), 'Quantos?{Enter}');

    await waitFor(() =>
      expect(question()).toHaveAccessibleDescription('Muito longa.'),
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('offers the four examples before and after an answer, and only fills the field', async () => {
    const examples = () =>
      within(screen.getByRole('list', { name: 'Exemplos' })).getAllByRole(
        'button',
      );
    const user = await showPanel();
    expect(examples()).toHaveLength(4);
    await user.type(question(), 'Quantos?{Enter}');
    await screen.findByText('Resposta escrita pelo modelo.');

    expect(examples()).toHaveLength(4);
    await user.click(examples()[2]!);
    expect(question()).toHaveValue('Quantos pedidos estão pendentes?');
    expect(questions()).toHaveLength(1);
  });

  it('replaces the previous question and answer', async () => {
    const user = await showPanel();
    await user.type(question(), 'Primeira?{Enter}');
    await screen.findByText('Resposta escrita pelo modelo.');
    answerQuestion = () =>
      Promise.resolve(jsonResponse({ answer: 'Outra.', data: [] }));
    await user.type(question(), 'Segunda?{Enter}');

    expect(await screen.findByText('Outra.')).toBeVisible();
    expect(screen.getByText('Segunda?')).toBeVisible();
    expect(screen.queryByText('Primeira?')).not.toBeInTheDocument();
    expect(screen.queryByText('Dados consultados')).not.toBeInTheDocument();
  });
});

describe('fixed panel', () => {
  it('does not take the focus, and can be reached by a shortcut', async () => {
    const user = await showPanel();
    expect(document.body).toHaveFocus();
    expect(opener()).not.toBeInTheDocument();

    await user.tab();
    expect(
      screen.getByRole('button', { name: 'Ir para o assistente' }),
    ).toHaveFocus();
    await user.keyboard('{Enter}');
    expect(question()).toHaveFocus();
  });

  it('cancels the question when the page is left', async () => {
    const sent = holdQuestion();
    const user = userEvent.setup();
    const { unmount } = renderWithQuery(assistant);
    await screen.findByRole('complementary');
    await user.type(question(), 'Quantos?{Enter}');
    await waitFor(() => expect(sent.signal).toBeDefined());
    unmount();

    expect(sent.signal?.aborted).toBe(true);
  });
});

describe('drawer', () => {
  it('opens with the keyboard, keeps the focus inside and returns it to the button', async () => {
    viewport.setWide(false);
    const user = userEvent.setup();
    renderWithQuery(assistant);
    await screen.findByRole('button', { name: 'Perguntar sobre os pedidos' });
    expect(panel()).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Pergunta')).not.toBeInTheDocument();

    for (const key of ['{Enter}', ' ']) {
      opener()!.focus();
      await user.keyboard(key);
      const drawer = screen.getByRole('dialog', {
        name: 'Perguntar sobre os pedidos',
      });
      expect(question()).toHaveFocus();
      for (let presses = 0; presses < 10; presses++) {
        await user.tab();
        expect(drawer).toContainElement(document.activeElement as HTMLElement);
      }

      await user.keyboard('{Escape}');
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      await waitFor(() => expect(opener()).toHaveFocus());
    }
  });

  it('cancels the question in progress when closing, without reporting a failure', async () => {
    const sent = holdQuestion();
    const user = await openDrawer();
    await user.type(question(), 'Quantos?{Enter}');
    await waitFor(() => expect(sent.signal).toBeDefined());

    await user.click(screen.getByRole('button', { name: 'Fechar' }));

    expect(sent.signal?.aborted).toBe(true);
    await waitFor(() => expect(opener()).toHaveFocus());
    await user.click(opener()!);
    expect(question()).toHaveValue('Quantos?');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(
      screen.queryByText('Consultando os pedidos…'),
    ).not.toBeInTheDocument();
  });

  it('keeps an answer already received, and forgets an error', async () => {
    const user = await openDrawer();
    await user.type(question(), 'Quantos?{Enter}');
    await screen.findByText('Resposta escrita pelo modelo.');
    await user.keyboard('{Escape}');
    await user.click(opener()!);
    expect(screen.getByText('Resposta escrita pelo modelo.')).toBeVisible();

    answerQuestion = problem(502, 'assistant_failed');
    await user.type(question(), 'De novo?{Enter}');
    await screen.findByRole('alert');
    await user.keyboard('{Escape}');
    await user.click(opener()!);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(question()).toHaveValue('De novo?');
  });

  it('keeps the question and the answer when the window changes, and does not open again by itself', async () => {
    const { promise, resolve } = Promise.withResolvers<Response>();
    answerQuestion = () => promise;
    const user = await openDrawer();
    await user.type(question(), 'Quantos?{Enter}');
    await screen.findByText('Consultando os pedidos…');

    viewport.setWide(true);
    expect(panel()).toBeInTheDocument();
    await waitFor(() => expect(question()).toHaveFocus());
    expect(question()).toHaveValue('Quantos?');
    expect(screen.getByText('Consultando os pedidos…')).toBeVisible();
    resolve(jsonResponse(readGolden('Assistant_answer')));
    await screen.findByText('Resposta escrita pelo modelo.');
    expect(questions()).toHaveLength(1);

    viewport.setWide(false);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await user.click(opener()!);
    expect(screen.getByText('Resposta escrita pelo modelo.')).toBeVisible();
  });
});
