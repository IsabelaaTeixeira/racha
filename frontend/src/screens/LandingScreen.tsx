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
//
// No computador (27/12/2026), as metades são iguais e cada uma tem o conteúdo no centro; o R, o
// nome e a frase ficam centralizados entre si. As medidas são em "em", a partir de uma letra que
// cresce com a largura e a altura da janela: num monitor grande, nada fica pequeno nem encostado
// num canto. A margem negativa do R compensa a folga que o desenho tem em volta.
export function LandingScreen() {
  const google = useGoogleSignIn()
  return (
    <div className="flex min-h-dvh flex-col bg-background text-ink lg:grid lg:grid-cols-2">
      <header className="border-b-2 border-border bg-azulejo px-6 py-7 text-on-azulejo lg:flex lg:items-center lg:justify-center lg:border-r-2 lg:border-b-0">
        <div className="mx-auto flex w-full max-w-[480px] flex-col gap-1.5 lg:mx-0 lg:w-auto lg:max-w-none lg:items-center lg:gap-[0.1em] lg:text-[clamp(80px,min(9.5vw,18.3vh),240px)]">
          <RachaMark className="-ml-1.5 size-20 lg:-mt-[0.2em] lg:ml-0 lg:size-[1.2em]" />
          <h1 className="m-0 font-display text-[56px] leading-none font-extrabold lg:text-[1em]">Racha</h1>
          <p className="m-0 font-display text-[22px] font-semibold lg:text-[0.26em]">A conta, sem treta.</p>
        </div>
      </header>
      <div className="mx-auto flex w-full max-w-[528px] flex-1 flex-col px-6 lg:grid lg:max-w-none lg:grid-rows-[1fr_auto_1fr] lg:justify-items-center lg:px-12">
        <main className="flex flex-1 flex-col gap-6 py-6 lg:row-start-2 lg:w-full lg:max-w-[31em] lg:gap-[2.2em] lg:text-[clamp(15px,min(1.08vw,2.08vh),28px)]">
          <ol className="m-0 flex list-none flex-col gap-4 p-0 lg:gap-[1.5em]">
            {STEPS.map((step, index) => (
              <li key={step.title} className="flex items-start gap-3.5 lg:gap-[1.1em]">
                <span
                  aria-hidden="true"
                  className="flex size-9 shrink-0 items-center justify-center rounded-sm border-2 border-border bg-mustard font-display text-lg font-extrabold text-on-mustard shadow-icon lg:size-[2em] lg:text-[1.35em]"
                >
                  {index + 1}
                </span>
                <div>
                  <h2 className="m-0 font-display text-lg font-semibold lg:text-[1.4em] lg:leading-[1.2]">{step.title}</h2>
                  <p className="m-0 mt-1 text-[15px] leading-[1.45] text-ink-2 lg:text-[1em]">{step.text}</p>
                </div>
              </li>
            ))}
          </ol>
          {/* No celular, os botões descem para perto do polegar */}
          <div className="flex-1 lg:hidden" />
          <div className="flex flex-col gap-3 lg:gap-[0.9em] lg:[&>button]:h-[max(52px,3.2em)] lg:[&>button]:text-[max(17px,1em)]">
            <SignInButtons google={google} />
            <TermsNotice action="entrar" className="mt-1 text-center lg:text-left lg:text-[max(13px,0.75em)]" />
          </div>
        </main>
        <SiteFooter className="lg:row-start-3 lg:mb-4 lg:self-end lg:border-t-0" />
      </div>
    </div>
  )
}
