import type { ProblemDetails, TokenResponse } from './types'

/**
 * Cliente HTTP (design.md, decisión 2): el token de acceso vive solo en memoria y el de renovación en
 * localStorage. Ante un 401 se renueva el token una vez y se reintenta la petición; si la renovación
 * falla, se cierra la sesión y la app vuelve a la pantalla de inicio de sesión.
 */

export const REFRESH_TOKEN_KEY = 'chatstream.refreshToken'

let accessToken: string | null = null
let refreshing: Promise<boolean> | null = null
const listeners = new Set<(signedIn: boolean) => void>()

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails | null

  constructor(status: number, problem: ProblemDetails | null) {
    super(problemMessage(status, problem))
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }
}

export const session = {
  /** Hay sesión si hay token de acceso en memoria o uno de renovación guardado. */
  isSignedIn: () => accessToken !== null || localStorage.getItem(REFRESH_TOKEN_KEY) !== null,

  setTokens(tokens: TokenResponse) {
    accessToken = tokens.accessToken
    localStorage.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken)
    notify(true)
  },

  /** Cierre de sesión en el cliente: borra los dos tokens. */
  clear() {
    accessToken = null
    localStorage.removeItem(REFRESH_TOKEN_KEY)
    notify(false)
  },

  subscribe(listener: (signedIn: boolean) => void) {
    listeners.add(listener)
    return () => listeners.delete(listener)
  },
}

function notify(signedIn: boolean) {
  for (const listener of listeners) listener(signedIn)
}

/** Varias peticiones que reciben 401 a la vez comparten una sola renovación. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= doRefresh().finally(() => {
    refreshing = null
  })
  return refreshing
}

async function doRefresh(): Promise<boolean> {
  const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY)
  if (!refreshToken) return false
  try {
    const response = await fetch('/api/auth/refresh', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })
    if (!response.ok) return false
    session.setTokens((await response.json()) as TokenResponse)
    return true
  } catch {
    return false
  }
}

function withAuth(init: RequestInit): RequestInit {
  const headers = new Headers(init.headers)
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
  return { ...init, headers }
}

/** fetch autenticado con renovación y un único reintento tras 401. */
export async function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  // Al recargar la página solo queda el token de renovación: se renueva antes de la primera petición.
  if (!accessToken && localStorage.getItem(REFRESH_TOKEN_KEY)) await refreshSession()

  let response = await fetch(path, withAuth(init))
  if (response.status !== 401) return response

  if (await refreshSession()) response = await fetch(path, withAuth(init))
  if (response.status === 401) session.clear()
  return response
}

/** Petición JSON: devuelve el cuerpo o lanza ApiError con el ProblemDetails de la API. */
export async function apiJson<T>(path: string, init: RequestInit = {}): Promise<T> {
  const response = await apiFetch(path, jsonInit(init))
  if (!response.ok) throw new ApiError(response.status, await readProblem(response))
  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

export function jsonInit(init: RequestInit): RequestInit {
  if (init.body === undefined) return init
  const headers = new Headers(init.headers)
  headers.set('Content-Type', 'application/json')
  return { ...init, headers }
}

export async function readProblem(response: Response): Promise<ProblemDetails | null> {
  try {
    return (await response.json()) as ProblemDetails
  } catch {
    return null
  }
}

/** Mensaje para el usuario: primero los errores de validación, luego el detalle, luego uno genérico. */
export function problemMessage(status: number, problem: ProblemDetails | null): string {
  const validation = problem?.errors ? Object.values(problem.errors).flat() : []
  if (validation.length > 0) return validation.join(' ')
  if (problem?.detail) return problem.detail
  if (status === 404) return 'No se encontró el recurso solicitado.'
  if (status === 401) return 'Tu sesión ha caducado. Vuelve a iniciar sesión.'
  return 'Algo salió mal. Inténtalo de nuevo.'
}

// --- Autenticación (rutas anónimas: sin token ni renovación) ---

export async function login(email: string, password: string): Promise<void> {
  const response = await fetch('/api/auth/login', jsonInit({ method: 'POST', body: JSON.stringify({ email, password }) }))
  if (!response.ok) throw new ApiError(response.status, await readProblem(response))
  session.setTokens((await response.json()) as TokenResponse)
}

export async function register(email: string, password: string): Promise<void> {
  const response = await fetch('/api/auth/register', jsonInit({ method: 'POST', body: JSON.stringify({ email, password }) }))
  if (!response.ok) throw new ApiError(response.status, await readProblem(response))
}

export function logout() {
  session.clear()
}

/** Solo para tests: estado limpio entre casos. */
export function resetClientForTests() {
  accessToken = null
  refreshing = null
  listeners.clear()
  localStorage.clear()
}
