import type { ReactNode } from 'react'
import { cx } from '../components/ui/cx.ts'

// Os desenhos do site (a página inicial e as telas de entrada), feitos para o Racha: contorno grosso e sombra "carimbo". As
// cores são fixas, como no R do ícone, iguais nos dois temas. Só os traços soltos (a alça, as ondas)
// seguem a cor do texto, para não sumir no escuro. São decorativos (aria-hidden).
const INK = '#2b2118'
const PAPER = '#fffdf8'
const MUSTARD = '#e3a92b'
const YELLOW = '#f2c14e'
const BRICK = '#b8432a'

export type ArtProps = { className?: string; viewBox?: string }

function Art({ className, viewBox = '0 0 100 100', children }: ArtProps & { children: ReactNode }) {
  return (
    <svg
      aria-hidden="true"
      focusable="false"
      viewBox={viewBox}
      stroke={INK}
      strokeWidth="4"
      strokeLinejoin="round"
      strokeLinecap="round"
      fill="none"
      className={cx('art', className)}
    >
      {children}
    </svg>
  )
}

function Beer() {
  return (
    <>
      <path className="art-handle" d="M66 42h12q8 0 8 9v12q0 9-8 9H66" />
      <path d="M24 34h42v52q0 6-6 6H30q-6 0-6-6z" fill={MUSTARD} />
      <path d="M35 46v34M46 46v34M56 46v34" stroke={PAPER} />
      <path
        d="M22 36q-9-6-2-15 7-6 13-2 3-12 17-9 12-6 17 5 11 1 7 14-3 9-12 6-7 7-15 1-9 6-15-1-5 4-10 1z"
        fill={PAPER}
      />
    </>
  )
}

export function BeerArt(props: ArtProps) {
  return (
    <Art {...props}>
      <Beer />
    </Art>
  )
}

// O brinde de quando todo mundo acertou: dois chopes inclinados, um virado para o outro
export function CheersArt(props: ArtProps) {
  return (
    <Art viewBox="0 0 170 110" {...props}>
      <g transform="translate(8 8) rotate(20 45 60) translate(90 0) scale(-1 1)">
        <Beer />
      </g>
      <g transform="translate(72 8) rotate(-20 45 60)">
        <Beer />
      </g>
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
      <path className="art-handle" d="M36 28V16h28v12" stroke="currentColor" />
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

export function LetterArt(props: ArtProps) {
  return (
    <Art {...props}>
      <rect x="8" y="24" width="84" height="56" rx="5" fill={PAPER} />
      <path d="M10 28l40 30 40-30" />
      <path d="M11 77l26-27M89 77L63 50" />
      <circle cx="50" cy="60" r="11" fill={BRICK} />
    </Art>
  )
}

export function KeyArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M50 45h44v12h-7v11H76V57H50z" fill={MUSTARD} />
      <circle cx="30" cy="50" r="22" fill={MUSTARD} />
      <circle cx="30" cy="50" r="8" fill={PAPER} />
    </Art>
  )
}

export function PlaneArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M6 50L94 10 72 88 46 64z" fill={PAPER} />
      <path d="M94 10L46 64v24l12-13" fill={MUSTARD} />
    </Art>
  )
}

export function PhoneArt(props: ArtProps) {
  return (
    <Art {...props}>
      <rect x="26" y="6" width="48" height="88" rx="9" fill={BRICK} />
      <rect x="33" y="17" width="34" height="58" fill={PAPER} />
      <path d="M40 47l8 8 14-17" stroke="#2f7a4a" strokeWidth="6" />
      <circle cx="50" cy="85" r="2.5" fill={PAPER} />
    </Art>
  )
}

// O crachá de "oi, eu sou...", no primeiro nome
export function BadgeArt(props: ArtProps) {
  return (
    <Art {...props}>
      <rect x="10" y="20" width="80" height="62" rx="8" fill={BRICK} />
      <path d="M40 31h20" stroke={PAPER} strokeWidth="5" />
      <rect x="17" y="41" width="66" height="33" fill={PAPER} />
      <path d="M28 62q5-15 10-2t9-1 8 1 8-3 9-1" />
    </Art>
  )
}

// O chope que acabou e a tomada solta, para quando o Racha não abre
export function EmptyBeerArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path className="art-handle" d="M66 42h12q8 0 8 9v12q0 9-8 9H66" />
      <path d="M24 24h42v62q0 6-6 6H30q-6 0-6-6z" fill="#dbe5f0" />
      <path d="M24 78h42v8q0 6-6 6H30q-6 0-6-6z" fill={MUSTARD} />
      <path d="M35 36v32M46 36v32M56 36v32" stroke={PAPER} />
    </Art>
  )
}

export function PlugArt(props: ArtProps) {
  return (
    <Art {...props}>
      <path d="M50 64v8q0 18-20 18H6" strokeWidth="6" />
      <path d="M40 34V14M60 34V14" strokeWidth="7" />
      <path d="M28 34h44v12q0 20-22 20T28 46z" fill={MUSTARD} />
    </Art>
  )
}
