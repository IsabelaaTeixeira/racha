import { useState, type ReactNode } from 'react'
import { cx } from '../components/ui/cx.ts'
import { RachaMark } from '../components/ui/index.ts'
import { useGoogleSignIn } from '../session/signIn.ts'
import { BeerArt, BoatArt, CartArt, CoinArt, FriesArt, HouseArt, PizzaArt, SuitcaseArt } from './LandingArt.tsx'
import { LandingStory } from './LandingStory.tsx'
import { SignInButtons, SiteFooter, TermsNotice, TextLink } from './SiteParts.tsx'

const OCCASIONS = ['Bar', 'Viagem', 'República', 'Mercado', 'Churrasco', 'Passeio de barco', 'Aniversário', 'Uber da volta']

const USES: Array<{ title: string; text: string; art: ReactNode; className: string }> = [
  {
    title: 'Mesa de bar',
    text: 'Anota os pedidos na comanda durante a noite e fecha a conta no fim.',
    art: <BeerArt />,
    className: 'bg-mustard text-on-mustard',
  },
  { title: 'Viagem', text: 'Várias despesas em vários dias, um acerto só no fim.', art: <SuitcaseArt />, className: 'bg-scene-4' },
  { title: 'República', text: 'Aluguel, luz, internet. O saldo vai se acumulando.', art: <HouseArt />, className: 'bg-scene-3' },
  { title: 'Compras', text: 'A feira do mês dividida por igual ou por partes.', art: <CartArt />, className: 'bg-blue-soft' },
  { title: 'Passeio', text: 'O barco, o gelo e a carne, tudo no mesmo racha.', art: <BoatArt />, className: 'bg-surface' },
]

const SPLITS = ['Por igual', 'Por itens', 'Misto', 'Valor exato', 'Porcentagem', 'Por partes']

const STORY_ID = 'como-funciona'
const LINK_BUTTON =
  'flex h-14 items-center justify-center rounded-sm border-2 border-border px-6 text-[17px] font-bold no-underline shadow-button-primary'
const TITLE = 'm-0 font-display leading-[1.08] font-extrabold text-balance'

function showStory() {
  const calm = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
  document.getElementById(STORY_ID)?.scrollIntoView?.({ behavior: calm ? 'auto' : 'smooth' })
}

// A página inicial pública: quem abre o site no navegador sem ter entrado. Conta o que o Racha faz
// com uma história que acompanha a rolagem (escolha de 27/12/2026, no lugar da "faixa azulejo"
// de 23/12/2026). Quem já conhece não precisa rolar: o "Entrar" fica sempre à vista.
export function LandingScreen() {
  const google = useGoogleSignIn()
  const [paused, setPaused] = useState(false)
  return (
    <div data-paused={paused || undefined} className="landing bg-background text-ink">
      <TextLink
        to="/entrar"
        plain
        className="landing-enter fixed top-3.5 right-4 z-10 flex h-11 items-center rounded-sm border-2 border-border bg-mustard px-5 text-[15px] font-bold text-on-mustard shadow-button-primary"
      >
        Entrar
      </TextLink>
      <main>
        <section className="landing-azulejo landing-gutter grid min-h-[92svh] items-center gap-8 overflow-hidden py-16 text-on-azulejo lg:grid-cols-[1.1fr_1fr]">
          <div>
            <p className="m-0 flex items-center gap-2 font-display text-[34px] leading-none font-extrabold">
              <RachaMark className="-ml-3 size-20" />
              Racha
            </p>
            <h1 className={cx(TITLE, 'mt-4 text-[clamp(46px,6vw,130px)]')}>
              Divida a conta <span className="landing-highlight inline-block text-mustard">sem treta.</span>
            </h1>
            <p className="m-0 mt-4 max-w-[30ch] text-[clamp(21px,1.5vw,32px)] leading-normal">
              Anota quem pediu o quê, o Racha faz a conta e o Pix sai pronto.
            </p>
            <div className="mt-7 flex flex-wrap gap-3.5">
              <TextLink to="/entrar" plain className={cx(LINK_BUTTON, 'bg-mustard text-on-mustard')}>
                Começar de graça
              </TextLink>
              <button type="button" onClick={showStory} className={cx(LINK_BUTTON, 'cursor-pointer bg-surface text-ink')}>
                Ver como funciona
              </button>
            </div>
          </div>
          <HeroCollage />
        </section>

        <Occasions paused={paused} onToggle={() => setPaused((value) => !value)} />
        <LandingStory id={STORY_ID} />

        <section className="landing-gutter border-t-3 border-border py-20">
          <h2 className={cx(TITLE, 'mb-9 text-[clamp(36px,5vw,70px)]')}>Racha pra tudo.</h2>
          <div className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
            {USES.map((use) => (
              <article key={use.title} className={cx('landing-tile border-3 border-border p-6', use.className)}>
                {use.art}
                <h3 className="m-0 mt-3 font-display text-[27px] leading-tight font-extrabold">{use.title}</h3>
                <p className="m-0 mt-1 text-[17px] leading-normal text-pretty">{use.text}</p>
              </article>
            ))}
            <article className="landing-tile border-3 border-border bg-azulejo p-6 text-on-azulejo">
              <h3 className="m-0 font-display text-[27px] leading-tight font-extrabold">6 jeitos de dividir</h3>
              <ul className="m-0 mt-4 flex list-none flex-wrap gap-2.5 p-0">
                {SPLITS.map((split) => (
                  <li key={split} className="border-2 border-border bg-surface px-3.5 py-2 font-bold text-ink shadow-icon">
                    {split}
                  </li>
                ))}
              </ul>
            </article>
          </div>
        </section>

        <section className="landing-azulejo landing-gutter flex flex-col items-center gap-6 border-t-3 border-border py-20 text-on-azulejo">
          <div aria-hidden="true" className="flex gap-7">
            <BeerArt className="size-24" />
            <PizzaArt className="size-24" />
            <FriesArt className="size-24" />
          </div>
          <h2 className={cx(TITLE, 'text-center text-[clamp(38px,5vw,64px)]')}>Bora rachar?</h2>
          <div className="landing-tile flex w-full max-w-[420px] flex-col gap-3.5 rounded-md border-3 border-border bg-surface p-6 text-ink">
            <SignInButtons google={google} />
            <TermsNotice action="entrar" className="mt-1 text-center" />
          </div>
        </section>
      </main>
      <SiteFooter className="py-2 lg:[&>nav]:justify-center" />
    </div>
  )
}

// A colagem ao lado do título: a mesma conta da história, já dividida
function HeroCollage() {
  const line = 'm-0 mt-3.5 flex items-center gap-2.5 text-[17px]'
  const initial =
    'flex size-8 items-center justify-center rounded-full border-2 border-border bg-mustard font-display text-[15px] font-extrabold text-on-mustard'
  const seal = 'absolute m-0 border-3 border-border font-display font-extrabold shadow-button'
  return (
    <div aria-hidden="true" className="landing-collage text-ink">
      <div className="landing-bill border-3 border-border bg-surface p-6">
        <p className="m-0 flex justify-between border-b-2 border-dashed border-line pb-2.5 font-display text-2xl font-extrabold">
          <span>Bar de sexta</span>
          <span>R$ 187,00</span>
        </p>
        <p className={line}>
          <span className={initial}>A</span>Ana pagou <b className="ml-auto">187,00</b>
        </p>
        <p className={line}>
          <span className={initial}>B</span>Bia deve <b className="ml-auto">66,00</b>
        </p>
        <p className={line}>
          <span className={initial}>C</span>Caio deve <b className="ml-auto">52,80</b>
        </p>
      </div>
      <BeerArt />
      <FriesArt />
      <PizzaArt />
      <CoinArt />
      <p className={cx(seal, 'top-7 left-[34%] rotate-5 bg-paid-bg px-4 py-2 text-lg text-paid-text')}>Sem anúncio</p>
      <p className={cx(seal, 'bottom-5 left-[40%] -rotate-8 bg-brick px-4 py-2.5 text-2xl text-on-brick')}>É de graça!</p>
    </div>
  )
}

// A faixa que passa com as ocasiões. O botão para os movimentos da página (WCAG 2.2.2): quem pede
// menos movimento no aparelho já vê tudo parado, sem precisar dele.
function Occasions({ paused, onToggle }: { paused: boolean; onToggle: () => void }) {
  return (
    <div className="relative border-y-3 border-border bg-mustard text-on-mustard">
      <div aria-hidden="true" className="overflow-hidden whitespace-nowrap">
        {/* As mesmas palavras quatro vezes: a faixa anda metade e recomeça sem emenda à vista */}
        <div className="landing-marquee inline-flex py-3.5 font-display text-[30px] leading-tight font-extrabold">
          {[0, 1, 2, 3].flatMap((copy) =>
            OCCASIONS.map((occasion) => (
              <span key={`${copy}-${occasion}`} className="pr-7">
                {occasion} <span className="pl-5">✦</span>
              </span>
            )),
          )}
        </div>
      </div>
      <button
        type="button"
        aria-label={paused ? 'Voltar os movimentos' : 'Parar os movimentos'}
        onClick={onToggle}
        className="landing-pause absolute inset-y-0 right-0 flex w-12 cursor-pointer items-center justify-center border-0 border-l-3 border-border bg-mustard p-0 text-on-mustard"
      >
        <svg aria-hidden="true" focusable="false" viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
          <path d={paused ? 'M7 4l13 8-13 8z' : 'M6 4h4v16H6zM14 4h4v16h-4z'} />
        </svg>
      </button>
    </div>
  )
}
