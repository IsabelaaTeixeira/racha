import { cx } from './cx.ts'

// Progresso de um fluxo em passos (.passo e .barra): "PASSO 2 DE 4" e uma barra
// com um segmento por passo. O texto é o que o leitor de tela lê; a barra é desenho.
// "label" troca o texto, como o "RESUMO" do fim da conta nova.
export function StepProgress({
  current,
  total,
  label,
  className,
}: {
  current: number
  total: number
  label?: string
  className?: string
}) {
  return (
    <div className={cx('flex flex-col gap-2', className)}>
      <p className="m-0 text-xs font-bold tracking-[1.2px] text-ink-2">{label ?? `PASSO ${current} DE ${total}`}</p>
      <div aria-hidden="true" className="flex gap-1.5">
        {Array.from({ length: total }, (_, index) => (
          <span
            key={index}
            className={cx(
              'h-2 flex-1 rounded-[1px] border',
              index < current ? 'border-segment-border-on bg-blue-stroke' : 'border-segment-border-off bg-segment-off',
            )}
          />
        ))}
      </div>
    </div>
  )
}
