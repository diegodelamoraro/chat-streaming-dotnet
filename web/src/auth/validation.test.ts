import { describe, expect, it } from 'vitest'
import { validateCredentials } from './validation'

describe('validateCredentials', () => {
  it('pide un email válido', () => {
    expect(validateCredentials('login', 'ana', 'x')).toBe('Escribe un email válido.')
  })

  it('en el registro exige 8 caracteres con letra y número', () => {
    expect(validateCredentials('register', 'ana@example.com', 'corta1')).toContain('Mínimo 8 caracteres')
    expect(validateCredentials('register', 'ana@example.com', 'sinnumeros')).toContain('Mínimo 8 caracteres')
    expect(validateCredentials('register', 'ana@example.com', '12345678')).toContain('Mínimo 8 caracteres')
    expect(validateCredentials('register', 'ana@example.com', 'clave-segura-1')).toBeNull()
  })

  it('en el inicio de sesión no aplica las reglas de contraseña, solo que no esté vacía', () => {
    expect(validateCredentials('login', 'ana@example.com', '')).toBe('Escribe tu contraseña.')
    expect(validateCredentials('login', 'ana@example.com', 'x')).toBeNull()
  })
})
