export type Mode = 'login' | 'register'

export const PASSWORD_RULES = 'Mínimo 8 caracteres, con al menos una letra y un número.'

/** Comprobación previa en el cliente; la API valida de nuevo y sus mensajes son los que mandan. */
export function validateCredentials(mode: Mode, email: string, password: string): string | null {
  if (!/^\S+@\S+\.\S+$/.test(email.trim())) return 'Escribe un email válido.'
  if (mode === 'register' && (password.length < 8 || !/\p{L}/u.test(password) || !/\d/.test(password))) {
    return `La contraseña no es válida. ${PASSWORD_RULES}`
  }
  if (password.length === 0) return 'Escribe tu contraseña.'
  return null
}
