// Tipos de la API de ChatStream (camelCase, enums como texto).

export interface TokenResponse {
  tokenType: string
  accessToken: string
  expiresIn: number
  refreshToken: string
}

/** RFC 9457. En errores de validación, `errors` agrupa los mensajes por campo o código. */
export interface ProblemDetails {
  title?: string
  detail?: string
  status?: number
  errors?: Record<string, string[]>
}

export type MessageRole = 'user' | 'assistant'
export type MessageStatus = 'completed' | 'generating' | 'cancelled' | 'error' | 'rejected' | 'truncated'

export interface Conversation {
  id: string
  title: string
  titleIsCustom: boolean
  modelId: string
  createdAt: string
  lastActivityAt: string
  inputTokens: number
  outputTokens: number
  costUsd: number
}

export interface ConversationPage {
  items: Conversation[]
  page: number
  pageSize: number
  hasMore: boolean
}

export interface Message {
  id: string
  role: MessageRole
  content: string
  status: MessageStatus
  createdAt: string
  modelId: string | null
  inputTokens: number | null
  outputTokens: number | null
  costUsd: number | null
}

export interface ConversationDetail {
  conversation: Conversation
  messages: Message[]
}

export interface Model {
  id: string
  displayName: string
  provider: string
  inputPricePerMillion: number
  outputPricePerMillion: number
  isDefault: boolean
}

export interface ModelsResponse {
  defaultModelId: string
  models: Model[]
}

export interface UsagePeriod {
  responses: number
  inputTokens: number
  outputTokens: number
  costUsd: number
}

export interface UsageSummary {
  total: UsagePeriod
  currentMonth: UsagePeriod
  monthStart: string
}

// Eventos SSE de POST /api/conversations/{id}/messages.
export interface DeltaEvent {
  text: string
}

export interface DoneEvent {
  messageId: string
  status: 'completed' | 'truncated' | 'rejected'
  inputTokens: number | null
  outputTokens: number | null
  costUsd: number | null
}

export interface ErrorEvent {
  messageId: string
  message: string
}

export const DEFAULT_TITLE = 'Nueva conversación'
