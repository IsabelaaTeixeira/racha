import { useId } from 'react'
import { cx } from './cx.ts'

// O R do ícone do app (public/favicon.svg), sem o quadrado azul: duas metades deslocadas,
// cada uma com a sombra escura atrás. As cores são fixas, como no ícone, nos dois temas.
const R_GLYPH =
  'M30 0V86L97 109V594L30 616V702L278 707H365Q489 707 552.0 655.5Q615 604 615 508Q615 423 564 367Q527 326 460 308Q462 307 465 306Q490 296 506.5 278.5Q523 261 536 236L604 107L660 86V0H476L386 190Q370 227 358.5 246.0Q347 265 332.0 271.0Q317 277 287 276H271V109L342 86V0ZM271 395H319Q379 395 408.5 420.5Q438 446 438 496Q438 537 415.0 560.5Q392 584 343 584H271Z'

function Glyph() {
  return (
    <>
      <path d={R_GLYPH} className="fill-azulejo-ink" transform="translate(27.292 80.5) scale(0.078 -0.078)" />
      <path d={R_GLYPH} className="fill-mustard" transform="translate(23.792 77) scale(0.078 -0.078)" />
    </>
  )
}

export function RachaMark({ className }: { className?: string }) {
  // Cada marca na página precisa dos próprios recortes; o id do React vira um id válido no url()
  const id = useId().replace(/[^a-zA-Z0-9_-]/g, '')
  return (
    <svg aria-hidden="true" focusable="false" viewBox="0 0 100 100" className={cx('block', className)}>
      <defs>
        <clipPath id={`${id}-esq`}>
          <path d="M-10 -10H57L49 30L56 45L46 62L52 110H-10Z" />
        </clipPath>
        <clipPath id={`${id}-dir`}>
          <path d="M57 -10H110V110H52L46 62L56 45L49 30Z" />
        </clipPath>
      </defs>
      <g transform="translate(-3.5 2)">
        <g clipPath={`url(#${id}-esq)`}>
          <Glyph />
        </g>
      </g>
      <g transform="translate(3.5 -2)">
        <g clipPath={`url(#${id}-dir)`}>
          <Glyph />
        </g>
      </g>
    </svg>
  )
}
