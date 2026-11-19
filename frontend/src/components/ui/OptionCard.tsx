import type { ReactNode } from 'react'
import { cx } from './cx.ts'

// Opção de escolha única em forma de cartão (.opc): "Como dividir?", "Quem pagou?".
// Usa um rádio de verdade, então o teclado e o leitor de tela já tratam o grupo;
// o cartão inteiro é o rótulo, e a área de toque é a do cartão.
export function OptionCard({
  name,
  value,
  checked,
  onChange,
  children,
  description,
  className,
}: {
  name: string
  value: string
  checked: boolean
  onChange: (value: string) => void
  children: ReactNode
  description?: ReactNode
  className?: string
}) {
  return (
    <label
      data-surface={checked ? 'blue-soft' : undefined}
      className={cx(
        'flex min-h-14 cursor-pointer items-center gap-3.5 rounded-sm border-2 px-3.5 py-2.5',
        checked ? 'border-border bg-blue-soft shadow-selected' : 'border-border-option bg-surface',
        className,
      )}
    >
      <input
        type="radio"
        name={name}
        value={value}
        checked={checked}
        onChange={() => onChange(value)}
        className="m-0 size-[22px] shrink-0 accent-blue-stroke"
      />
      <span className="flex min-w-0 flex-col gap-0.5">
        <span className="text-base font-bold">{children}</span>
        {description && <span className="text-[13px] text-ink-2">{description}</span>}
      </span>
    </label>
  )
}

// O mesmo cartão com uma caixa de marcar, para confirmações como "Fulano me passou
// esta chave e autorizou". Texto um pouco menor, como no protótipo.
export function CheckCard({
  checked,
  onChange,
  children,
  className,
}: {
  checked: boolean
  onChange: (checked: boolean) => void
  children: ReactNode
  className?: string
}) {
  return (
    <label
      data-surface={checked ? 'blue-soft' : undefined}
      className={cx(
        'flex min-h-14 cursor-pointer items-center gap-3.5 rounded-sm border-2 px-3.5 py-2.5',
        checked ? 'border-border bg-blue-soft shadow-selected' : 'border-border-option bg-surface',
        className,
      )}
    >
      <input
        type="checkbox"
        checked={checked}
        onChange={(event) => onChange(event.target.checked)}
        className="m-0 size-[22px] shrink-0 accent-blue-stroke"
      />
      <span className="text-[15px] font-semibold">{children}</span>
    </label>
  )
}
