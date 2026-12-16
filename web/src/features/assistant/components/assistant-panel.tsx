'use client';

import { MessageSquare } from 'lucide-react';

import { Button } from '@/components/ui/button';
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetTitle,
} from '@/components/ui/sheet';

import { useAssistant } from './assistant-provider';
import { Conversation } from './conversation';

const TITLE = 'Perguntar sobre os pedidos';
const NOTICE =
  'Um modelo de IA da OpenAI lê a pergunta e escolhe a consulta. Evite incluir dados pessoais.';

/** Beside the orders when there is room for it, and in a drawer otherwise. */
export function AssistantPanel() {
  const { available, fixed, drawerOpen, closeDrawer, opener, form } =
    useAssistant();

  if (!available) {
    return null;
  }

  if (fixed) {
    return (
      <aside
        aria-label="Assistente de IA"
        className="sticky top-16 flex h-[calc(100dvh-4rem)] w-95 shrink-0 flex-col border-l bg-panel"
      >
        <div className="space-y-1 border-b px-6 py-5">
          <h2 className="flex items-center gap-2 text-xl font-semibold">
            <MessageSquare aria-hidden className="size-5 text-primary" />
            {TITLE}
          </h2>
          <p className="text-[0.8125rem] text-muted-foreground">{NOTICE}</p>
        </div>
        <Conversation />
      </aside>
    );
  }

  return (
    <Sheet
      open={drawerOpen}
      onOpenChange={(open) => {
        if (!open) {
          closeDrawer();
        }
      }}
    >
      <SheetContent
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          form.setFocus('question');
        }}
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          if (opener.current) {
            opener.current.focus();
          } else {
            // The window became wide, and the same field is now in the fixed panel.
            form.setFocus('question');
          }
        }}
      >
        <div className="space-y-1 border-b px-4 py-4 sm:px-6">
          <div className="flex items-start justify-between gap-2">
            <SheetTitle>{TITLE}</SheetTitle>
            <SheetClose asChild>
              <Button variant="outline" className="h-9 px-3 text-sm">
                Fechar
              </Button>
            </SheetClose>
          </div>
          <SheetDescription className="text-[0.8125rem]">
            {NOTICE}
          </SheetDescription>
        </div>
        <Conversation />
      </SheetContent>
    </Sheet>
  );
}
