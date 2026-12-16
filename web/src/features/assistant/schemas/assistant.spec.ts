import { describe, expect, it } from 'vitest';

import { readGolden } from '@/test/goldens';

import { answerSchema } from './assistant';
import { questionSchema } from './question';

describe('answer contract', () => {
  it.each(['Assistant_answer', 'Assistant_out_of_scope'])(
    'reads the whole %s response of the API',
    (golden) => {
      const response = readGolden(golden);

      expect(answerSchema.parse(response)).toEqual(response);
    },
  );

  it('refuses a result it does not know', () => {
    const response = { answer: 'a', data: [{ query: 'TopCustomers' }] };

    expect(answerSchema.safeParse(response).success).toBe(false);
  });
});

describe('question rules', () => {
  const errorOf = (question: string) =>
    questionSchema.safeParse({ question }).error?.issues[0]?.message;

  it('accepts 300 characters, counting an emoji as one, without the spaces around', () => {
    const question = '😀'.repeat(300);

    expect(questionSchema.parse({ question: ` ${question} ` })).toEqual({
      question,
    });
  });

  it('refuses a blank or long question', () => {
    expect(errorOf('  ')).toBe('A pergunta não pode ficar em branco.');
    expect(errorOf('a'.repeat(301))).toBe(
      'A pergunta deve ter no máximo 300 caracteres.',
    );
  });
});
