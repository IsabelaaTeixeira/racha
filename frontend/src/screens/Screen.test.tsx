import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { axeViolations } from '../test/axe.ts'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'

describe('a moldura das telas', () => {
  it('põe o topo, as abas, o corpo e o rodapé nas partes certas da página', async () => {
    const { container } = render(
      <Screen art="quick" header={<h1>Bar do Zé</h1>} tabs={<p>as abas</p>} footer={<button type="button">Continuar</button>}>
        <p>o corpo</p>
      </Screen>,
    )
    const top = screen.getByRole('banner')
    expect(top).toContainElement(screen.getByRole('heading', { name: 'Bar do Zé' }))
    expect(top).toContainElement(screen.getByText('as abas'))
    const sheet = screen.getByRole('main')
    expect(sheet).toContainElement(screen.getByText('o corpo'))
    expect(sheet).toContainElement(screen.getByRole('button', { name: 'Continuar' }))
    expect(await axeViolations(container)).toEqual([])
  })

  it('o desenho é só enfeite: o leitor de tela não o anuncia', () => {
    render(<Screen art="money" header={<BackHeader title="Nova conta" backTo="/" />} />)
    const drawings = document.querySelectorAll('.art')
    expect(drawings).toHaveLength(1)
    expect(drawings[0].closest('[aria-hidden="true"]')).not.toBeNull()
  })

  it('enquanto carrega, a moldura já está na tela, sem texto nem controles', () => {
    const { container } = render(<ScreenLoading />)
    expect(container.querySelector('.screen.azulejo .screen-sheet')).not.toBeNull()
    expect(container).toHaveTextContent('')
    expect(container.querySelector('button, a, h1')).toBeNull()
  })
})
