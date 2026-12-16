import type { Locator, Page } from '@playwright/test';

import { expect, stubAssistant, test, uniqueName } from './fixtures';

const longText = (prefix: string) =>
  uniqueName(prefix).replaceAll(' ', '-').padEnd(200, 'W');

/** Texts that leave their cell, except the ones cut on purpose. */
function overflowingTexts(table: Locator) {
  return table.evaluate((element) => {
    const found: string[] = [];
    for (const cell of element.querySelectorAll('td, th')) {
      const limit = cell.getBoundingClientRect();
      const texts = document.createTreeWalker(cell, NodeFilter.SHOW_TEXT);
      while (texts.nextNode()) {
        const parent = texts.currentNode.parentElement;
        if (!parent || parent.closest('.truncate, .sr-only')) {
          continue;
        }
        const range = document.createRange();
        range.selectNodeContents(texts.currentNode);
        const box = range.getBoundingClientRect();
        if (
          box.width > 0 &&
          (box.right > limit.right || box.left < limit.left)
        ) {
          found.push(texts.currentNode.textContent ?? '');
        }
      }
    }

    return found;
  });
}

async function expectNoHorizontalScroll(page: Page) {
  const { content, available } = await page.evaluate(() => ({
    content: document.documentElement.scrollWidth,
    available: document.documentElement.clientWidth,
  }));
  expect(content).toBeLessThanOrEqual(available);
}

const CASES = [320, 375, 768, 1280, 1440].flatMap((width) => [
  { width, assistant: false },
  { width, assistant: true },
]);

for (const { width, assistant } of CASES) {
  test(`every field is accessible at ${width} px ${assistant ? 'with' : 'without'} the assistant, without horizontal scrolling`, async ({
    page,
    api,
  }) => {
    const customer = longText('Cliente');
    const product = longText('Produto');
    const order = await api.create({
      customer,
      product,
      amount: 999_999_999.99,
    });
    await page.setViewportSize({ width, height: 800 });
    await stubAssistant(page, assistant);
    await page.goto('/');
    if (assistant) {
      await expect(
        width >= 1280
          ? page.getByRole('complementary', { name: 'Assistente de IA' })
          : page.getByRole('button', { name: 'Perguntar sobre os pedidos' }),
      ).toBeVisible();
    }

    const row = page.getByRole('row').filter({ hasText: customer });
    const shown = (text: string | RegExp) =>
      row.getByText(text).filter({ visible: true });
    await expect(row.getByRole('link')).toContainText(order.id.slice(-8));
    await expect(shown(customer)).toHaveCount(1);
    await expect(shown(product)).toHaveCount(1);
    await expect(shown(/^R\$\s999\.999\.999,99$/)).toHaveCount(1);
    await expect(shown(/^\d{2}\/\d{2}\/\d{4}, \d{2}:\d{2}$/)).toHaveCount(1);
    await expect(shown(/^(Pendente|Processando|Finalizado)$/)).toHaveCount(1);

    const table = page.getByRole('table');
    expect(await overflowingTexts(table)).toEqual([]);
    // The system font varies. This one is among the widest, as is the default of some Linux systems.
    await page.addStyleTag({
      content: 'body { font-family: Verdana, "DejaVu Sans" !important }',
    });
    expect(await overflowingTexts(table)).toEqual([]);
    expect(
      await table.evaluate(
        (element) => element.scrollWidth - element.clientWidth,
      ),
    ).toBeLessThanOrEqual(0);
    await expectNoHorizontalScroll(page);

    await page.getByRole('button', { name: 'Novo pedido' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeInViewport({ ratio: 1 });
    expect(
      await dialog.evaluate(
        (element) => element.scrollWidth - element.clientWidth,
      ),
    ).toBeLessThanOrEqual(0);

    await page.goto(`/orders/${order.id}`);
    await expect(page.getByText(customer, { exact: true })).toBeVisible();
    await expect(page.getByText(product, { exact: true })).toBeVisible();
    await expectNoHorizontalScroll(page);
  });
}

for (const path of ['/login', '/register']) {
  test(`${path} fits from 320 px on, with the form in view`, async ({
    page,
  }) => {
    for (const width of [320, 375, 768, 1280, 1440]) {
      await page.setViewportSize({ width, height: 640 });
      await page.goto(path);
      await expect(page.getByLabel('E-mail')).toBeInViewport({ ratio: 1 });
      await expectNoHorizontalScroll(page);
    }
  });
}
