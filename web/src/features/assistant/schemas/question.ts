import { z } from 'zod';

const MAX_LENGTH = 300;

/** The same rules as the API, which checks everything again. */
export const questionSchema = z.object({
  question: z
    .string()
    .trim()
    .superRefine((text, context) => {
      const message = checkQuestion(text);
      if (message) {
        context.addIssue({ code: 'custom', message });
      }
    }),
});

export type QuestionRequest = z.output<typeof questionSchema>;

function checkQuestion(text: string): string | null {
  if (text === '') {
    return 'A pergunta não pode ficar em branco.';
  }

  // Spreading counts code points, as the API does: an emoji is one character, not two.
  return [...text].length > MAX_LENGTH
    ? `A pergunta deve ter no máximo ${MAX_LENGTH} caracteres.`
    : null;
}
