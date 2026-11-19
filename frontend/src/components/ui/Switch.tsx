import { cx } from './cx.ts'

// Interruptor liga/desliga (.interruptor, .chave e .bolinha no protótipo).
// O nome vem do texto ao lado, ligado por labelledBy; a área de toque tem 56 × 44.
export function Switch({
  checked,
  onChange,
  labelledBy,
  disabled,
  className,
}: {
  checked: boolean
  onChange: (checked: boolean) => void
  labelledBy: string
  disabled?: boolean
  className?: string
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-labelledby={labelledBy}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className={cx(
        'flex h-11 w-14 shrink-0 cursor-pointer items-center justify-center border-0 bg-transparent p-0 disabled:cursor-not-allowed',
        className,
      )}
    >
      <span
        aria-hidden="true"
        className={cx(
          'flex h-7 w-12 items-center rounded-sm border-2 border-border px-[3px]',
          checked ? 'justify-end bg-blue-stroke' : 'justify-start bg-disabled',
        )}
      >
        <span className="size-[18px] rounded-xs border border-knob-border bg-knob" />
      </span>
    </button>
  )
}
