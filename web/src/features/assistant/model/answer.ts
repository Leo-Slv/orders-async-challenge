import type { z } from 'zod';

import type { answerSchema } from '../schemas/assistant';

export type Answer = z.infer<typeof answerSchema>;
export type QueryResult = Answer['data'][number];
