import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { axeViolations } from '../test/axe.ts'
import { Showcase } from './Showcase.tsx'

// A vitrine tem todos os componentes, nos dois temas: é o lugar de conferir a
// acessibilidade de uma vez (nomes, papéis, rótulos, ids repetidos, ordem dos títulos).
describe('vitrine dos componentes', () => {
  it('mostra o claro e o escuro lado a lado', () => {
    render(<Showcase />)
    expect(screen.getByRole('region', { name: 'Tema claro' })).toHaveAttribute('data-theme', 'light')
    expect(screen.getByRole('region', { name: 'Tema escuro' })).toHaveAttribute('data-theme', 'dark')
  })

  it('não tem violações de acessibilidade da WCAG 2.2 AA', async () => {
    const { container } = render(<Showcase />)
    expect(await axeViolations(container)).toEqual([])
  })
})
