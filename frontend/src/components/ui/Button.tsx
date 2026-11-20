import type { ComponentProps, ReactNode } from 'react'
import { cx } from './cx.ts'

// Com ref: no React 19, ela chega como uma propriedade comum
type NativeButtonProps = ComponentProps<'button'>

// Botão grande, de largura total, com a sombra "carimbo" (.btn no protótipo).
// "primary" é o mostarda da ação principal de cada tela.
const BUTTON_VARIANTS = {
  primary: 'bg-mustard text-on-mustard shadow-button-primary',
  blue: 'bg-blue text-on-blue shadow-button',
  light: 'bg-surface text-ink shadow-button',
  danger: 'bg-danger text-on-danger shadow-button',
} as const

export type ButtonVariant = keyof typeof BUTTON_VARIANTS

export function Button({
  variant = 'primary',
  type = 'button',
  className,
  ...props
}: NativeButtonProps & { variant?: ButtonVariant }) {
  return (
    <button
      type={type}
      className={cx(
        'flex h-14 w-full cursor-pointer items-center justify-center gap-1 rounded-sm border-2 border-border text-[17px] font-bold',
        BUTTON_VARIANTS[variant],
        'disabled:cursor-not-allowed disabled:border-border-option disabled:bg-disabled disabled:text-on-disabled disabled:shadow-none',
        className,
      )}
      {...props}
    />
  )
}

// Botão pequeno, ao lado de um texto (.btn-peq). "pay" é o "Pagar" das dívidas.
export function SmallButton({
  variant = 'neutral',
  type = 'button',
  className,
  ...props
}: NativeButtonProps & { variant?: 'neutral' | 'pay' }) {
  return (
    <button
      type={type}
      className={cx(
        'h-11 shrink-0 cursor-pointer rounded-sm border-2 border-border px-3.5 text-sm font-bold whitespace-nowrap',
        variant === 'pay' ? 'bg-mustard text-on-mustard shadow-pay' : 'bg-background text-ink',
        'disabled:cursor-not-allowed disabled:bg-disabled disabled:text-on-disabled disabled:shadow-none',
        className,
      )}
      {...props}
    />
  )
}

// Ação secundária com cara de link (.link e .link-peq)
export function LinkButton({
  size = 'md',
  type = 'button',
  className,
  ...props
}: NativeButtonProps & { size?: 'md' | 'sm' }) {
  return (
    <button
      type={type}
      className={cx(
        'cursor-pointer border-0 bg-transparent px-0 font-bold text-link underline hover:text-link-hover',
        size === 'md' ? 'py-2.5 text-[15px]' : 'py-2 text-left text-[13px]',
        className,
      )}
      {...props}
    />
  )
}

// Botão quadrado só com ícone (.icone): voltar, fechar, configurações.
// O rótulo é obrigatório porque é o único nome que o leitor de tela anuncia.
export function IconButton({
  label,
  type = 'button',
  className,
  children,
  ...props
}: Omit<NativeButtonProps, 'aria-label'> & { label: string; children: ReactNode }) {
  return (
    <button
      type={type}
      aria-label={label}
      className={cx(
        'flex size-11 shrink-0 cursor-pointer items-center justify-center rounded-sm border-2 border-border bg-surface p-0 text-ink shadow-icon',
        className,
      )}
      {...props}
    >
      {children}
    </button>
  )
}

// Botão discreto só com ícone, sem borda (.tirar): tirar uma pessoa ou um item
export function GhostIconButton({
  label,
  type = 'button',
  className,
  children,
  ...props
}: Omit<NativeButtonProps, 'aria-label'> & { label: string; children: ReactNode }) {
  return (
    <button
      type={type}
      aria-label={label}
      className={cx(
        'flex size-11 shrink-0 cursor-pointer items-center justify-center border-0 bg-transparent text-ink-2',
        className,
      )}
      {...props}
    >
      {children}
    </button>
  )
}
