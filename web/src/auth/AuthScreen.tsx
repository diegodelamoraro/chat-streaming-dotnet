import { type FormEvent, useState } from 'react'
import { login, register } from '../api/client'
import { type Mode, PASSWORD_RULES, validateCredentials } from './validation'

export function AuthScreen() {
  const [mode, setMode] = useState<Mode>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  function switchMode(next: Mode) {
    setMode(next)
    setError(null)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    const problem = validateCredentials(mode, email, password)
    if (problem) {
      setError(problem)
      return
    }
    setBusy(true)
    setError(null)
    try {
      // Tras registrarse se inicia sesión directamente con las mismas credenciales.
      if (mode === 'register') await register(email.trim(), password)
      await login(email.trim(), password)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo conectar con el servidor.')
      setBusy(false)
    }
  }

  return (
    <main className="auth">
      <form className="auth-card" onSubmit={submit} noValidate>
        <h1>ChatStream</h1>
        <div className="auth-tabs" role="tablist">
          <button type="button" role="tab" aria-selected={mode === 'login'} onClick={() => switchMode('login')}>
            Iniciar sesión
          </button>
          <button type="button" role="tab" aria-selected={mode === 'register'} onClick={() => switchMode('register')}>
            Crear cuenta
          </button>
        </div>

        <label>
          Email
          <input type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
        </label>
        <label>
          Contraseña
          <input
            type="password"
            autoComplete={mode === 'login' ? 'current-password' : 'new-password'}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            required
          />
        </label>
        {mode === 'register' && <p className="hint">{PASSWORD_RULES}</p>}

        {error && (
          <p className="alert" role="alert">
            {error}
          </p>
        )}

        <button type="submit" className="primary" disabled={busy}>
          {busy ? 'Un momento…' : mode === 'login' ? 'Entrar' : 'Crear cuenta y entrar'}
        </button>
      </form>
    </main>
  )
}
