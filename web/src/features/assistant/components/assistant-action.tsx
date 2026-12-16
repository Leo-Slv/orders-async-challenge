'use client';

import { MessageSquare } from 'lucide-react';

import { Button } from '@/components/ui/button';

import { useAssistant } from './assistant-provider';

/** The way to the assistant from the top of the page. Renders nothing while it is turned off. */
export function AssistantAction() {
  const { available, fixed, drawerOpen, openDrawer, opener, form } =
    useAssistant();

  if (!available) {
    return null;
  }

  if (fixed) {
    // The panel comes after the table, which may have hundreds of links to go through with the keyboard.
    // It floats: if it took up space, losing the focus would move the button being clicked.
    return (
      <Button
        variant="outline"
        className="absolute top-full right-0 z-10 mt-2 not-focus-visible:sr-only"
        onClick={() => form.setFocus('question')}
      >
        Ir para o assistente
      </Button>
    );
  }

  return (
    <Button
      ref={opener}
      variant="outline"
      aria-haspopup="dialog"
      aria-expanded={drawerOpen}
      onClick={openDrawer}
    >
      <MessageSquare aria-hidden />
      Perguntar sobre os pedidos
    </Button>
  );
}
