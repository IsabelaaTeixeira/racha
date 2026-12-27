import { RachaMark } from '../components/ui/index.ts'
import { useGoogleSignIn } from '../session/signIn.ts'
import { LandingReceipt } from './LandingReceipt.tsx'
import { SignInButtons, SiteFooter, TermsNotice } from './SiteParts.tsx'

const STEPS = [
  { title: 'Lança', text: 'Cada um anota o que pagou: o bar, a viagem, as contas da casa.' },
  { title: 'Calcula', text: 'O Racha mostra quem deve quanto a quem, com as dívidas já simplificadas.' },
  { title: 'Acerta', text: 'O Pix sai pronto, com QR code. Quem não tem conta acompanha por um link.' },
]

// A página inicial pública: quem abre o site no navegador sem ter entrado (decisões de
// 23/12/2026). No celular é a opção "faixa azulejo": a faixa azul no topo, os três passos e os
// botões perto do polegar. No computador é "a conta rachada" (27/12/2026): o nome e os botões na
// metade azul, e um exemplo de conta dividida na outra, no lugar dos três passos.
//
// Os mesmos elementos servem às duas: no computador, a grade põe cada um na sua coluna.
export function LandingScreen() {
  const google = useGoogleSignIn()
  const blueColumn = 'lg:col-start-1 lg:mx-0 lg:w-full lg:max-w-none lg:px-[clamp(48px,7vw,180px)]'
  return (
    <div className="flex min-h-dvh flex-col bg-background text-ink lg:grid lg:grid-cols-[52%_48%] lg:grid-rows-[1fr_auto_auto_1fr]">
      <div
        aria-hidden="true"
        className="hidden border-r-2 border-border bg-azulejo lg:col-start-1 lg:row-start-1 lg:row-end-5 lg:block"
      />
      <header
        className={`border-b-2 border-border bg-azulejo px-6 py-7 text-on-azulejo lg:row-start-2 lg:border-b-0 lg:bg-transparent lg:py-0 ${blueColumn}`}
      >
        <div className="mx-auto flex w-full max-w-[480px] flex-col gap-1.5 lg:mx-0 lg:max-w-none lg:gap-[clamp(6px,1.4vh,18px)]">
          <RachaMark className="-ml-1.5 size-20 lg:-ml-[0.6vw] lg:size-[clamp(72px,min(7vw,13.5vh),180px)]" />
          <h1 className="m-0 font-display text-[56px] leading-none font-extrabold lg:text-[clamp(72px,min(9vw,17.5vh),230px)]">
            Racha
          </h1>
          <p className="m-0 font-display text-[22px] font-semibold lg:text-[clamp(26px,min(2.4vw,4.6vh),60px)] lg:leading-tight">
            A conta, sem treta.
          </p>
          <p className="m-0 hidden max-w-[27em] text-[clamp(16px,min(1.2vw,2.3vh),28px)] leading-normal text-balance lg:block">
            Lança o que cada um pagou, vê quem deve quanto a quem e acerta no Pix.
          </p>
        </div>
      </header>
      <main className="mx-auto flex w-full max-w-[528px] flex-1 flex-col gap-6 px-6 py-6 lg:contents">
        <ol className="m-0 flex list-none flex-col gap-4 p-0 lg:hidden">
          {STEPS.map((step, index) => (
            <li key={step.title} className="flex items-start gap-3.5">
              <span
                aria-hidden="true"
                className="flex size-9 shrink-0 items-center justify-center rounded-sm border-2 border-border bg-mustard font-display text-lg font-extrabold text-on-mustard shadow-icon"
              >
                {index + 1}
              </span>
              <div>
                <h2 className="m-0 font-display text-lg font-semibold">{step.title}</h2>
                <p className="m-0 mt-1 text-[15px] leading-[1.45] text-ink-2">{step.text}</p>
              </div>
            </li>
          ))}
        </ol>
        {/* No celular, os botões descem para perto do polegar */}
        <div className="flex-1 lg:hidden" />
        {/* Sobre o azul, o texto, os links e o contorno do teclado ficam creme */}
        <div
          className={`flex flex-col gap-3 lg:row-start-3 lg:pt-[clamp(20px,4vh,48px)] lg:[--c-blue-stroke:var(--c-on-azulejo)] lg:[--c-ink-3:var(--c-on-azulejo)] lg:[--c-link-hover:var(--c-on-azulejo)] lg:[--c-link:var(--c-on-azulejo)] ${blueColumn}`}
        >
          <div className="flex flex-col gap-3 lg:max-w-[640px] lg:gap-4 xl:flex-row xl:gap-5">
            <SignInButtons google={google} />
          </div>
          <TermsNotice action="entrar" className="mt-1 text-center lg:mt-2 lg:max-w-[600px] lg:text-left xl:text-sm" />
        </div>
        <LandingReceipt className="hidden lg:col-start-2 lg:row-start-1 lg:row-end-5 lg:mb-14 lg:block lg:place-self-center" />
      </main>
      <div className="mx-auto w-full max-w-[528px] px-6 lg:col-start-2 lg:row-start-4 lg:mb-3 lg:flex lg:max-w-none lg:items-end lg:justify-center">
        <SiteFooter className="lg:border-t-0" />
      </div>
    </div>
  )
}
