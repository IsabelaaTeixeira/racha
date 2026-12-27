import type { ReactNode } from 'react'
import { cx } from '../components/ui/cx.ts'

// Os desenhos da página inicial, feitos para o Racha: contorno grosso e sombra "carimbo". As
// cores são fixas, como no R do ícone, iguais nos dois temas. Só os traços soltos (a alça, as ondas)
// seguem a cor do texto, para não sumir no escuro. São decorativos (aria-hidden).
const INK = '#2b2118'
const PAPER = '#fffdf8'
const MUSTARD = '#e3a92b'
const YELLOW = '#f2c14e'
const BRICK = '#b8432a'

type ArtProps = { className?: string }

function Art({ className, children }: ArtProps & { children: ReactNode }) {
  return (
    <svg
      aria-hidden="true"
      focusable="false"
      viewBox="0 0 100 100"
      stroke={INK}
      strokeWidth="4"
      strokeLinejoin="round"
      strokeLinecap="round"
      fill="none"
      className={cx('landing-art', className)}
    >
      {children}
    </svg>
  )
}

export function BeerArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M66 42h12q8 0 8 9v12q0 9-8 9H66" />
      <path d="M24 34h42v52q0 6-6 6H30q-6 0-6-6z" fill={MUSTARD} />
      <path d="M35 46v34M46 46v34M56 46v34" stroke={PAPER} />
      <path
        d="M22 36q-9-6-2-15 7-6 13-2 3-12 17-9 12-6 17 5 11 1 7 14-3 9-12 6-7 7-15 1-9 6-15-1-5 4-10 1z"
        fill={PAPER}
      />
    </Art>
  )
}

export function FriesArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M30 52L24 14h10l5 38M42 50L40 7h11l1 43M55 50l6-39 11 2-7 38M66 54l12-30 9 4-12 30" fill={YELLOW} />
      <path d="M20 46q30 16 60 0l-9 46H29z" fill={BRICK} />
      <circle cx="50" cy="73" r="9" fill={PAPER} />
    </Art>
  )
}

export function PizzaArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M14 24q36-20 72 0L50 94z" fill={YELLOW} />
      <path d="M14 24q36-20 72 0l-5 10q-31-16-62 0z" fill="#c9823b" />
      <g fill={BRICK}>
        <circle cx="38" cy="42" r="7" />
        <circle cx="62" cy="46" r="7" />
        <circle cx="49" cy="66" r="6" />
      </g>
    </Art>
  )
}

export function CoinArt(props: ArtProps) {
  return (
    <Art {...props}>
      <circle cx="50" cy="50" r="42" fill={MUSTARD} />
      <circle cx="50" cy="50" r="31" />
      <text x="50" y="61" textAnchor="middle" fontSize="32" fill={INK} stroke="none" className="font-display font-extrabold">
        R$
      </text>
    </Art>
  )
}

export function SuitcaseArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M36 28V16h28v12" stroke="currentColor" />
      <rect x="12" y="28" width="76" height="60" rx="8" fill="#2f7a4a" />
      <path d="M32 30v56M68 30v56" stroke={PAPER} />
    </Art>
  )
}

export function HouseArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M18 46h64v44H18z" fill={PAPER} />
      <path d="M8 50L50 12l42 38z" fill={BRICK} />
      <path d="M41 90V66h18v24" fill="#1e4c96" />
    </Art>
  )
}

export function CartArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M8 18h14l12 48" stroke="currentColor" />
      <path d="M25 30h63L78 66H34z" fill={MUSTARD} />
      <circle cx="40" cy="82" r="8" fill={PAPER} />
      <circle cx="73" cy="82" r="8" fill={PAPER} />
    </Art>
  )
}

export function BoatArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M48 10v52H14z" fill={PAPER} />
      <path d="M56 22l28 40H56z" fill={MUSTARD} />
      <path d="M8 68h84L76 88H24z" fill={BRICK} />
      <path d="M6 95q11-8 22 0t22 0 22 0 22 0" stroke="currentColor" />
    </Art>
  )
}
