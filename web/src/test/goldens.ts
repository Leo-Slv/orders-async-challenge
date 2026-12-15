import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const GOLDENS = resolve(
  import.meta.dirname,
  '../../../backend/tests/OrderFlow.IntegrationTests/Orders/Goldens',
);

/** Reads a response recorded by the back-end tests, so a contract change also breaks the tests here. */
export function readGolden(name: string): unknown {
  return JSON.parse(readFileSync(resolve(GOLDENS, `${name}.json`), 'utf8'));
}
