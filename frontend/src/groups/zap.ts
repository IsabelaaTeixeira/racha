import { formatMoney } from '../money.ts'

// As mensagens prontas para o WhatsApp (escolhas de 03 e 05/12/2026). O link abre o WhatsApp com
// o texto; a pessoa só escolhe a conversa e envia.
export function whatsappUrl(text: string): string {
  return `https://wa.me/?text=${encodeURIComponent(text)}`
}

// "Mandar no zap", do Resumo: o link de consulta para o grupo
export function shareMessage(racha: string, kind: 'quick' | 'ongoing', link: string, openTab: boolean): string {
  if (openTab) return `A comanda do ${racha} está aberta no Racha. Veja os pedidos: ${link}`
  if (kind === 'quick') return `A conta do ${racha} fechou no Racha. Veja quanto você deve e pague pelo Pix: ${link}`
  return `Veja quanto cada um deve no ${racha} e pague pelo Pix: ${link}`
}

// "Cobrar Diego no zap", da tela "Mostrar meu Pix"
export function chargeMessage(debtor: string, amount: number, racha: string, link: string): string {
  return `Oi, ${debtor}! Falta ${formatMoney(amount)} do ${racha}. Dá pra pagar pelo Pix aqui: ${link}`
}

// "Avisar Lia no zap", da tela de pagar: só quem recebe marca como pago
export function paidMessage(receiver: string, amount: number, racha: string): string {
  return `Oi, ${receiver}! Paguei ${formatMoney(amount)} do ${racha} pelo Pix.`
}
