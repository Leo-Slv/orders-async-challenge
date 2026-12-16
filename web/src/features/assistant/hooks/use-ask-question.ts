import { useMutation } from '@tanstack/react-query';
import { useCallback, useEffect, useRef } from 'react';

import { askQuestion } from '../api/assistant';
import type { QuestionRequest } from '../schemas/question';

/** Never retries by itself, because each question is paid for. */
export function useAskQuestion() {
  const request = useRef<AbortController>(null);
  const mutation = useMutation({
    mutationFn: (question: QuestionRequest) => {
      const controller = new AbortController();
      request.current = controller;

      return askQuestion(question, controller.signal);
    },
  });
  const { reset } = mutation;

  /** Cancels the question in progress and forgets the answer. */
  const clear = useCallback(() => {
    request.current?.abort();
    reset();
  }, [reset]);

  useEffect(() => () => request.current?.abort(), []);

  return { ...mutation, clear };
}
