import { apiJson } from './client'
import type { Conversation, ConversationDetail, ConversationPage, ModelsResponse, UsageSummary } from './types'

export const PAGE_SIZE = 20

export const api = {
  listConversations: (page: number) =>
    apiJson<ConversationPage>(`/api/conversations?page=${page}&pageSize=${PAGE_SIZE}`),

  getConversation: (id: string) => apiJson<ConversationDetail>(`/api/conversations/${id}`),

  createConversation: (body: { title?: string; modelId?: string } = {}) =>
    apiJson<Conversation>('/api/conversations', { method: 'POST', body: JSON.stringify(body) }),

  updateConversation: (id: string, body: { title?: string; modelId?: string }) =>
    apiJson<Conversation>(`/api/conversations/${id}`, { method: 'PATCH', body: JSON.stringify(body) }),

  deleteConversation: (id: string) => apiJson<void>(`/api/conversations/${id}`, { method: 'DELETE' }),

  getModels: () => apiJson<ModelsResponse>('/api/models'),

  getUsage: () => apiJson<UsageSummary>('/api/usage'),
}

export const queryKeys = {
  conversations: ['conversations'] as const,
  conversation: (id: string) => ['conversation', id] as const,
  models: ['models'] as const,
  usage: ['usage'] as const,
}
