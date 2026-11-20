import type { ComponentProps, InputHTMLAttributes, LabelHTMLAttributes } from 'react'
import { cx } from './cx.ts'

// Rótulo de campo. "question" é a pergunta grande das telas de uma pergunta só
// ("Onde é o rolê?"), que é o próprio rótulo do campo; "field" é o rótulo pequeno.
export function Label({
  variant = 'field',
  className,
  ...props
}: LabelHTMLAttributes<HTMLLabelElement> & { variant?: 'field' | 'question' }) {
  return (
    // O htmlFor que liga o rótulo ao campo chega nas props, que a análise estática não enxerga
    // oxlint-disable-next-line jsx-a11y/label-has-associated-control
    <label
      className={cx(
        variant === 'question'
          ? 'm-0 font-display text-[28px] leading-[1.2] font-extrabold'
          : 'text-sm font-semibold',
        className,
      )}
      {...props}
    />
  )
}

const TEXT_FIELD_SIZES = {
  sm: 'h-[52px] text-base',
  md: 'h-14 text-lg',
  lg: 'h-16 text-[22px] font-semibold shadow-field',
} as const

// Campo de texto (.campo). O "lg" é o campo da pergunta principal da tela.
export function TextField({
  size = 'md',
  className,
  ...props
}: Omit<ComponentProps<'input'>, 'size'> & { size?: keyof typeof TEXT_FIELD_SIZES }) {
  return (
    <input
      className={cx(
        'w-full rounded-sm border-2 border-border bg-surface px-3.5 text-ink',
        TEXT_FIELD_SIZES[size],
        className,
      )}
      {...props}
    />
  )
}

const MONEY_SIZES = {
  sm: { box: 'h-11', prefix: 'text-base', input: 'text-[15px]' },
  md: { box: 'h-[52px]', prefix: 'text-base', input: 'text-[17px]' },
  lg: { box: 'h-[76px] shadow-field', prefix: 'text-[22px]', input: 'text-[34px]' },
} as const

// Campo de valor em reais (.dinheiro): o "R$" fica fora do campo, que recebe só o número.
// O teclado do celular abre no modo numérico com vírgula.
export function MoneyField({
  size = 'md',
  className,
  ...props
}: Omit<InputHTMLAttributes<HTMLInputElement>, 'size' | 'type' | 'inputMode'> & {
  size?: keyof typeof MONEY_SIZES
}) {
  const s = MONEY_SIZES[size]
  return (
    <div
      className={cx(
        'flex items-center gap-2 rounded-sm border-2 border-border bg-surface px-3',
        s.box,
        className,
      )}
    >
      <span className={cx('font-semibold text-ink-2', s.prefix)}>R$</span>
      <input
        type="text"
        inputMode="decimal"
        autoComplete="off"
        className={cx(
          'w-full min-w-0 flex-1 border-0 bg-transparent font-bold text-ink tabular-nums',
          s.input,
        )}
        {...props}
      />
    </div>
  )
}
