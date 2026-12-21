import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useState } from 'react'
import { logout } from '../api/client'
import { api, queryKeys } from '../api/endpoints'
import type { Model } from '../api/types'
import { UsageSummary } from '../usage/UsageSummary'
import { ChatView } from './ChatView'
import { Composer } from './Composer'
import { ConversationList } from './ConversationList'

// La conversación abierta se guarda en la URL (#/c/<id>) para conservarla al recargar.
function readSelectedId(): string | null {
  const match = /^#\/c\/([0-9a-f-]{36})$/i.exec(window.location.hash)
  return match ? match[1] : null
}

function writeSelectedId(id: string | null) {
  const url = id ? `#/c/${id}` : window.location.pathname + window.location.search
  window.history.replaceState(null, '', url)
}

export function ChatLayout() {
  const queryClient = useQueryClient()
  const [selectedId, setSelectedId] = useState<string | null>(readSelectedId)
  const [initial, setInitial] = useState<{ id: string; content: string } | null>(null)
  const models = useQuery({ queryKey: queryKeys.models, queryFn: api.getModels })

  useEffect(() => writeSelectedId(selectedId), [selectedId])

  const select = useCallback((id: string | null) => setSelectedId(id), [])
  const clearInitial = useCallback(() => setInitial(null), [])

  function signOut() {
    logout()
    queryClient.clear()
    writeSelectedId(null)
  }

  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="sidebar-header">
          <h1>ChatStream</h1>
          <button type="button" className="primary" onClick={() => select(null)}>
            Nueva conversación
          </button>
        </div>
        <ConversationList selectedId={selectedId} onSelect={select} />
        <UsageSummary />
        <button type="button" className="sign-out" onClick={signOut}>
          Cerrar sesión
        </button>
      </aside>

      <main className="main">
        {models.isError ? (
          <p className="alert pad">{models.error.message}</p>
        ) : !models.data ? (
          <p className="muted pad">Cargando…</p>
        ) : selectedId ? (
          <ChatView
            key={selectedId}
            conversationId={selectedId}
            models={models.data.models}
            initialMessage={initial?.id === selectedId ? initial.content : undefined}
            onInitialMessageSent={clearInitial}
            onClosed={() => select(null)}
          />
        ) : (
          <NewChat
            models={models.data.models}
            defaultModelId={models.data.defaultModelId}
            onCreated={(id, content) => {
              setInitial({ id, content })
              select(id)
            }}
          />
        )}
      </main>
    </div>
  )
}

/** Sin conversación abierta: se elige el modelo y el primer mensaje crea la conversación. */
function NewChat({
  models,
  defaultModelId,
  onCreated,
}: {
  models: Model[]
  defaultModelId: string
  onCreated: (id: string, content: string) => void
}) {
  const queryClient = useQueryClient()
  const [modelId, setModelId] = useState(defaultModelId)
  const [draft, setDraft] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function start(content: string) {
    setBusy(true)
    setError(null)
    try {
      const conversation = await api.createConversation({ modelId })
      await queryClient.invalidateQueries({ queryKey: queryKeys.conversations })
      onCreated(conversation.id, content)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo crear la conversación.')
      setBusy(false)
    }
  }

  return (
    <section className="chat">
      <header className="chat-header">
        <h2 className="chat-title">Nueva conversación</h2>
        <div className="chat-actions">
          <label className="model-select">
            <span>Modelo</span>
            <select value={modelId} onChange={(e) => setModelId(e.target.value)} disabled={busy}>
              {models.map((m) => (
                <option key={m.id} value={m.id}>
                  {m.displayName}
                </option>
              ))}
            </select>
          </label>
        </div>
      </header>
      <div className="messages">
        <p className="muted center">¿En qué puedo ayudarte?</p>
      </div>
      {error && (
        <p className="alert composer-alert" role="alert">
          {error}
        </p>
      )}
      <Composer value={draft} onChange={setDraft} onSend={start} streaming={false} disabled={busy} />
    </section>
  )
}
