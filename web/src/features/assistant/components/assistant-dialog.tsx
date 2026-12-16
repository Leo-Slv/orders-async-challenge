'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';

import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { getErrorMessage } from '@/features/errors/lib/error-message';
import { ApiError } from '@/lib/http/api-error';

import { useAskQuestion } from '../hooks/use-ask-question';
import { describeResult } from '../lib/describe-result';
import type { Answer } from '../model/answer';
import { type QuestionRequest, questionSchema } from '../schemas/question';

const EXAMPLES = [
  'Quantos pedidos temos hoje?',
  'Qual o tempo médio para aprovar os pedidos?',
  'Quantos pedidos estão pendentes?',
  'Qual o valor total de pedidos finalizados este mês?',
];

interface AssistantDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Called after closing, when the focus has to go back to the page. */
  onReturnFocus: () => void;
}

export function AssistantDialog({
  open,
  onOpenChange,
  onReturnFocus,
}: AssistantDialogProps) {
  const asking = useAskQuestion();
  const form = useForm<QuestionRequest>({
    resolver: zodResolver(questionSchema),
    defaultValues: { question: '' },
  });
  const refusal =
    asking.error instanceof ApiError
      ? asking.error.fieldErrors.question?.join(' ')
      : undefined;
  const fieldError = form.formState.errors.question?.message ?? refusal;

  function changeOpen(next: boolean) {
    asking.clear();
    form.clearErrors();
    onOpenChange(next);
  }

  function send(request: QuestionRequest) {
    if (!asking.isPending) {
      asking.mutate(request);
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
    <Dialog open={open} onOpenChange={changeOpen}>
      <DialogContent
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          onReturnFocus();
        }}
      >
        <DialogTitle>Perguntar sobre os pedidos</DialogTitle>
        <DialogDescription>
          Um modelo de IA da OpenAI lê a pergunta e escolhe a consulta. Evite
          incluir dados pessoais.
        </DialogDescription>
        <form
          noValidate
          className="grid gap-4"
          onSubmit={(event) => void form.handleSubmit(send)(event)}
        >
          <div className="grid gap-2">
            <Label htmlFor="question">Pergunta</Label>
            <Input
              id="question"
              autoComplete="off"
              aria-required
              aria-invalid={fieldError !== undefined}
              aria-describedby={fieldError ? 'question-error' : undefined}
              readOnly={asking.isPending}
              {...form.register('question')}
            />
            {fieldError && (
              <p id="question-error" className="text-sm text-destructive">
                {fieldError}
              </p>
            )}
          </div>
          <div className="grid gap-2">
            <p id="examples" className="text-sm text-muted-foreground">
              Exemplos
            </p>
            <ul aria-labelledby="examples" className="grid gap-1">
              {EXAMPLES.map((example) => (
                <li key={example}>
                  <button
                    type="button"
                    aria-disabled={asking.isPending}
                    onClick={() => fill(example)}
                    className="min-h-6 text-left text-sm text-primary underline-offset-4 hover:underline aria-disabled:opacity-50"
                  >
                    {example}
                  </button>
                </li>
              ))}
            </ul>
          </div>
          {asking.error && !refusal && (
            <p
              role="alert"
              className="rounded-md border border-destructive p-3 text-sm text-destructive"
            >
              {getErrorMessage(asking.error)}
            </p>
          )}
          <div className="flex flex-wrap justify-end gap-2">
            <Button variant="outline" onClick={() => changeOpen(false)}>
              Fechar
            </Button>
            {/* Not disabled, which would take the focus away from whoever used it. */}
            <Button
              type="submit"
              aria-disabled={asking.isPending}
              className="aria-disabled:opacity-50"
            >
              Perguntar
            </Button>
          </div>
        </form>
        <div role="status" aria-label="Resposta" className="grid gap-2 text-sm">
          {asking.isPending && <p>Consultando os pedidos…</p>}
          {asking.data && (
            <>
              <p className="wrap-anywhere text-muted-foreground">
                {asking.variables.question}
              </p>
              <p className="text-base wrap-anywhere whitespace-pre-line">
                {asking.data.answer}
              </p>
            </>
          )}
        </div>
        {asking.data && asking.data.data.length > 0 && (
          <QueriedData data={asking.data.data} />
        )}
      </DialogContent>
    </Dialog>
  );
}

/** The exact numbers, which do not go through the model. */
function QueriedData({ data }: Pick<Answer, 'data'>) {
  return (
    <section
      aria-labelledby="queried-data"
      className="grid gap-2 rounded-md border bg-muted p-3 text-sm"
    >
      <h3 id="queried-data" className="font-medium">
        Dados consultados
      </h3>
      {data.map((result, index) => (
        <dl key={index} className="grid gap-1">
          {describeResult(result).map(({ label, value }) => (
            <div key={label} className="flex justify-between gap-4">
              <dt className="text-muted-foreground">{label}</dt>
              <dd className="text-right font-medium">{value}</dd>
            </div>
          ))}
        </dl>
      ))}
    </section>
  );
}
