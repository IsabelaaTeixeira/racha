import type { ReactNode } from 'react'
import { cx } from './cx.ts'
import { AlertIcon, CheckIcon } from './icons.tsx'

const CHIP_VARIANTS = {
  owing: 'bg-owing-bg text-owing-text',
  paid: 'bg-paid-bg text-paid-text',
  neutral: 'bg-neutral-bg text-neutral-text',
} as const

// Situação de uma dívida (.chip): devendo, pago ou neutro. O ícone repete o sentido
// da cor, para quem não distingue as cores.
export function Chip({
  variant,
  size = 'md',
  children,
  className,
}: {
  variant: keyof typeof CHIP_VARIANTS
  size?: 'md' | 'lg'
  children: ReactNode
  className?: string
}) {
  const icon =
    variant === 'owing' ? <AlertIcon size={12} strokeWidth={3} /> : variant === 'paid' ? <CheckIcon size={12} strokeWidth={3} /> : null
  return (
    <span
      className={cx(
        'inline-flex items-center rounded-full font-bold',
        CHIP_VARIANTS[variant],
        size === 'md' ? 'gap-[5px] px-[9px] py-0.5 text-xs' : 'gap-1.5 self-start px-2.5 py-1 text-[13px] tabular-nums',
        className,
      )}
    >
      {icon}
      {children}
    </span>
  )
}

// Selo pequeno (.mini): "admin", "tem conta", "sem conta"
export function Badge({
  variant = 'neutral',
  children,
  className,
}: {
  variant?: 'neutral' | 'blue'
  children: ReactNode
  className?: string
}) {
  return (
    <span
      className={cx(
        'inline-flex rounded-full px-2 py-0.5 text-[11px] font-bold',
        variant === 'blue' ? 'bg-blue-soft text-badge-blue-text' : 'bg-neutral-bg text-neutral-text',
        className,
      )}
    >
      {children}
    </span>
  )
}

// Etiqueta do tipo de racha (.tag): RACHA RÁPIDO (mostarda) ou RACHA FIXO (azul)
export function Tag({ kind, className }: { kind: 'quick' | 'ongoing'; className?: string }) {
  return (
    <span
      className={cx(
        'rounded-xs px-2 py-[3px] text-[11px] font-bold tracking-[1px]',
        kind === 'quick' ? 'bg-mustard text-on-mustard' : 'bg-blue text-on-blue',
        className,
      )}
    >
      {kind === 'quick' ? 'RACHA RÁPIDO' : 'RACHA FIXO'}
    </span>
  )
}
