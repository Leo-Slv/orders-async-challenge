'use client';

import { MessageCircleQuestion } from 'lucide-react';
import { useRef, useState } from 'react';

import { Button } from '@/components/ui/button';

import { useAssistantAvailable } from '../hooks/use-assistant-available';
import { AssistantDialog } from './assistant-dialog';

/** Renders nothing while the assistant is turned off. */
export function AskAssistant() {
  const available = useAssistantAvailable();
  const [open, setOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);

  if (!available) {
    return null;
  }

  return (
    <>
      <Button ref={opener} variant="outline" onClick={() => setOpen(true)}>
        <MessageCircleQuestion aria-hidden />
        Perguntar sobre os pedidos
      </Button>
      <AssistantDialog
        open={open}
        onOpenChange={setOpen}
        onReturnFocus={() => opener.current?.focus()}
      />
    </>
  );
}
