import { RachaMark } from '../components/ui/index.ts'
import { useGoogleSignIn } from '../session/signIn.ts'
import { SignInButtons, SiteFooter, TermsNotice } from './SiteParts.tsx'

const STEPS = [
  { title: 'Lança', text: 'Cada um anota o que pagou: o bar, a viagem, as contas da casa.' },
  { title: 'Calcula', text: 'O Racha mostra quem deve quanto a quem, com as dívidas já simplificadas.' },
  { title: 'Acerta', text: 'O Pix sai pronto, com QR code. Quem não tem conta acompanha por um link.' },
]

// A página inicial pública: quem abre o site no navegador sem ter entrado (decisões de
// 23/12/2026). É a opção "faixa azulejo": no celular, a faixa azul fica no topo; no computador,
// ela ocupa a metade da esquerda. Os botões de entrar já ficam aqui, sem uma tela a mais.
export function LandingScreen() {
  const google = useGoogleSignIn()
  return (
    <div className="flex min-h-dvh flex-col bg-background text-ink lg:flex-row">
      <header className="border-b-2 border-border bg-azulejo px-6 py-7 text-on-azulejo lg:flex lg:w-[42%] lg:shrink-0 lg:flex-col lg:justify-center lg:border-r-2 lg:border-b-0 lg:px-12 lg:py-18 xl:w-[600px] xl:px-16">
        <div className="mx-auto flex w-full max-w-[480px] flex-col gap-1.5 lg:mx-0 lg:max-w-none lg:gap-3">
          <RachaMark className="-ml-1.5 size-20 lg:-ml-2.5 lg:size-32" />
          <h1 className="m-0 font-display text-[56px] leading-none font-extrabold lg:text-[88px] xl:text-[120px]">Racha</h1>
          <p className="m-0 font-display text-[22px] font-semibold lg:text-[28px] xl:text-[34px]">A conta, sem treta.</p>
        </div>
      </header>
      <div className="mx-auto flex w-full max-w-[528px] flex-1 flex-col px-6 lg:mx-0 lg:max-w-none lg:min-w-0 lg:px-12 xl:px-20">
        <main className="flex flex-1 flex-col gap-6 py-6 lg:max-w-[480px] lg:justify-center lg:gap-9 lg:py-12">
          <ol className="m-0 flex list-none flex-col gap-4 p-0 lg:gap-5">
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
          <div className="flex flex-col gap-3">
            <SignInButtons google={google} />
            <TermsNotice action="entrar" className="mt-1 text-center lg:text-left" />
          </div>
        </main>
        <SiteFooter className="lg:mb-4" />
      </div>
    </div>
  )
}
