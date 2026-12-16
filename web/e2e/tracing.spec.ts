import type { APIRequestContext } from '@playwright/test';
import { z } from 'zod';

import { COMPLETION_TIMEOUT_MS, expect, test, uniqueName } from './fixtures';

const JAEGER_URL = process.env.E2E_JAEGER_URL ?? 'http://localhost:16686';

/** The spans are sent in batches, every few seconds. */
const EXPORT_TIMEOUT_MS = 30_000;

const tracesSchema = z.object({
  result: z.object({
    resourceSpans: z.array(
      z.object({
        resource: z.object({
          attributes: z.array(
            z.object({
              key: z.string(),
              value: z.object({ stringValue: z.string().optional() }),
            }),
          ),
        }),
        scopeSpans: z.array(
          z.object({
            spans: z.array(
              z.object({
                traceId: z.string(),
                spanId: z.string(),
                parentSpanId: z.string().optional(),
                name: z.string(),
              }),
            ),
          }),
        ),
      }),
    ),
  }),
});

interface Span {
  service: string;
  traceId: string;
  spanId: string;
  parentSpanId?: string;
  name: string;
}

/** Every span of the traces that mention the order, as someone looking for it in Jaeger would find. */
async function findSpans(
  request: APIRequestContext,
  orderId: string,
): Promise<Span[]> {
  const now = Date.now();
  const response = await request.get(`${JAEGER_URL}/api/v3/traces`, {
    params: {
      'query.service_name': 'orderflow-worker',
      'query.start_time_min': new Date(now - 600_000).toISOString(),
      'query.start_time_max': new Date(now + 60_000).toISOString(),
      'query.search_depth': 20,
      'query.attributes': JSON.stringify({
        'messaging.message.conversation_id': orderId,
      }),
    },
  });
  // The answer while there is no trace to show.
  if (response.status() === 404) {
    return [];
  }
  expect(response.status()).toBe(200);

  const { result } = tracesSchema.parse(await response.json());

  return result.resourceSpans.flatMap(({ resource, scopeSpans }) => {
    const service = resource.attributes.find(
      ({ key }) => key === 'service.name',
    );

    return scopeSpans.flatMap(({ spans }) =>
      spans.map((span) => ({
        ...span,
        service: service?.value.stringValue ?? '',
      })),
    );
  });
}

function count(spans: Span[], service: string, name: string) {
  return spans.filter(
    (span) => span.service === service && span.name.startsWith(name),
  ).length;
}

test('an order created in the form has a single trace, from the API to the worker and back', async ({
  page,
  request,
}, { project }) => {
  // Nothing here depends on the size of the screen.
  test.skip(project.name !== 'desktop');
  const customer = uniqueName('Cliente');

  await page.goto('/');
  await page.getByRole('button', { name: 'Novo pedido' }).click();
  await page.getByLabel('Cliente').fill(customer);
  await page.getByLabel('Produto').fill('Teclado');
  await page.getByLabel('Valor (R$)').fill('199,90');
  const created = page.waitForResponse(
    (response) =>
      response.request().method() === 'POST' &&
      response.url().endsWith('/orders'),
  );
  await page.getByRole('button', { name: 'Criar pedido' }).click();
  const { id } = await (await created).json();
  const row = page.getByRole('row').filter({ hasText: customer });
  await expect(row.getByText('Finalizado')).toBeVisible({
    timeout: COMPLETION_TIMEOUT_MS,
  });

  // Polled as a whole, because the two services send their spans at different times.
  let spans: Span[] = [];
  await expect
    .poll(
      async () => {
        spans = await findSpans(request, id);

        return {
          request: count(spans, 'orderflow-api', 'POST orders'),
          relayOfTheOrder: count(
            spans,
            'orderflow-worker',
            'relay OrderCreated',
          ),
          processing: count(spans, 'orderflow-worker', 'deliver'),
          relayOfTheChanges: count(
            spans,
            'orderflow-worker',
            'relay OrderStatusChanged',
          ),
          publications: count(spans, 'orderflow-worker', 'publish'),
          notifications: count(spans, 'orderflow-api', 'deliver'),
        };
      },
      { timeout: EXPORT_TIMEOUT_MS },
    )
    .toEqual({
      request: 1,
      relayOfTheOrder: 1,
      processing: 1,
      relayOfTheChanges: 2,
      publications: 3,
      notifications: 2,
    });

  expect(new Set(spans.map((span) => span.traceId)).size).toBe(1);
  const ids = new Set(spans.map((span) => span.spanId));
  const withoutParent = spans.filter(
    (span) => !span.parentSpanId || !ids.has(span.parentSpanId),
  );
  expect(withoutParent.map((span) => span.name)).toEqual(['POST orders']);
});
