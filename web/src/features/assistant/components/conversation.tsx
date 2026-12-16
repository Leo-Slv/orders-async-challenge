import { Send } from 'lucide-react';

import { useRef } from 'react';

import { Notice } from '@/components/notice';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { ApiError } from '@/lib/http/api-error';
import { cn } from '@/lib/utils';

import { describeResult } from '../lib/describe-result';
import type { Answer } from '../model/answer';
import type { QuestionRequest } from '../schemas/question';
import { useAssistant } from './assistant-provider';

const EXAMPLES = [
  'Quantos pedidos temos hoje?',
  'Qual o tempo médio para aprovar os pedidos?',
  'Quantos pedidos estão pendentes?',
  'Qual o valor total de pedidos finalizados este mês?',
];

/** The last question with its answer, and the field for the next one. Each question is independent. */
export function Conversation() {
  const { asking, form } = useAssistant();
  const messages = useRef<HTMLDivElement>(null);
  const refusal =
    asking.error instanceof ApiError
      ? asking.error.fieldErrors.question?.join(' ')
      : undefined;
  const fieldError = form.formState.errors.question?.message ?? refusal;
  const asked = asking.variables?.question;

  function send(request: QuestionRequest) {
    if (!asking.isPending) {
      // The question stays in the field until there is an answer, so that a failure does not lose it.
      asking.mutate(request, { onSuccess: () => form.reset() });
      // In a low window, the user may have gone down to the examples, away from the answer.
      if (messages.current) {
        messages.current.scrollTop = 0;
      }
    }
  }

  function fill(example: string) {
    if (!asking.isPending) {
      form.setValue('question', example);
      form.clearErrors();
      form.setFocus('question');
    }
  }

  return (
    <>
      <div
        ref={messages}
        className="flex min-h-0 flex-1 flex-col overflow-y-auto px-4 pt-5 pb-4 text-sm sm:px-6"
      >
        {asked && (
          <p className="max-w-[85%] self-end rounded-xl rounded-br-sm bg-primary px-3.5 py-2.5 wrap-anywhere text-primary-foreground">
            <span className="sr-only">Sua pergunta: </span>
            {asked}
          </p>
        )}
        {/* Rendered since the beginning: screen readers ignore a region that is born with its message. */}
        <div
          role="status"
          aria-label="Resposta"
          className="max-w-[92%] self-start not-empty:mt-4"
        >
          {asking.isPending && (
            <p className="flex items-center gap-2.5 rounded-xl rounded-bl-sm bg-muted px-3.5 py-2.5 text-muted-foreground">
              <span
                aria-hidden
                className="flex animate-pulse gap-1 motion-reduce:animate-none"
              >
                <span className="size-1.5 rounded-full bg-current opacity-40" />
                <span className="size-1.5 rounded-full bg-current opacity-70" />
                <span className="size-1.5 rounded-full bg-current" />
              </span>
              Consultando os pedidos…
            </p>
          )}
          {asking.data && (
            <p className="rounded-xl rounded-bl-sm bg-muted px-3.5 py-2.5 wrap-anywhere whitespace-pre-line">
              {asking.data.answer}
            </p>
          )}
        </div>
        {asking.data && asking.data.data.length > 0 && (
          <QueriedData data={asking.data.data} />
        )}
        {asking.error && !refusal && (
          <Notice variant="error" role="alert" className="mt-4">
            {getErrorMessage(asking.error)}
          </Notice>
        )}
        <Examples
          compact={asked !== undefined}
          disabled={asking.isPending}
          onChoose={fill}
        />
      </div>
      <form
        noValidate
        className="grid gap-1.5 border-t px-4 pt-3 pb-5 sm:px-6"
        onSubmit={(event) => void form.handleSubmit(send)(event)}
      >
        <Label htmlFor="question" className="sr-only">
          Pergunta
        </Label>
        <div className="flex gap-2">
          <Input
            id="question"
            autoComplete="off"
            placeholder="Pergunte sobre os pedidos"
            aria-required
            aria-invalid={fieldError !== undefined}
            aria-describedby={fieldError ? 'question-error' : undefined}
            readOnly={asking.isPending}
            {...form.register('question')}
          />
          {/* Not disabled, which would take the focus away from whoever used it. */}
          <Button
            type="submit"
            aria-label="Perguntar"
            aria-disabled={asking.isPending}
            className="w-11 px-0"
          >
            <Send aria-hidden />
          </Button>
        </div>
        {fieldError && (
          <p id="question-error" className="text-[0.8125rem] text-destructive">
            {fieldError}
          </p>
        )}
      </form>
    </>
  );
}

interface ExamplesProps {
  /** After the first question, they give room to the conversation. */
  compact: boolean;
  disabled: boolean;
  onChoose: (example: string) => void;
}

/** They only fill the field: each question is paid for, so sending it is up to the user. */
function Examples({ compact, disabled, onChoose }: ExamplesProps) {
  return (
    <div className={cn('grid gap-2.5', compact && 'mt-auto pt-6')}>
      <p
        id="examples"
        className="text-[0.8125rem] font-medium text-muted-foreground"
      >
        Exemplos
      </p>
      <ul
        aria-labelledby="examples"
        className={cn(compact ? 'flex flex-wrap gap-2' : 'grid gap-2.5')}
      >
        {EXAMPLES.map((example) => (
          <li key={example}>
            <button
              type="button"
              aria-disabled={disabled}
              onClick={() => onChoose(example)}
              className={cn(
                'border bg-card text-left font-medium hover:bg-accent aria-disabled:text-muted-foreground',
                compact
                  ? 'rounded-2xl border-input px-3 py-1.5 text-[0.8125rem]/4.5'
                  : 'w-full rounded-lg px-3 py-2.5',
              )}
            >
              {example}
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** The exact numbers, which do not go through the model. */
function QueriedData({ data }: Pick<Answer, 'data'>) {
  return (
    <section
      aria-labelledby="queried-data"
      className="mt-2.5 grid w-[92%] gap-1.5 rounded-lg border border-dashed border-coffee p-3 text-[0.8125rem]/4.5"
    >
      <h3 id="queried-data" className="font-semibold">
        Dados consultados
      </h3>
      {data.map((result, index) => (
        <dl key={index} className="grid gap-1">
          {describeResult(result).map(({ label, value }) => (
            <div key={label} className="flex justify-between gap-4">
              <dt className="text-muted-foreground">{label}</dt>
              <dd className="text-right font-mono font-semibold">{value}</dd>
            </div>
          ))}
        </dl>
      ))}
    </section>
  );
}
