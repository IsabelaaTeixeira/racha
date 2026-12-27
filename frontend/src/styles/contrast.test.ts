/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'

// Lido do disco, a partir da pasta do frontend (onde o Vitest roda): no Vitest, importar
// um CSS (mesmo com ?raw) devolve texto vazio
const css = readFileSync(join(process.cwd(), 'src/styles/theme.css'), 'utf8')

// Confere, nos dois temas, o contraste de cada par de cores que os componentes usam,
// pela fórmula da WCAG 2.2: pelo menos 4,5:1 para texto e 3:1 para bordas e partes
// de controles. Os valores são lidos do próprio tema, então mudar uma cor refaz a conta.

function readBlock(selector: string): Record<string, string> {
  const start = css.indexOf(selector)
  if (start < 0) throw new Error(`bloco não encontrado: ${selector}`)
  const body = css.slice(css.indexOf('{', start) + 1, css.indexOf('}', start))
  return Object.fromEntries([...body.matchAll(/--c-([a-z0-9-]+):\s*(#[0-9a-f]{6})/g)].map((m) => [m[1], m[2]]))
}

const light = readBlock(":root,\n[data-theme='light']")
const themes = { claro: light, escuro: { ...light, ...readBlock("[data-theme='dark'] {") } }

function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}

// [cor do texto, cor do fundo]
const TEXT_PAIRS: Array<[string, string]> = [
  ['ink', 'background'],
  ['ink', 'surface'],
  ['ink-2', 'background'],
  ['ink-2', 'surface'],
  ['ink-3', 'surface'],
  ['on-blue', 'blue'],
  ['on-azulejo', 'azulejo'],
  ['on-mustard', 'mustard'],
  ['on-danger', 'danger'],
  ['on-disabled', 'disabled'],
  ['error', 'surface'],
  ['error', 'background'],
  ['link', 'background'],
  ['link', 'surface'],
  ['owing-text', 'owing-bg'],
  ['paid-text', 'paid-bg'],
  ['neutral-text', 'neutral-bg'],
  ['badge-blue-text', 'blue-soft'],
  ['toast-text', 'toast-bg'],
  ['mustard', 'toast-bg'],
  ['ink', 'blue-soft'],
  ['ink-2-on-blue-soft', 'blue-soft'],
  ['ink-3-on-blue-soft', 'blue-soft'],
  ['ink-2-on-blue', 'blue'],
  ['ink-3-on-blue', 'blue'],
  ['ink', 'scene-2'],
  ['ink', 'scene-3'],
  ['ink', 'scene-4'],
  ['ink', 'paid-bg'],
  ['on-brick', 'brick'],
  ['on-tab', 'tab'],
]

// [cor do contorno, cor ao redor]
const UI_PAIRS: Array<[string, string]> = [
  ['border', 'background'],
  ['border', 'surface'],
  ['border-option', 'background'],
  ['border-option', 'surface'],
  ['blue-stroke', 'background'],
  ['error', 'surface'],
]

describe.each(Object.entries(themes))('contraste do tema %s', (_, colors) => {
  it.each(TEXT_PAIRS)('texto %s sobre %s tem pelo menos 4,5:1', (fg, bg) => {
    expect(contrast(colors[fg], colors[bg])).toBeGreaterThanOrEqual(4.5)
  })

  it.each(UI_PAIRS)('contorno %s sobre %s tem pelo menos 3:1', (fg, bg) => {
    expect(contrast(colors[fg], colors[bg])).toBeGreaterThanOrEqual(3)
  })

  // A bolinha do interruptor precisa se destacar do trilho pela cor ou pela borda
  it.each([
    ['desligado', 'disabled'],
    ['ligado', 'blue-stroke'],
  ])('a bolinha do interruptor %s se destaca do trilho', (_state, track) => {
    const best = Math.max(contrast(colors.knob, colors[track]), contrast(colors['knob-border'], colors[track]))
    expect(best).toBeGreaterThanOrEqual(3)
  })
})
