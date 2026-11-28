import {
  onlineManager,
  QueryObserver,
  type QueryClient,
} from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { createQueryClient } from './query-client'

// Reads `queryFn` as a component's useQuery would, through an observer, and
// resolves with the query's state once it has failed.
function observe(client: QueryClient, queryFn: () => Promise<unknown>) {
  const observer = new QueryObserver(client, { queryKey: ['a read'], queryFn })
  return new Promise<{ status: string }>(resolve => {
    const unsubscribe = observer.subscribe(result => {
      if (result.status === 'error') {
        unsubscribe()
        resolve(result)
      }
    })
  })
}

// The app's own client, as app/providers.tsx makes it.
describe('the app query client', () => {
  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
  })
  afterEach(() => {
    vi.mocked(console.error).mockRestore()
    vi.useRealTimers()
    onlineManager.setOnline(true)
  })

  it('fails a read at once, asking only once, rather than trying it again', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] })
    const client = createQueryClient()
    const read = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))

    const failed = observe(client, read)
    await vi.advanceTimersByTimeAsync(0)

    expect(await failed).toMatchObject({ status: 'error' })
    expect(read).toHaveBeenCalledOnce()
    await vi.advanceTimersByTimeAsync(10_000)
    expect(read).toHaveBeenCalledOnce()
  })

  it('fails a change at once, sending it only once', async () => {
    const client = createQueryClient()
    const change = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(
      client
        .getMutationCache()
        .build(client, { mutationFn: change })
        .execute(undefined)
    ).rejects.toBeInstanceOf(TypeError)
    expect(change).toHaveBeenCalledOnce()
  })

  it('sends a read while the browser reports itself offline, so it fails at once', async () => {
    onlineManager.setOnline(false)
    const client = createQueryClient()
    const read = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))

    expect(await observe(client, read)).toMatchObject({ status: 'error' })
    expect(read).toHaveBeenCalledOnce()
  })

  it('reports each failure to the console', async () => {
    const client = createQueryClient()
    const failure = new Error('GET /games answered 500.')

    await client
      .fetchQuery({
        queryKey: ['a read'],
        queryFn: () => Promise.reject(failure),
      })
      .catch(() => {})

    expect(console.error).toHaveBeenCalledWith(failure)
  })
})
