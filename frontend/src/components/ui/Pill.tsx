import type { ButtonHTMLAttributes } from 'react'
import { cx } from './cx.ts'

// Pílula de escolha (.pilula): quem pediu, quem é você, aparência.
// Anuncia "pressionado" ou não, porque marcar uma pílula não troca de tela.
export function Pill({
  pressed,
  type = 'button',
  className,
  ...props
}: Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'aria-pressed'> & { pressed: boolean }) {
  return (
    <button
      type={type}
      aria-pressed={pressed}
      className={cx(
        'h-11 cursor-pointer rounded-sm border-2 px-4 text-[15px] font-bold',
        pressed ? 'border-border bg-blue text-on-blue shadow-pill' : 'border-border-option bg-surface text-ink',
        className,
      )}
      {...props}
    />
  )
}
