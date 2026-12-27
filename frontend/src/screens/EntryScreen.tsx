import type { ReactNode } from 'react'
import { cx } from '../components/ui/cx.ts'
import { RachaMark } from '../components/ui/RachaMark.tsx'
import {
  BadgeArt,
  BeerArt,
  CoinArt,
  EmptyBeerArt,
  FriesArt,
  KeyArt,
  LetterArt,
  PhoneArt,
  PizzaArt,
  PlaneArt,
  PlugArt,
} from './Art.tsx'

// O tema de cada tela de entrada: os desenhos em volta (os quatro primeiros nos cantos; os dois
// últimos, só numa janela larga) e a cor da folha que aparece atrás do cartão
const THEMES = {
  start: { art: [BeerArt, FriesArt, PizzaArt, CoinArt, FriesArt, BeerArt], under: 'bg-mustard' },
  email: { art: [LetterArt, KeyArt, BeerArt, PizzaArt, CoinArt, FriesArt], under: 'bg-scene-3' },
  code: { art: [PhoneArt, PlaneArt, LetterArt, BeerArt, PizzaArt, CoinArt], under: 'bg-scene-4' },
  name: { art: [BadgeArt, BeerArt, FriesArt, CoinArt, PizzaArt, BadgeArt], under: 'bg-mustard' },
  invite: { art: [BeerArt, LetterArt, FriesArt, PizzaArt, CoinArt, BeerArt], under: 'bg-scene-4' },
  offline: { art: [EmptyBeerArt, PlugArt, PlugArt, EmptyBeerArt, CoinArt, PizzaArt], under: 'bg-brick' },
}

export type EntryTheme = keyof typeof THEMES

// O fundo sozinho, enquanto a tela ainda não tem o que mostrar: o azulejo não pisca na troca
export function EntryLoading() {
  return <div className="azulejo entry-backdrop" />
}

// A marca no topo do cartão de quem pode estar vendo o Racha pela primeira vez (o convite)
export function EntryBrand() {
  return (
    <p className="m-0 flex items-center font-display text-[28px] leading-none font-extrabold">
      <RachaMark className="-my-2.5 -ml-2 size-[52px]" />
      Racha
    </p>
  )
}

// A moldura das telas de entrada (escolha de 27/12/2026, opção "mesa"): o azulejo na tela toda,
// os desenhos espalhados e o conteúdo num cartão no meio. Recebe as mesmas partes da Screen, mas
// as ações vêm logo depois do conteúdo, e não no pé da tela.
export function EntryScreen({
  theme,
  header,
  footer,
  seal,
  bodyClassName,
  children,
}: {
  theme: EntryTheme
  header?: ReactNode
  footer?: ReactNode
  seal?: string
  bodyClassName?: string
  children: ReactNode
}) {
  const { art, under } = THEMES[theme]
  return (
    <div className="entry text-ink">
      <div aria-hidden="true" className="azulejo entry-backdrop">
        {art.map((Drawing, index) => (
          <Drawing key={index} />
        ))}
      </div>
      <div className="entry-card">
        <div aria-hidden="true" className={cx('entry-under rounded-md border-3 border-border', under)} />
        <div className="entry-sheet flex flex-col gap-4 rounded-md border-3 border-border bg-surface px-[22px] py-6 sm:p-8">
          {header && <header>{header}</header>}
          <main className="flex flex-col gap-5">
            <div className={cx('flex flex-col gap-4', bodyClassName)}>{children}</div>
            {footer && <div className="flex flex-col gap-3.5">{footer}</div>}
            {seal && (
              <p className="absolute -top-6 -right-1.5 m-0 rotate-7 border-3 border-border bg-brick px-4 py-1.5 font-display text-lg font-extrabold text-on-brick shadow-button sm:-right-8 sm:text-[22px]">
                {seal}
              </p>
            )}
          </main>
        </div>
      </div>
    </div>
  )
}
