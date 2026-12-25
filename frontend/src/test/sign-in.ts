import { screen } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'

// Entra pelo e-mail digitando o código, sem sair da página (a API simulada precisa de
// POST /api/auth/email/link e POST /api/auth/email/code)
export async function signInWithCode(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: 'Receber link no e-mail' }))
  await user.type(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' }), 'lia@exemplo.com')
  await user.click(screen.getByRole('button', { name: 'Mandar o link' }))
  await user.type(await screen.findByRole('textbox', { name: 'Ou digite o código' }), '123456')
  await user.click(screen.getByRole('button', { name: 'Entrar' }))
}
