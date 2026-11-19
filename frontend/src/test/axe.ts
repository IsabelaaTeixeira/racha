import axe from 'axe-core'

// Roda o axe com as regras da WCAG 2.2 nível AA e devolve as violações num formato
// fácil de ler na falha do teste. No jsdom, o axe não mede contraste de cor (não há
// layout); o contraste é conferido à parte, em src/styles/contrast.test.ts.
export async function axeViolations(container: Element): Promise<string[]> {
  const result = await axe.run(container, {
    runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] },
    rules: { 'color-contrast': { enabled: false } },
    resultTypes: ['violations'],
  })
  return result.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).join(', ')})`)
}
