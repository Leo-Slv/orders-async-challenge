'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import {
  createContext,
  type ReactNode,
  type RefObject,
  useContext,
  useRef,
  useState,
} from 'react';
import { useForm, type UseFormReturn } from 'react-hook-form';

import { useMediaQuery } from '@/lib/use-media-query';

import { useAskQuestion } from '../hooks/use-ask-question';
import { useAssistantAvailable } from '../hooks/use-assistant-available';
import { type QuestionRequest, questionSchema } from '../schemas/question';

/** The same width as the xl: classes. Below it, the panel would leave too little room for the orders. */
const FIXED_PANEL = '(min-width: 80rem)';

interface Assistant {
  available: boolean;
  /** Whether the panel is always visible, instead of opened in a drawer. */
  fixed: boolean;
  drawerOpen: boolean;
  openDrawer: () => void;
  closeDrawer: () => void;
  opener: RefObject<HTMLButtonElement | null>;
  form: UseFormReturn<QuestionRequest>;
  asking: ReturnType<typeof useAskQuestion>;
}

const AssistantContext = createContext<Assistant | null>(null);

export function useAssistant(): Assistant {
  const assistant = useContext(AssistantContext);
  if (!assistant) {
    throw new Error('useAssistant requires an AssistantProvider.');
  }

  return assistant;
}

/**
 * Keeps the question and the answer above the panel and the drawer, so that nothing is lost when one
 * replaces the other or when the drawer is closed.
 */
export function AssistantProvider({ children }: { children: ReactNode }) {
  const available = useAssistantAvailable();
  const fixed = useMediaQuery(FIXED_PANEL);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const asking = useAskQuestion();
  const form = useForm<QuestionRequest>({
    resolver: zodResolver(questionSchema),
    defaultValues: { question: '' },
  });

  // Otherwise the drawer would open by itself when the window becomes narrow again.
  if (fixed && drawerOpen) {
    setDrawerOpen(false);
  }

  function closeDrawer() {
    // An answer that has already arrived stays, because it was paid for.
    if (!asking.data) {
      asking.clear();
    }
    form.clearErrors();
    setDrawerOpen(false);
  }

  return (
    <AssistantContext
      value={{
        available,
        fixed,
        drawerOpen,
        openDrawer: () => setDrawerOpen(true),
        closeDrawer,
        opener,
        form,
        asking,
      }}
    >
      {children}
    </AssistantContext>
  );
}
