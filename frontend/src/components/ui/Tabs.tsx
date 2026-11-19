import { useRef, type KeyboardEvent, type ReactNode } from 'react'
import { cx } from './cx.ts'

export type TabItem<T extends string> = { id: T; label: string }

// Abas do racha (Resumo, Contas, Pessoas, Histórico), no padrão de abas da WAI-ARIA:
// só a aba ativa entra na ordem do Tab; as setas trocam de aba, e Home e End vão
// para a primeira e a última. Trocar de aba pelo teclado já mostra o conteúdo dela.
export function Tabs<T extends string>({
  items,
  value,
  onChange,
  label,
  idPrefix,
  className,
}: {
  items: ReadonlyArray<TabItem<T>>
  value: T
  onChange: (id: T) => void
  label: string
  idPrefix: string
  className?: string
}) {
  const refs = useRef(new Map<T, HTMLButtonElement>())

  function select(index: number) {
    const item = items[(index + items.length) % items.length]
    onChange(item.id)
    refs.current.get(item.id)?.focus()
  }

  function onKeyDown(event: KeyboardEvent<HTMLButtonElement>, index: number) {
    const moves: Record<string, number> = {
      ArrowRight: index + 1,
      ArrowLeft: index - 1,
      Home: 0,
      End: items.length - 1,
    }
    if (!(event.key in moves)) return
    event.preventDefault()
    select(moves[event.key])
  }

  return (
    <div role="tablist" aria-label={label} className={cx('flex border-b-2 border-border-option', className)}>
      {items.map((item, index) => {
        const selected = item.id === value
        return (
          <button
            key={item.id}
            ref={(element) => {
              if (element) refs.current.set(item.id, element)
              else refs.current.delete(item.id)
            }}
            type="button"
            role="tab"
            id={tabId(idPrefix, item.id)}
            aria-selected={selected}
            aria-controls={panelId(idPrefix, item.id)}
            tabIndex={selected ? 0 : -1}
            onClick={() => onChange(item.id)}
            onKeyDown={(event) => onKeyDown(event, index)}
            className={cx(
              '-mb-0.5 h-11 flex-1 cursor-pointer border-0 border-b-[3px] bg-transparent px-0.5 text-sm',
              selected ? 'border-blue-stroke font-bold text-ink' : 'border-transparent font-semibold text-ink-2',
            )}
          >
            {item.label}
          </button>
        )
      })}
    </div>
  )
}

// Conteúdo de uma aba, ligado à aba pelo mesmo prefixo
export function TabPanel({
  idPrefix,
  tab,
  className,
  children,
}: {
  idPrefix: string
  tab: string
  className?: string
  children: ReactNode
}) {
  return (
    <div role="tabpanel" id={panelId(idPrefix, tab)} aria-labelledby={tabId(idPrefix, tab)} tabIndex={0} className={className}>
      {children}
    </div>
  )
}

function tabId(prefix: string, id: string) {
  return `${prefix}-aba-${id}`
}

function panelId(prefix: string, id: string) {
  return `${prefix}-painel-${id}`
}
