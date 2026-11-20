import { api } from './client.ts'

export type User = { id: string; email: string; name: string | null }
export type LoginResponse = { user: User; created: boolean }
export type Providers = { google: boolean }

export const accountsApi = {
  providers: () => api<Providers>('/api/auth/providers'),
  requestLink: (email: string) => api<void>('/api/auth/email/link', { method: 'POST', body: { email } }),
  verifyLink: (token: string) => api<LoginResponse>('/api/auth/email/verify', { method: 'POST', body: { token } }),
  verifyCode: (email: string, code: string) =>
    api<LoginResponse>('/api/auth/email/code', { method: 'POST', body: { email, code } }),
  me: () => api<User>('/api/me'),
  updateName: (name: string) => api<User>('/api/me', { method: 'PATCH', body: { name } }),
  logout: () => api<void>('/api/auth/logout', { method: 'POST' }),
  logoutAll: () => api<void>('/api/auth/logout-all', { method: 'POST' }),
}

// A mesma regra da API: um @ e um domínio com ponto, sem espaços
const EMAIL_SHAPE = /^[^\s@]{1,64}@[^\s@]+\.[^\s@]+$/

export function isEmail(value: string): boolean {
  const email = value.trim()
  return email.length <= 254 && EMAIL_SHAPE.test(email)
}

export const NAME_MAX_LENGTH = 60

// O código de 6 dígitos do e-mail de login. A pessoa pode digitar com espaço ("123 456").
export const LOGIN_CODE_LENGTH = 6

export function codeDigits(value: string): string {
  return value.replace(/\D/g, '')
}
