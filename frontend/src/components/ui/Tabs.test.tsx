import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { TabPanel, Tabs } from './Tabs.tsx'

const ITEMS = [
  { id: 'resumo', label: 'Resumo' },
  { id: 'contas', label: 'Contas' },
  { id: 'pessoas', label: 'Pessoas' },
  { id: 'historico', label: 'Histórico' },
] as const

type TabId = (typeof ITEMS)[number]['id']

function Example() {
  const [tab, setTab] = useState<TabId>('resumo')
  return (
    <>
      <Tabs idPrefix="teste" label="Partes do racha" items={ITEMS} value={tab} onChange={setTab} />
      <TabPanel idPrefix="teste" tab={tab}>
        Conteúdo de {tab}
      </TabPanel>
    </>
  )
}

describe('Tabs', () => {
  it('liga cada aba ao seu conteúdo e marca a aba ativa', () => {
    render(<Example />)
    const tab = screen.getByRole('tab', { name: 'Resumo' })
    expect(screen.getByRole('tablist', { name: 'Partes do racha' })).toBeInTheDocument()
    expect(tab).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel', { name: 'Resumo' })).toHaveTextContent('Conteúdo de resumo')
  })

  it('só a aba ativa entra na ordem do Tab', () => {
    render(<Example />)
    const tabs = screen.getAllByRole('tab')
    expect(tabs.map((t) => t.tabIndex)).toEqual([0, -1, -1, -1])
  })

  it('as setas, Home e End trocam de aba e levam o foco junto', async () => {
    const user = userEvent.setup()
    render(<Example />)
    await user.click(screen.getByRole('tab', { name: 'Resumo' }))
    await user.keyboard('{ArrowRight}')
    expect(screen.getByRole('tab', { name: 'Contas' })).toHaveFocus()
    expect(screen.getByRole('tab', { name: 'Contas' })).toHaveAttribute('aria-selected', 'true')
    await user.keyboard('{End}')
    expect(screen.getByRole('tab', { name: 'Histórico' })).toHaveFocus()
    await user.keyboard('{ArrowRight}')
    expect(screen.getByRole('tab', { name: 'Resumo' })).toHaveFocus()
    await user.keyboard('{ArrowLeft}')
    expect(screen.getByRole('tab', { name: 'Histórico' })).toHaveAttribute('aria-selected', 'true')
    await user.keyboard('{Home}')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Conteúdo de resumo')
  })

  it('clicar numa aba mostra o conteúdo dela', async () => {
    const user = userEvent.setup()
    render(<Example />)
    await user.click(screen.getByRole('tab', { name: 'Pessoas' }))
    expect(screen.getByRole('tabpanel', { name: 'Pessoas' })).toHaveTextContent('Conteúdo de pessoas')
  })
})
