import type { ReactNode } from 'react'
import { ChevronLeftIcon, IconButton, UserIcon } from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { navigate } from '../router/router.ts'
import { BadgeArt, BeerArt, CoinArt, EmptyBeerArt, KeyArt, PhoneArt, SuitcaseArt } from './Art.tsx'
import { EntryBrand } from './EntryScreen.tsx'

// O desenho em pé na borda da folha. "ground" é onde cada um termina embaixo (no quadro de 100):
// cortar o quadro ali faz o desenho pisar na borda, sem folga.
const ART = {
  quick: { Drawing: BeerArt, ground: 94 },
  ongoing: { Drawing: SuitcaseArt, ground: 90 },
  money: { Drawing: CoinArt, ground: 94 },
  key: { Drawing: KeyArt, ground: 74 },
  profile: { Drawing: BadgeArt, ground: 84 },
  phone: { Drawing: PhoneArt, ground: 96 },
  empty: { Drawing: EmptyBeerArt, ground: 94 },
}

export type ScreenArt = keyof typeof ART

// Uma tela do app (escolha de 27/12/2026, "fichário"): o topo sobre o azulejo, com um desenho, e
// a folha com o corpo, que rola, e o rodapé com as ações. No celular, a folha ocupa a largura toda
// e vai até o fim da tela; numa tela larga, fica no meio, com o azulejo em volta. As abas do racha
// ficam presas no alto da folha. O que está no topo e pode encostar no desenho leva "beside-art".
export function Screen({
  header,
  tabs,
  footer,
  art = 'money',
  bodyClassName,
  children,
}: {
  header?: ReactNode
  tabs?: ReactNode
  footer?: ReactNode
  art?: ScreenArt
  bodyClassName?: string
  children?: ReactNode
}) {
  const { Drawing, ground } = ART[art]
  return (
    <div className="screen azulejo text-ink">
      <div className="screen-column">
        <header className={cx('screen-top', tabs !== undefined && 'screen-top-tabs')}>
          <span aria-hidden="true" className="screen-art">
            <Drawing viewBox={`0 0 100 ${ground}`} />
          </span>
          <div className="relative flex flex-col gap-3.5">{header}</div>
          {tabs}
        </header>
        <main className="screen-sheet flex flex-1 flex-col bg-background">
          <div className={cx('flex flex-1 flex-col gap-4 pt-5 pr-6 pb-3 pl-5 sm:px-[30px] sm:pt-7', bodyClassName)}>{children}</div>
          {footer && <div className="flex flex-col gap-3 pt-3 pr-6 pb-6 pl-5 sm:px-[30px] sm:pb-[30px]">{footer}</div>}
        </main>
      </div>
    </div>
  )
}

// A moldura com a folha em branco, enquanto os dados da tela não chegam: sem ela, o azulejo
// piscaria a cada troca de tela
export function ScreenLoading() {
  return (
    <div className="screen azulejo">
      <div className="screen-column">
        <div className="screen-top min-h-[84px]" />
        <div className="screen-sheet flex-1 bg-background" />
      </div>
    </div>
  )
}

// Topo com voltar e o nome da tela (perfil, entrar com e-mail). Voltar leva sempre à tela
// de cima, mesmo que a pessoa tenha chegado direto por um link.
export function BackHeader({ title, backTo, backState }: { title: string; backTo: string; backState?: unknown }) {
  return (
    <div className="flex min-h-11 items-center gap-3">
      <IconButton label="Voltar" onClick={() => navigate(backTo, { state: backState })}>
        <ChevronLeftIcon />
      </IconButton>
      <span className="beside-art min-w-0 flex-grow text-[15px] leading-tight font-semibold wrap-break-word">{title}</span>
    </div>
  )
}

// Topo do início: o nome do app e o perfil. É um texto, não o título da tela (o h1 é a pergunta)
export function HomeHeader() {
  return (
    <div className="home-bar flex min-h-11 items-center justify-between gap-3">
      <p className="m-0 font-display text-[28px] font-extrabold">Racha</p>
      <IconButton label="Perfil" onClick={() => navigate('/perfil')}>
        <UserIcon />
      </IconButton>
    </div>
  )
}

// Topo das telas de quem ainda pode não conhecer o Racha (a consulta pelo link): só a marca
export function BrandHeader() {
  return (
    <div className="flex min-h-11 items-center">
      <EntryBrand />
    </div>
  )
}
