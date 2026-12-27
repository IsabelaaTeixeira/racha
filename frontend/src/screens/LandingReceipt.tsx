import { cx } from '../components/ui/cx.ts'
import { DEFAULT_SERVICE_FEE, formatMoney, serviceFee } from '../money.ts'

// O exemplo da página inicial no computador (opção "a conta rachada", 27/12/2026): uma conta de
// bar rasgada ao meio, como o R do ícone. Em cima, o que a mesa pediu; embaixo, a parte de cada
// um. É um desenho, e não uma conta de verdade: o leitor de tela lê só a descrição.

const ORDERS = [
  { name: '8 chopes', amount: 96_00 },
  { name: 'Porção de mandioca', amount: 38_00 },
  { name: 'Porção de pastel', amount: 34_00 },
  { name: '2 caldinhos', amount: 28_00 },
]
const PAYER = 'Ana'
const OTHERS = [
  { name: 'Bia', paid: true },
  { name: 'Caio', paid: true },
  { name: 'Duda', paid: false },
]

const SUBTOTAL = ORDERS.reduce((sum, order) => sum + order.amount, 0)
const FEE = serviceFee(SUBTOTAL, DEFAULT_SERVICE_FEE)
const TOTAL = SUBTOTAL + FEE
const PEOPLE = OTHERS.length + 1
const SHARE = TOTAL / PEOPLE

// Tudo em "em": o papel inteiro cresce e encolhe com a janela, na largura e na altura
const SIZE = 'text-[clamp(12px,min(1.3vw,2.05vh),26px)]'
// O rasgo é o mesmo nas duas metades: o que falta numa ponta sobra na outra
const TEAR_TOP =
  '[clip-path:polygon(0_0,100%_0,100%_calc(100%-2.6em),71%_calc(100%-1em),58%_calc(100%-2.3em),40%_calc(100%-0.2em),25%_calc(100%-1.7em),0_calc(100%-0.4em))]'
const TEAR_BOTTOM = '[clip-path:polygon(0_2.2em,25%_0.9em,40%_2.4em,58%_0.3em,71%_1.6em,100%_0,100%_100%,0_100%)]'

const ROW = 'flex items-center justify-between gap-[1em]'
const LINE = 'border-b-2 border-dashed border-line'
const BIG = 'font-display text-[1.5em] leading-[1.2] font-extrabold'

export function LandingReceipt({ className }: { className?: string }) {
  const names = OTHERS.map((person) => person.name)
  const others = `${names.slice(0, -1).join(', ')} e ${names.at(-1)}`
  return (
    <div
      role="img"
      aria-label={`Exemplo: a conta do bar deu ${formatMoney(TOTAL)} e foi dividida entre ${PEOPLE} pessoas. ${others} pagam ${formatMoney(SHARE)} cada para ${PAYER}.`}
      className={cx('w-[29.5em] tabular-nums [filter:drop-shadow(0.4em_0.4em_0_var(--c-shadow))]', SIZE, className)}
    >
      <div className={cx('-translate-x-[0.7em] -rotate-[1.6deg] bg-surface px-[2.3em] pt-[1.9em] pb-[3.7em]', TEAR_TOP)}>
        <p className="m-0 font-display text-[1.7em] leading-[1.2] font-semibold">Bar de sexta</p>
        <p className="m-0 mb-[1em] text-[0.9em] text-ink-2">
          {PAYER} pagou, {PEOPLE} pessoas
        </p>
        {ORDERS.map((order) => (
          <div key={order.name} className={cx(ROW, LINE, 'py-[0.45em]')}>
            <span>{order.name}</span>
            <span>{formatMoney(order.amount)}</span>
          </div>
        ))}
        <div className={cx(ROW, LINE, 'py-[0.45em]')}>
          <span>Taxa de serviço</span>
          <span>{formatMoney(FEE)}</span>
        </div>
        <div className={cx(ROW, BIG, 'pt-[0.5em]')}>
          <span>Total</span>
          <span>{formatMoney(TOTAL)}</span>
        </div>
      </div>
      <div
        className={cx(
          '-mt-[1.1em] translate-x-[0.9em] rotate-[1.4deg] bg-surface px-[2.3em] pt-[4em] pb-[1.4em]',
          TEAR_BOTTOM,
        )}
      >
        <div className={cx(ROW, BIG, LINE, 'pb-[0.45em]')}>
          <span>Cada um paga</span>
          <span>{formatMoney(SHARE)}</span>
        </div>
        {OTHERS.map((person, index) => (
          <div key={person.name} className={cx(ROW, index < OTHERS.length - 1 && LINE, 'py-[0.6em]')}>
            <span>
              <strong className="font-semibold">{person.name}</strong> para {PAYER}
            </span>
            <span
              className={cx(
                'rounded-full px-[0.8em] py-[0.25em] text-[0.8em] font-bold',
                person.paid ? 'bg-paid-bg text-paid-text' : 'bg-owing-bg text-owing-text',
              )}
            >
              {person.paid ? 'Pagou no Pix' : 'Falta pagar'}
            </span>
          </div>
        ))}
      </div>
    </div>
  )
}
