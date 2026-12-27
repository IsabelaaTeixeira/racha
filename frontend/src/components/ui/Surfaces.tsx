import type { ButtonHTMLAttributes, HTMLAttributes, ReactNode } from 'react'
import { cx } from './cx.ts'

// Cartão (.cartao): superfície clara com borda
export function Card({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cx('rounded-sm border-2 border-border bg-surface', className)} {...props} />
}

// Cartão clicável de uma lista (.cartao-racha): um racha no início, uma conta na aba Contas
export function ListCard({ type = 'button', className, ...props }: ButtonHTMLAttributes<HTMLButtonElement>) {
  return (
    <button
      type={type}
      className={cx(
        'flex w-full cursor-pointer flex-col gap-2 rounded-sm border-2 border-border bg-surface px-3.5 py-3 text-left text-ink',
        className,
      )}
      {...props}
    />
  )
}

// Bloco que pode ficar escolhido (.bloco): um item da conta na divisão por itens
export function Block({
  selected = false,
  className,
  ...props
}: HTMLAttributes<HTMLDivElement> & { selected?: boolean }) {
  return (
    <div
      data-surface={selected ? 'blue-soft' : undefined}
      className={cx(
        'rounded-sm border-2 px-3.5 pt-1.5 pb-2.5',
        selected ? 'border-border bg-blue-soft shadow-selected' : 'border-border-option bg-surface',
        className,
      )}
      {...props}
    />
  )
}

// Destaque azul do resumo (.heroi): "Você recebe R$ 154,72"
export function Hero({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      data-surface="blue"
      className={cx(
        'flex flex-col gap-1 rounded-sm border-2 border-border bg-blue px-[18px] py-4 text-on-blue shadow-hero',
        className,
      )}
      {...props}
    />
  )
}

// Explicação de um valor (.explica): "Por que esse valor?"
export function Explain({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      data-surface="blue-soft"
      className={cx('rounded-sm bg-blue-soft px-3 py-2.5 text-[13px] leading-[1.45] text-ink', className)}
      {...props}
    />
  )
}

// Caixa de confirmação de algo que não tem volta (.confirma): apagar, encerrar
export function ConfirmBox({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      className={cx('flex flex-col gap-2.5 rounded-sm border-2 border-error bg-surface px-3.5 py-3', className)}
      {...props}
    />
  )
}

// Estado vazio (.vazio): "Nenhuma conta ainda.", com um desenho numa medalha de azulejo
export function EmptyState({
  title,
  art,
  children,
  className,
}: {
  title: string
  art: ReactNode
  children?: ReactNode
  className?: string
}) {
  return (
    <div
      className={cx(
        'flex flex-col items-center gap-2 rounded-sm border-2 border-dashed border-ink-2 px-[18px] py-6 text-center',
        className,
      )}
    >
      <span aria-hidden="true" className="azulejo medallion">
        {art}
      </span>
      <p className="m-0 font-display text-xl font-semibold">{title}</p>
      {children}
    </div>
  )
}

// Linha de lista separada por tracejado (.linha)
export function Row({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      className={cx('flex min-h-[52px] items-center gap-2 border-t-2 border-dashed border-line', className)}
      {...props}
    />
  )
}

// Código para copiar (.codigo): o Pix copia e cola
export function CodeBlock({ className, ...props }: HTMLAttributes<HTMLPreElement>) {
  return (
    <pre
      className={cx(
        'm-0 rounded-sm border-2 border-dashed border-line-strong bg-background px-3 py-2.5 font-mono text-xs leading-normal break-all whitespace-pre-wrap text-ink',
        className,
      )}
      {...props}
    />
  )
}

// Aviso depois de uma ação, com desfazer (.aviso). É uma região "status", então o
// leitor de tela anuncia o texto sem tirar a pessoa do lugar.
export function Toast({
  children,
  actionLabel,
  onAction,
  className,
}: {
  children: ReactNode
  actionLabel?: string
  onAction?: () => void
  className?: string
}) {
  return (
    <div
      role="status"
      className={cx(
        'flex min-h-[52px] items-center gap-2 rounded-sm border-2 border-toast-border bg-toast-bg pr-1.5 pl-4 text-toast-text shadow-toast',
        className,
      )}
    >
      <span className="flex-grow text-sm tabular-nums">{children}</span>
      {actionLabel && onAction && (
        <button
          type="button"
          onClick={onAction}
          className="h-11 cursor-pointer border-0 bg-transparent px-2.5 text-[15px] font-bold text-mustard"
        >
          {actionLabel}
        </button>
      )}
    </div>
  )
}
