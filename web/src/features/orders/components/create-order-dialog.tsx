'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import { type ComponentProps, useEffect, useRef } from 'react';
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
import { ApiError, wasRefused } from '@/lib/http/api-error';

import { useCreateOrder } from '../hooks/use-create-order';
import { normalizeAmountInput } from '../lib/amount';
import type { Order } from '../model/order';
import {
  type CreateOrderFormValues,
  type CreateOrderRequest,
  createOrderSchema,
} from '../schemas/create-order';

const FIELDS = ['customer', 'product', 'amount'] as const;

interface CreateOrderDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onCreated: (order: Order) => void;
  /** Called after closing, when the focus has to go back to the page. */
  onReturnFocus: () => void;
}

/** Keeps the typed values while closed, so the user can check the list after a failure and go on. */
export function CreateOrderDialog({
  open,
  onOpenChange,
  onCreated,
  onReturnFocus,
}: CreateOrderDialogProps) {
  const creation = useCreateOrder();
  const sending = useRef(false);
  const failure = useRef<HTMLParagraphElement>(null);
  const form = useForm<CreateOrderFormValues, unknown, CreateOrderRequest>({
    resolver: zodResolver(createOrderSchema),
    defaultValues: { customer: '', product: '', amount: '' },
  });
  const { errors } = form.formState;

  const failureMessage =
    creation.error && findFieldErrors(creation.error).length === 0
      ? describeFailure(creation.error)
      : null;

  // The submit button loses the focus when it is disabled, which would leave the keyboard nowhere.
  useEffect(() => {
    if (failureMessage) {
      failure.current?.focus();
    }
  }, [failureMessage]);

  function send(order: CreateOrderRequest) {
    // The button is only disabled on the next render, too late for the second click of a fast pair.
    if (sending.current) {
      return;
    }

    sending.current = true;
    creation.mutate(order, {
      onSuccess: (created) => {
        form.reset();
        onCreated(created);
      },
      onError: (error) => {
        findFieldErrors(error).forEach(([field, message], index) => {
          form.setError(field, { message }, { shouldFocus: index === 0 });
        });
      },
      onSettled: () => {
        sending.current = false;
      },
    });
  }

  function changeOpen(next: boolean) {
    if (creation.isPending) {
      return;
    }

    form.clearErrors();
    creation.reset();
    onOpenChange(next);
  }

  return (
    <Dialog open={open} onOpenChange={changeOpen}>
      <DialogContent
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          onReturnFocus();
        }}
      >
        <DialogTitle>Novo pedido</DialogTitle>
        <DialogDescription>Todos os campos são obrigatórios.</DialogDescription>
        <form
          noValidate
          className="grid gap-4"
          onSubmit={(event) => void form.handleSubmit(send)(event)}
        >
          <TextField
            id="customer"
            label="Cliente"
            error={errors.customer?.message}
            readOnly={creation.isPending}
            {...form.register('customer')}
          />
          <TextField
            id="product"
            label="Produto"
            error={errors.product?.message}
            readOnly={creation.isPending}
            {...form.register('product')}
          />
          <TextField
            id="amount"
            label="Valor (R$)"
            inputMode="decimal"
            placeholder="0,00"
            error={errors.amount?.message}
            readOnly={creation.isPending}
            {...form.register('amount', {
              onBlur: () => {
                form.setValue(
                  'amount',
                  normalizeAmountInput(form.getValues('amount')),
                );
              },
            })}
          />
          {failureMessage && (
            <p
              ref={failure}
              role="alert"
              tabIndex={-1}
              className="rounded-md border border-destructive p-3 text-sm text-destructive"
            >
              {failureMessage}
            </p>
          )}
          <div className="flex flex-wrap justify-end gap-2">
            <Button
              variant="outline"
              disabled={creation.isPending}
              onClick={() => changeOpen(false)}
            >
              Cancelar
            </Button>
            <Button type="submit" disabled={creation.isPending}>
              {creation.isPending ? 'Criando…' : 'Criar pedido'}
            </Button>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}

interface TextFieldProps extends ComponentProps<'input'> {
  id: string;
  label: string;
  error?: string;
}

function TextField({ id, label, error, ...props }: TextFieldProps) {
  const errorId = `${id}-error`;

  return (
    <div className="grid gap-2">
      <Label htmlFor={id}>{label}</Label>
      <Input
        id={id}
        autoComplete="off"
        aria-required
        aria-invalid={error !== undefined}
        aria-describedby={error ? errorId : undefined}
        {...props}
      />
      {error && (
        <p id={errorId} className="text-sm text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}

function findFieldErrors(error: Error) {
  const fieldErrors = error instanceof ApiError ? error.fieldErrors : {};

  return FIELDS.flatMap((field) => {
    const message = fieldErrors[field]?.join(' ');

    return message ? [[field, message] as const] : [];
  });
}

function describeFailure(error: Error): string {
  const reason = getErrorMessage(error);

  return wasRefused(error)
    ? reason
    : `${reason} O pedido pode ter sido criado: confira a lista antes de tentar de novo.`;
}
