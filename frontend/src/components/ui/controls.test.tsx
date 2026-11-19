import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import {
  Button,
  CheckCard,
  IconButton,
  MoneyField,
  OptionCard,
  Pill,
  SettingsIcon,
  StepProgress,
  Switch,
  Toast,
} from './index.ts'

describe('botões', () => {
  it('não enviam formulário por engano: o tipo padrão é "button"', () => {
    render(
      <form>
        <Button>Continuar</Button>
      </form>,
    )
    expect(screen.getByRole('button', { name: 'Continuar' })).toHaveAttribute('type', 'button')
  })

  it('o botão só com ícone é anunciado pelo rótulo e o ícone fica escondido', () => {
    render(
      <IconButton label="Configurações do racha">
        <SettingsIcon />
      </IconButton>,
    )
    const button = screen.getByRole('button', { name: 'Configurações do racha' })
    expect(button.querySelector('svg')).toHaveAttribute('aria-hidden', 'true')
  })

  it('desligado, não responde ao toque', async () => {
    const onClick = vi.fn()
    render(
      <Button disabled onClick={onClick}>
        Continuar
      </Button>,
    )
    await userEvent.click(screen.getByRole('button', { name: 'Continuar' }))
    expect(onClick).not.toHaveBeenCalled()
  })
})

describe('Switch', () => {
  function Example() {
    const [on, setOn] = useState(false)
    return (
      <>
        <span id="rotulo">Simplificar dívidas</span>
        <Switch checked={on} onChange={setOn} labelledBy="rotulo" />
      </>
    )
  }

  it('é um interruptor com nome, que liga e desliga pelo clique e pelo teclado', async () => {
    const user = userEvent.setup()
    render(<Example />)
    const toggle = screen.getByRole('switch', { name: 'Simplificar dívidas' })
    expect(toggle).toHaveAttribute('aria-checked', 'false')
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-checked', 'true')
    await user.keyboard(' ')
    expect(toggle).toHaveAttribute('aria-checked', 'false')
  })
})

describe('Pill', () => {
  it('anuncia se está marcada', async () => {
    function Example() {
      const [pressed, setPressed] = useState(false)
      return (
        <Pill pressed={pressed} onClick={() => setPressed(!pressed)}>
          Carla
        </Pill>
      )
    }
    render(<Example />)
    const pill = screen.getByRole('button', { name: 'Carla' })
    expect(pill).toHaveAttribute('aria-pressed', 'false')
    await userEvent.click(pill)
    expect(pill).toHaveAttribute('aria-pressed', 'true')
  })
})

describe('OptionCard e CheckCard', () => {
  it('as opções formam um grupo de rádios de verdade, escolhido pelo cartão inteiro', async () => {
    function Example() {
      const [value, setValue] = useState('igual')
      return (
        <fieldset>
          <legend>Como dividir?</legend>
          <OptionCard name="metodo" value="igual" checked={value === 'igual'} onChange={setValue} description="Todo mundo paga o mesmo.">
            Por igual
          </OptionCard>
          <OptionCard name="metodo" value="itens" checked={value === 'itens'} onChange={setValue}>
            Por itens
          </OptionCard>
        </fieldset>
      )
    }
    render(<Example />)
    expect(screen.getByRole('radio', { name: /Por igual/ })).toBeChecked()
    await userEvent.click(screen.getByText('Por itens'))
    expect(screen.getByRole('radio', { name: /Por itens/ })).toBeChecked()
    expect(screen.getByRole('radio', { name: /Por igual/ })).not.toBeChecked()
  })

  it('a caixa de marcar avisa a mudança', async () => {
    const onChange = vi.fn()
    render(
      <CheckCard checked={false} onChange={onChange}>
        A Carla autorizou
      </CheckCard>,
    )
    await userEvent.click(screen.getByRole('checkbox', { name: 'A Carla autorizou' }))
    expect(onChange).toHaveBeenCalledWith(true)
  })
})

describe('MoneyField', () => {
  it('abre o teclado numérico com vírgula e mostra o R$ fora do campo', () => {
    render(<MoneyField aria-label="Valor da conta" defaultValue="215,60" />)
    const input = screen.getByRole('textbox', { name: 'Valor da conta' })
    expect(input).toHaveAttribute('inputmode', 'decimal')
    expect(input).toHaveValue('215,60')
    expect(screen.getByText('R$')).toBeInTheDocument()
  })
})

describe('Toast', () => {
  it('é anunciado sem tirar o foco e oferece desfazer', async () => {
    const onAction = vi.fn()
    render(
      <Toast actionLabel="Desfazer" onAction={onAction}>
        Caipirinha anotada.
      </Toast>,
    )
    expect(screen.getByRole('status')).toHaveTextContent('Caipirinha anotada.')
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(onAction).toHaveBeenCalledOnce()
  })
})

describe('StepProgress', () => {
  it('diz o passo em texto e marca um segmento por passo feito', () => {
    const { container } = render(<StepProgress current={2} total={4} />)
    expect(screen.getByText('PASSO 2 DE 4')).toBeInTheDocument()
    const segments = container.querySelectorAll('[aria-hidden="true"] > span')
    expect(segments).toHaveLength(4)
    expect([...segments].filter((s) => s.className.includes('bg-blue-stroke'))).toHaveLength(2)
  })
})
