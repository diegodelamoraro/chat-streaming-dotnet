import { useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useEffect, useRef, useState } from 'react'
import { ApiError } from '../api/client'
import { api, queryKeys } from '../api/endpoints'
import { type Conversation, type ConversationDetail, DEFAULT_TITLE, type Model } from '../api/types'
import { formatTokens } from '../format'
import { Cost } from '../usage/Cost'
import { Composer } from './Composer'
import { MessageBubble } from './MessageBubble'
import { useChatStream } from './useChatStream'

// El título automático llega en segundo plano poco después de la primera respuesta (design.md, decisión 10).
const TITLE_REFRESH_DELAYS_MS = [2000, 6000]

interface ChatViewProps {
  conversationId: string
  models: Model[]
  /** Primer mensaje escrito antes de crear la conversación: se envía al montar. */
  initialMessage?: string
  onInitialMessageSent: () => void
  onClosed: () => void
}

export function ChatView({ conversationId: id, models, initialMessage, onInitialMessageSent, onClosed }: ChatViewProps) {
  const queryClient = useQueryClient()
  const [draft, setDraft] = useState('')
  const [alert, setAlert] = useState<string | null>(null)
  // Mensajes del historial al enviar: las burbujas del envío se muestran hasta que el historial crece en dos.
  const [countAtSend, setCountAtSend] = useState(0)
  const timersRef = useRef<ReturnType<typeof setTimeout>[]>([])

  const stream = useChatStream({
    onFinished: async (result) => {
      if (result.status === 'error') {
        setAlert(result.error)
        // Si la API no aceptó el mensaje (400, 409...) no quedó guardado: se devuelve al cuadro de texto.
        if (!result.accepted) setDraft((current) => current || result.pendingUserMessage || '')
      }
      if (!result.accepted) return
      await refreshAfterResponse()
      if (result.status === 'done') scheduleTitleRefresh()
    },
  })
  const streaming = stream.status === 'streaming'
  const sendStream = stream.send

  const detail = useQuery({
    queryKey: queryKeys.conversation(id),
    queryFn: () => api.getConversation(id),
    // Un mensaje en "generating" que no es el de esta pestaña (otra pestaña, o la API aún guardando tras
    // Detener) se consulta de nuevo hasta que tenga su estado final.
    refetchInterval: (query) =>
      !streaming && query.state.data?.messages.some((m) => m.status === 'generating') ? 1000 : false,
  })

  useEffect(() => () => timersRef.current.forEach(clearTimeout), [])

  // Tras Detener, la API guarda el parcial un instante después de que el cliente aborta: cuando el
  // último mensaje "generating" pasa a su estado final, se recargan también la lista y el consumo.
  const hasGenerating = detail.data?.messages.some((m) => m.status === 'generating') ?? false
  const hadGeneratingRef = useRef(false)
  useEffect(() => {
    if (hadGeneratingRef.current && !hasGenerating) {
      void queryClient.invalidateQueries({ queryKey: queryKeys.conversations })
      void queryClient.invalidateQueries({ queryKey: queryKeys.usage })
    }
    hadGeneratingRef.current = hasGenerating
  }, [hasGenerating, queryClient])

  // Envío del primer mensaje. El ref evita enviarlo dos veces si StrictMode repite el efecto.
  const initialSentRef = useRef(false)
  useEffect(() => {
    if (!initialMessage || initialSentRef.current) return
    initialSentRef.current = true
    void sendStream(id, initialMessage)
    onInitialMessageSent()
  }, [id, initialMessage, onInitialMessageSent, sendStream])

  const messagesEndRef = useRef<HTMLDivElement>(null)
  const messageCount = detail.data?.messages.length ?? 0
  useEffect(() => {
    messagesEndRef.current?.scrollIntoView?.({ block: 'end' })
  }, [messageCount, stream.text, stream.pendingUserMessage])

  function refreshAfterResponse() {
    return Promise.all([
      queryClient.invalidateQueries({ queryKey: queryKeys.conversation(id) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.conversations }),
      queryClient.invalidateQueries({ queryKey: queryKeys.usage }),
    ])
  }

  function scheduleTitleRefresh() {
    const conversation = queryClient.getQueryData<ConversationDetail>(queryKeys.conversation(id))?.conversation
    if (!conversation || conversation.titleIsCustom || conversation.title !== DEFAULT_TITLE) return
    for (const delay of TITLE_REFRESH_DELAYS_MS) {
      timersRef.current.push(
        setTimeout(() => {
          void queryClient.invalidateQueries({ queryKey: queryKeys.conversation(id) })
          void queryClient.invalidateQueries({ queryKey: queryKeys.conversations })
        }, delay),
      )
    }
  }

  function send(content: string) {
    setAlert(null)
    setDraft('')
    setCountAtSend(messageCount)
    void sendStream(id, content)
  }

  if (detail.isError) {
    const notFound = detail.error instanceof ApiError && detail.error.status === 404
    return (
      <section className="chat empty">
        <p className="alert">{notFound ? 'Esta conversación no existe o ya fue eliminada.' : detail.error.message}</p>
        <button type="button" onClick={onClosed}>
          Volver
        </button>
      </section>
    )
  }
  if (!detail.data) return <section className="chat empty muted">Cargando conversación…</section>

  const { conversation, messages } = detail.data
  // Las burbujas del envío en curso se muestran hasta que el historial ya contiene los dos mensajes guardados.
  const showStream =
    stream.status !== 'idle' && (streaming || (stream.accepted && messages.length < countAtSend + 2))

  return (
    <section className="chat">
      <ChatHeader conversation={conversation} models={models} streaming={streaming} onDeleted={onClosed} />

      <div className="messages" aria-live="polite">
        {messages.length === 0 && !showStream && <p className="muted center">Escribe el primer mensaje.</p>}
        {messages.map((m) => (
          <MessageBubble
            key={m.id}
            role={m.role}
            content={m.content}
            status={m.status}
            inputTokens={m.inputTokens}
            outputTokens={m.outputTokens}
            costUsd={m.costUsd}
          />
        ))}
        {showStream && (
          <>
            <MessageBubble role="user" content={stream.pendingUserMessage ?? ''} status="completed" />
            <MessageBubble
              role="assistant"
              content={stream.text}
              status={streaming ? 'generating' : stream.status === 'cancelled' ? 'cancelled' : stream.done?.status ?? 'error'}
            />
          </>
        )}
        <div ref={messagesEndRef} />
      </div>

      {alert && (
        <p className="alert composer-alert" role="alert">
          {alert}
          <button type="button" className="link" onClick={() => setAlert(null)} aria-label="Cerrar aviso">
            ×
          </button>
        </p>
      )}

      <Composer value={draft} onChange={setDraft} onSend={send} onStop={stream.stop} streaming={streaming} />

      <footer className="chat-usage muted">
        Esta conversación: {formatTokens(conversation.inputTokens)} tokens de entrada · {formatTokens(conversation.outputTokens)} de
        salida · <Cost value={conversation.costUsd} />
      </footer>
    </section>
  )
}

function ChatHeader({
  conversation,
  models,
  streaming,
  onDeleted,
}: {
  conversation: Conversation
  models: Model[]
  streaming: boolean
  onDeleted: () => void
}) {
  const queryClient = useQueryClient()
  const id = conversation.id
  const [editing, setEditing] = useState(false)
  const [title, setTitle] = useState(conversation.title)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function update(body: { title?: string; modelId?: string }) {
    setBusy(true)
    setError(null)
    try {
      const updated = await api.updateConversation(id, body)
      queryClient.setQueryData<ConversationDetail>(queryKeys.conversation(id), (old) =>
        old ? { ...old, conversation: updated } : old,
      )
      await queryClient.invalidateQueries({ queryKey: queryKeys.conversations })
      return true
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo guardar el cambio.')
      return false
    } finally {
      setBusy(false)
    }
  }

  async function saveTitle(event: FormEvent) {
    event.preventDefault()
    if (await update({ title })) setEditing(false)
  }

  async function remove() {
    if (!window.confirm(`¿Eliminar la conversación «${conversation.title}»? Se borrarán todos sus mensajes y no se puede deshacer.`)) {
      return
    }
    setBusy(true)
    try {
      await api.deleteConversation(id)
      queryClient.removeQueries({ queryKey: queryKeys.conversation(id) })
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: queryKeys.conversations }),
        queryClient.invalidateQueries({ queryKey: queryKeys.usage }),
      ])
      onDeleted()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo eliminar la conversación.')
      setBusy(false)
    }
  }

  const modelKnown = models.some((m) => m.id === conversation.modelId)

  return (
    <header className="chat-header">
      {editing ? (
        <form className="rename" onSubmit={saveTitle}>
          <input
            aria-label="Título de la conversación"
            value={title}
            maxLength={100}
            autoFocus
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Escape') {
                setEditing(false)
                setError(null)
              }
            }}
          />
          <button type="submit" className="primary" disabled={busy}>
            Guardar
          </button>
          <button type="button" onClick={() => (setEditing(false), setError(null))}>
            Cancelar
          </button>
        </form>
      ) : (
        <h2 className="chat-title">{conversation.title}</h2>
      )}

      <div className="chat-actions">
        <label className="model-select">
          <span>Modelo</span>
          <select
            value={conversation.modelId}
            disabled={busy || streaming}
            onChange={(e) => void update({ modelId: e.target.value })}
          >
            {!modelKnown && <option value={conversation.modelId}>{conversation.modelId} (no disponible)</option>}
            {models.map((m) => (
              <option key={m.id} value={m.id}>
                {m.displayName}
              </option>
            ))}
          </select>
        </label>
        {!editing && (
          <button
            type="button"
            onClick={() => {
              setTitle(conversation.title)
              setEditing(true)
            }}
          >
            Renombrar
          </button>
        )}
        <button type="button" className="danger" onClick={remove} disabled={busy || streaming}>
          Eliminar
        </button>
      </div>
      {error && (
        <p className="alert header-alert" role="alert">
          {error}
        </p>
      )}
    </header>
  )
}
