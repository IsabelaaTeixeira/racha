import { useMemo } from 'react'
import encodeQR from 'qr'

// O QR code do Pix (.qr do protótipo). Fica sempre claro, nos dois temas: muitos leitores de QR
// dos apps de banco não leem o código invertido (claro sobre escuro). A biblioteca devolve a
// grade de pontos, e o desenho é montado aqui, sem inserir HTML pronto na página.
const PAPER = '#F5EEDF'
const INK = '#2B2118'

export function QrCode({ text, label, size = 220 }: { text: string; label: string; size?: number }) {
  const grid = useMemo(() => encodeQR(text, 'raw', { ecc: 'medium', border: 2 }), [text])
  const length = grid.length
  const path = useMemo(
    () => grid.flatMap((row, y) => row.map((dark, x) => (dark ? `M${x} ${y}h1v1h-1z` : ''))).join(''),
    [grid],
  )
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox={`0 0 ${length} ${length}`}
      width={size}
      height={size}
      shapeRendering="crispEdges"
      className="rounded-sm border-2 border-border"
    >
      <rect width={length} height={length} fill={PAPER} />
      <path d={path} fill={INK} />
    </svg>
  )
}
