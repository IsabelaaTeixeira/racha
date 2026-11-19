import type { HTMLAttributes, OlHTMLAttributes } from 'react'
import { cx } from './cx.ts'

// Títulos em Bitter: h1 é a pergunta ou o nome do racha; h2, o título de um cartão
export function Heading({
  level = 1,
  className,
  ...props
}: HTMLAttributes<HTMLHeadingElement> & { level?: 1 | 2 }) {
  // O texto do título chega nas props (children), que a análise estática não enxerga
  // oxlint-disable-next-line jsx-a11y/heading-has-content
  if (level === 2) return <h2 className={cx('m-0 font-display text-lg font-extrabold', className)} {...props} />
  // oxlint-disable-next-line jsx-a11y/heading-has-content
  return <h1 className={cx('m-0 font-display text-[28px] leading-[1.2] font-extrabold', className)} {...props} />
}

// Texto de apoio (.ajuda)
export function HelpText({ className, ...props }: HTMLAttributes<HTMLParagraphElement>) {
  return <p className={cx('m-0 text-sm text-ink-2', className)} {...props} />
}

// Erro de um passo (.erro). Aparece no passo onde nasce, perto do campo.
export function ErrorText({ className, ...props }: HTMLAttributes<HTMLParagraphElement>) {
  return <p className={cx('m-0 text-sm font-semibold text-error', className)} {...props} />
}

// Passo a passo numerado (.passos): "Como pagar no app do banco"
export function StepList({ className, ...props }: OlHTMLAttributes<HTMLOListElement>) {
  return (
    <ol className={cx('m-0 flex list-decimal flex-col gap-1.5 pl-5 text-sm leading-[1.4]', className)} {...props} />
  )
}
