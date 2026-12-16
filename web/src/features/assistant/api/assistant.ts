import { apiGet, apiPost } from '@/lib/http/api-client';

import { answerSchema, assistantSchema } from '../schemas/assistant';
import type { QuestionRequest } from '../schemas/question';

/** Above the 20 seconds of the API, so that its own error arrives first. */
export const QUESTION_TIMEOUT_MS = 25_000;

export function getAssistant(signal?: AbortSignal) {
  return apiGet('/assistant', { schema: assistantSchema, signal });
}

export function askQuestion(request: QuestionRequest, signal: AbortSignal) {
  return apiPost('/assistant/questions', request, {
    schema: answerSchema,
    signal,
    timeoutMs: QUESTION_TIMEOUT_MS,
  });
}
