import type { MessageRole, MessageStatus } from '../api/types'
import { formatTokens } from '../format'
import { Cost } from '../usage/Cost'
import { Markdown } from './Markdown'

/** Avisos según el estado final de la respuesta (spec chat-streaming). */
const STATUS_NOTICES: Partial<Record<MessageStatus, { text: string; tone: 'info' | 'warn' | 'error' }>> = {
  truncated: { text: 'La respuesta está incompleta: alcanzó el límite de longitud.', tone: 'warn' },
  rejected: { text: 'El proveedor de IA rechazó generar esta respuesta.', tone: 'warn' },
  error: { text: 'La respuesta no se completó por un error.', tone: 'error' },
  cancelled: { text: 'Respuesta detenida.', tone: 'info' },
}

interface MessageBubbleProps {
  role: MessageRole
  content: string
  status: MessageStatus
  inputTokens?: number | null
  outputTokens?: number | null
  costUsd?: number | null
}

export function MessageBubble({ role, content, status, inputTokens, outputTokens, costUsd }: MessageBubbleProps) {
  const notice = STATUS_NOTICES[status]
  const generating = status === 'generating'
  const showUsage = role === 'assistant' && !generating && (inputTokens != null || costUsd != null)

  return (
    <article className={`message ${role}`} aria-busy={generating}>
      {role === 'user' ? (
        <p className="user-text">{content}</p>
      ) : content.length > 0 ? (
        <Markdown text={content} />
      ) : null}

      {generating && (
        <p className="generating" role="status">
          <span className="dot" aria-hidden="true" /> Generando…
        </p>
      )}
      {notice && <p className={`notice ${notice.tone}`}>{notice.text}</p>}
      {showUsage && (
        <p className="message-usage">
          {formatTokens(inputTokens)} tokens de entrada · {formatTokens(outputTokens)} de salida · <Cost value={costUsd} />
        </p>
      )}
    </article>
  )
}
