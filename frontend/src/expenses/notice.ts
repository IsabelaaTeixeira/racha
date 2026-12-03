// O aviso que uma tela deixa para a tela do racha depois de lançar, editar ou apagar uma conta
// ("Conta salva: Pizza."), de marcar ou apagar um pagamento ou de mexer na comanda, com o que o "Desfazer" precisa.
// Vai no estado do histórico do navegador, não no endereço, e aparece uma vez só.
export type NoticeUndo = { expenseId: string; version: number } | { paymentId: string } | { orderId: string; version: number }
export type ExpenseNotice = { text: string; undo?: NoticeUndo }

function undoOf(undo: unknown): NoticeUndo | undefined {
  if (!undo || typeof undo !== 'object') return undefined
  if ('paymentId' in undo && typeof undo.paymentId === 'string') return { paymentId: undo.paymentId }
  if ('orderId' in undo && typeof undo.orderId === 'string' && 'version' in undo && typeof undo.version === 'number') {
    return { orderId: undo.orderId, version: undo.version }
  }
  if ('expenseId' in undo && typeof undo.expenseId === 'string' && 'version' in undo && typeof undo.version === 'number') {
    return { expenseId: undo.expenseId, version: undo.version }
  }
  return undefined
}

export function noticeOf(state: unknown): ExpenseNotice | null {
  if (!state || typeof state !== 'object' || !('expenseNotice' in state)) return null
  const notice = state.expenseNotice
  if (!notice || typeof notice !== 'object' || !('text' in notice) || typeof notice.text !== 'string') return null
  const undo = undoOf('undo' in notice ? notice.undo : undefined)
  return undo ? { text: notice.text, undo } : { text: notice.text }
}

export function noticeState(notice: ExpenseNotice): { expenseNotice: ExpenseNotice } {
  return { expenseNotice: notice }
}
