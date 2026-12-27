import { useRef, type ReactNode } from 'react'
import { QrCode } from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { useScene } from '../landing/scene.ts'
import { BeerArt, CoinArt, FriesArt, PizzaArt } from './Art.tsx'

// A história da página inicial: uma noite no bar, em quatro cenas. O cartão fica parado e muda
// conforme a pessoa rola; quem anima é o CSS (styles/landing.css), a partir do data-scene.
//
// Os números são de exemplo, mas a conta fecha: os itens somam R$ 170,00, a taxa é 10%, e as
// três partes (68,20 + 66,00 + 52,80) dão os R$ 187,00.
const ITEMS = [
  { name: 'Fritas pra mesa', who: 'Aline · Bia · Caio', value: '36,00' },
  { name: 'Chopes', who: 'Bia', value: '48,00' },
  { name: 'Chopes', who: 'Caio', value: '36,00' },
  { name: 'Pizza e caipirinha', who: 'Aline', value: '50,00' },
  { name: 'Serviço 10%', who: 'na proporção', value: '17,00' },
]

const SHARES = [
  { name: 'Aline', note: 'pagou a conta toda', value: 'R$ 68,20' },
  { name: 'Bia', note: 'deve pra Aline', value: 'R$ 66,00' },
  { name: 'Caio', note: 'deve pra Aline', value: 'R$ 52,80' },
]

const SCENES: Array<{ title: string; text: string; card: ReactNode; art: ReactNode }> = [
  {
    title: 'Sexta, bar, três pessoas.',
    text: 'Cada pedido entra na comanda quando chega. Quem pediu fica anotado.',
    card: <TabCard />,
    art: (
      <>
        <BeerArt />
        <FriesArt />
        <PizzaArt />
      </>
    ),
  },
  {
    title: 'Cada um paga o seu.',
    text: 'As fritas dividem por três. O resto vai pra quem pediu, com o serviço junto.',
    card: <SharesCard />,
    art: (
      <>
        <CoinArt />
        <BeerArt />
        <CoinArt />
      </>
    ),
  },
  {
    title: 'O Pix já sai com o valor.',
    text: 'Aponta a câmera ou copia o código. O dinheiro vai direto pra Aline, sem passar pelo Racha.',
    card: <PixCard />,
    art: (
      <>
        <CoinArt />
        <CoinArt />
        <CoinArt />
      </>
    ),
  },
  {
    title: 'Seus amigos não precisam de conta.',
    text: 'Manda o link no grupo. A galera abre e vê quanto deve.',
    card: <ChatCard />,
    art: (
      <>
        <FriesArt />
        <BeerArt />
        <PizzaArt />
      </>
    ),
  },
]

function CardTitle({ value, children }: { value?: string; children: ReactNode }) {
  return (
    <p className="m-0 flex justify-between gap-3 border-b-2 border-dashed border-line pb-2.5 font-display text-[22px] leading-tight font-extrabold">
      <span>{children}</span>
      {value && <span>{value}</span>}
    </p>
  )
}

function TabCard() {
  return (
    <>
      <CardTitle value="🍻">Bar de sexta</CardTitle>
      <div>
        {ITEMS.map((item) => (
          <div key={item.name + item.who} className="landing-row flex items-center justify-between gap-3 border-b border-dashed border-line py-2">
            <span>
              {item.name}
              <span className="block text-[13px] text-ink-2">{item.who}</span>
            </span>
            <b>{item.value}</b>
          </div>
        ))}
      </div>
      <p className="m-0 mt-auto flex justify-between font-display text-2xl font-extrabold">
        <span>Total</span>
        <span>R$ 187,00</span>
      </p>
    </>
  )
}

function SharesCard() {
  return (
    <>
      <CardTitle>Quem paga o quê</CardTitle>
      <div>
        {SHARES.map((share) => (
          <div key={share.name} className="landing-row flex items-center gap-3 border-b border-dashed border-line py-3">
            <span className="flex size-10 shrink-0 items-center justify-center rounded-sm border-2 border-border bg-mustard font-display text-lg font-extrabold text-on-mustard">
              {share.name[0]}
            </span>
            <span className="flex-1">
              {share.name}
              <span className="block text-[13px] text-ink-2">{share.note}</span>
            </span>
            <b>{share.value}</b>
          </div>
        ))}
      </div>
      <p className="landing-stamp m-auto border-3 border-paid-text bg-paid-bg px-4 py-1.5 font-display text-[22px] font-extrabold text-paid-text">
        A conta fecha!
      </p>
    </>
  )
}

function PixCard() {
  return (
    <>
      <CardTitle value="R$ 66,00">Pix pra Aline</CardTitle>
      <div className="mx-auto mt-1">
        {/* Quem apontar a câmera cai no próprio site: não é um Pix de verdade */}
        <QrCode text="https://racha.dev" label="QR code de exemplo" size={232} />
      </div>
      <p className="m-0 flex h-14 items-center justify-center rounded-sm border-2 border-border bg-mustard font-bold text-on-mustard shadow-button-primary">
        Copiar código Pix
      </p>
      <p className="m-0 text-center text-[13px] text-ink-2">QR code de exemplo</p>
    </>
  )
}

function ChatCard() {
  const bubble = 'm-0 border-2 border-border p-3.5'
  return (
    <>
      <CardTitle>Grupo do bar</CardTitle>
      <p className={cx(bubble, 'self-start rounded-[14px] rounded-bl-[2px] bg-paid-bg')}>
        Fechei a conta! Vê aí quanto ficou pra cada um 👇
        <b className="block">racha.dev/r/…</b>
      </p>
      <p className={cx(bubble, 'self-end rounded-[14px] rounded-br-[2px] bg-background')}>abri aqui, nem precisei de cadastro</p>
      <p className={cx(bubble, 'self-end rounded-[14px] rounded-br-[2px] bg-background')}>pago! ✅</p>
      <p className={cx(bubble, 'self-start rounded-[14px] rounded-bl-[2px] bg-paid-bg')}>chegou aqui. sexta que vem tem mais 🍻</p>
    </>
  )
}

export function LandingStory({ id }: { id: string }) {
  const story = useRef<HTMLDivElement>(null)
  const stage = useRef<HTMLDivElement>(null)
  const current = useScene(story, stage)
  return (
    <div ref={story} id={id} data-scene={current + 1} className="landing-story">
      {/* O cartão repete, em desenho, o que os textos contam: o leitor de tela lê só os textos */}
      <div ref={stage} aria-hidden="true" className="landing-stage">
        {SCENES.map((scene, index) => (
          <div key={scene.title} className={cx('landing-deco', index === current && 'landing-on')}>
            {scene.art}
          </div>
        ))}
        <div className="landing-card">
          {SCENES.map((scene, index) => (
            <div
              key={scene.title}
              className={cx(
                'landing-layer flex flex-col gap-3 rounded-md border-2 border-border bg-surface p-[22px] text-[17px] leading-normal',
                index === current && 'landing-on',
              )}
            >
              {scene.card}
            </div>
          ))}
        </div>
      </div>
      {SCENES.map((scene, index) => (
        <section key={scene.title} data-scene-text className={cx('landing-scene', index === current && 'landing-on')}>
          <div className="w-full max-w-[24em] text-[clamp(19px,1.3vw,28px)]">
            <span
              aria-hidden="true"
              className="mb-5 flex size-16 -rotate-5 items-center justify-center border-3 border-border bg-azulejo font-display text-[34px] font-extrabold text-on-azulejo shadow-button"
            >
              {index + 1}
            </span>
            <h2 className="m-0 mb-3.5 font-display text-[clamp(28px,3.4vw,72px)] leading-[1.08] font-extrabold text-balance">
              {scene.title}
            </h2>
            <p className="m-0 leading-normal text-pretty">{scene.text}</p>
          </div>
        </section>
      ))}
    </div>
  )
}
