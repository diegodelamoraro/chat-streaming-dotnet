import { type FormEvent, type KeyboardEvent, useEffect, useRef } from 'react'

export const MAX_MESSAGE_LENGTH = 8000

interface ComposerProps {
  value: string
  onChange: (value: string) => void
  onSend: (content: string) => void
  onStop?: () => void
  streaming: boolean
  disabled?: boolean
}

/** Enter envía, Mayús+Enter añade una línea. Mientras se genera, el botón pasa a ser "Detener". */
export function Composer({ value, onChange, onSend, onStop, streaming, disabled }: ComposerProps) {
  const textareaRef = useRef<HTMLTextAreaElement>(null)
  const trimmed = value.trim()
  const tooLong = value.length > MAX_MESSAGE_LENGTH
  const canSend = !streaming && !disabled && trimmed.length > 0 && !tooLong

  useEffect(() => {
    if (!streaming) textareaRef.current?.focus()
  }, [streaming])

  function submit(event?: FormEvent) {
    event?.preventDefault()
    if (canSend) onSend(trimmed)
  }

  function onKeyDown(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing) {
      event.preventDefault()
      submit()
    }
  }

  return (
    <form className="composer" onSubmit={submit}>
      <textarea
        ref={textareaRef}
        aria-label="Mensaje"
        placeholder="Escribe un mensaje…"
        rows={3}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={onKeyDown}
        disabled={disabled}
      />
      <div className="composer-bar">
        <span className={tooLong ? 'counter over' : 'counter'}>
          {value.length.toLocaleString('es-ES')} / {MAX_MESSAGE_LENGTH.toLocaleString('es-ES')}
        </span>
        {streaming ? (
          <button type="button" className="danger" onClick={onStop}>
            Detener
          </button>
        ) : (
          <button type="submit" className="primary" disabled={!canSend}>
            Enviar
          </button>
        )}
      </div>
    </form>
  )
}
