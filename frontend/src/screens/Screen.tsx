import type { ReactNode } from 'react'
import { ChevronLeftIcon, IconButton, UserIcon } from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { navigate } from '../router/router.ts'

// Uma tela do app, com as partes do protótipo: o topo (.topo), o corpo (.corpo), que rola,
// e o rodapé (.rodape) com as ações. Ocupa a altura toda e, numa tela larga, fica no
// centro com a largura de um celular grande.
export function Screen({
  header,
  footer,
  bodyClassName,
  children,
}: {
  header?: ReactNode
  footer?: ReactNode
  bodyClassName?: string
  children: ReactNode
}) {
  return (
    <div className="mx-auto flex min-h-dvh w-full max-w-[480px] flex-col bg-background text-ink">
      {header && <header className="flex flex-col gap-3.5 px-5 pt-5">{header}</header>}
      <main className="flex flex-1 flex-col">
        <div className={cx('flex flex-1 flex-col gap-4 pt-5 pr-6 pb-3 pl-5', bodyClassName)}>{children}</div>
        {footer && <div className="flex flex-col gap-3 pt-3 pr-6 pb-6 pl-5">{footer}</div>}
      </main>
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
      <span className="flex-grow text-[15px] font-semibold">{title}</span>
    </div>
  )
}

// A marca do app no topo. É um texto, não o título da tela (o h1 é a pergunta de cada tela)
function Brand() {
  return <p className="m-0 font-display text-[28px] font-extrabold">Racha</p>
}

// Topo do início: o nome do app e o perfil
export function HomeHeader() {
  return (
    <div className="flex min-h-11 items-center justify-between gap-3">
      <Brand />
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
      <Brand />
    </div>
  )
}
