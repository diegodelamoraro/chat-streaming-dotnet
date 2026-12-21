import { useInfiniteQuery } from '@tanstack/react-query'
import { api, queryKeys } from '../api/endpoints'
import { formatDate } from '../format'
import { Cost } from '../usage/Cost'

function useConversations() {
  return useInfiniteQuery({
    queryKey: queryKeys.conversations,
    queryFn: ({ pageParam }) => api.listConversations(pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.hasMore ? last.page + 1 : undefined),
  })
}

export function ConversationList({ selectedId, onSelect }: { selectedId: string | null; onSelect: (id: string) => void }) {
  const query = useConversations()
  const conversations = query.data?.pages.flatMap((p) => p.items) ?? []

  if (query.isPending) return <p className="muted pad">Cargando conversaciones…</p>
  if (query.isError) return <p className="alert pad">{query.error.message}</p>
  if (conversations.length === 0) return <p className="muted pad">Aún no tienes conversaciones.</p>

  return (
    <nav className="conversation-list" aria-label="Conversaciones">
      <ul>
        {conversations.map((c) => (
          <li key={c.id}>
            <button
              type="button"
              className={c.id === selectedId ? 'conversation active' : 'conversation'}
              aria-current={c.id === selectedId ? 'page' : undefined}
              onClick={() => onSelect(c.id)}
            >
              <span className="conversation-title">{c.title}</span>
              <span className="conversation-meta">
                {formatDate(c.lastActivityAt)} · <Cost value={c.costUsd} />
              </span>
            </button>
          </li>
        ))}
      </ul>
      {query.hasNextPage && (
        <button type="button" className="link pad" onClick={() => query.fetchNextPage()} disabled={query.isFetchingNextPage}>
          {query.isFetchingNextPage ? 'Cargando…' : 'Cargar más'}
        </button>
      )}
    </nav>
  )
}
