import { act, fireEvent, screen, waitFor } from '@testing-library/react'
import { useRouter } from 'next/navigation'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { Loading, LOADING_DELAY_MS } from '@/components/loading'
import { reloadPage } from '@/lib/page-load'
import {
  answer,
  calls,
  passTime,
  problem,
  renderWithQueries,
  type Reply,
  routerWith,
  SIGNED_OUT,
  signedInAs,
  unreachable,
  fakeClock,
} from '@/lib/test-support'

import { RequireAccount } from './require-account'

vi.mock('next/navigation', () => ({ useRouter: vi.fn() }))
vi.mock('@/lib/page-load', () => ({ reloadPage: vi.fn(), loadPage: vi.fn() }))

const replace = vi.fn()

// Lets React render what a settled query changed, and run its effects.
const rendered = () => new Promise(resolve => setTimeout(resolve, 0))

beforeEach(() => {
  replace.mockReset()
  vi.mocked(reloadPage).mockReset()
  vi.mocked(useRouter).mockReturnValue(routerWith(replace))
})

afterEach(() => {
  window.history.replaceState(null, '', '/')
})

describe('RequireAccount', () => {
  it('shows the page to a signed-in visitor', async () => {
    answer({
      '/api/auth/me': signedInAs('a@example.com'),
    })
    renderWithQueries(<RequireAccount>My games</RequireAccount>)

    expect(await screen.findByText('My games')).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('sends a signed-out visitor to sign in, carrying the page they wanted', async () => {
    window.history.replaceState(null, '', '/games/42')
    answer({ '/api/auth/me': SIGNED_OUT })
    renderWithQueries(<RequireAccount>My games</RequireAccount>)

    await waitFor(() =>
      expect(replace).toHaveBeenCalledWith('/sign-in?next=%2Fgames%2F42')
    )
    expect(screen.queryByText('My games')).not.toBeInTheDocument()
    expect(reloadPage).not.toHaveBeenCalled()
  })

  it('loads the page afresh when a session it showed has ended', async () => {
    answer({ '/api/auth/me': signedInAs('a@example.com') })
    const { queryClient } = renderWithQueries(
      <RequireAccount>My games</RequireAccount>
    )
    await screen.findByText('My games')

    answer({ '/api/auth/me': SIGNED_OUT })
    await queryClient.refetchQueries()
    await rendered()

    expect(reloadPage).toHaveBeenCalledOnce()
    // The reload alone moves the visitor on; no client-side redirect races it.
    expect(replace).not.toHaveBeenCalled()
    expect(screen.getByText('My games')).toBeInTheDocument()
  })

  it('loads the page afresh when another account has signed in meanwhile', async () => {
    answer({ '/api/auth/me': signedInAs('a@example.com') })
    const { queryClient } = renderWithQueries(
      <RequireAccount>My games</RequireAccount>
    )
    await screen.findByText('My games')

    answer({ '/api/auth/me': signedInAs('b@example.com') })
    await queryClient.refetchQueries()
    await rendered()

    expect(reloadPage).toHaveBeenCalledOnce()
    expect(replace).not.toHaveBeenCalled()
    expect(screen.getByText('My games')).toBeInTheDocument()
  })

  it('ignores the answer to a session check that was cancelled', async () => {
    answer({ '/api/auth/me': signedInAs('a@example.com') })
    const { queryClient } = renderWithQueries(
      <RequireAccount>My games</RequireAccount>
    )
    await screen.findByText('My games')

    let release: (reply: Reply) => void = () => {}
    answer({
      '/api/auth/me': new Promise<Reply>(resolve => {
        release = resolve
      }),
    })
    const refetched = queryClient.refetchQueries()
    await queryClient.cancelQueries({ queryKey: ['session'] })
    release(SIGNED_OUT)
    await refetched
    await rendered()

    expect(reloadPage).not.toHaveBeenCalled()
    expect(replace).not.toHaveBeenCalled()
    expect(screen.getByText('My games')).toBeInTheDocument()
  })

  it('stays put when a refresh finds the same account', async () => {
    answer({ '/api/auth/me': signedInAs('a@example.com') })
    const { queryClient } = renderWithQueries(
      <RequireAccount>My games</RequireAccount>
    )
    await screen.findByText('My games')

    await queryClient.refetchQueries()
    await rendered()

    expect(reloadPage).not.toHaveBeenCalled()
  })

  it('shows nothing until the API says who is signed in', () => {
    answer({
      '/api/auth/me': signedInAs('a@example.com'),
    })
    renderWithQueries(<RequireAccount>My games</RequireAccount>)

    expect(screen.queryByText('My games')).not.toBeInTheDocument()
  })

  describe('while the API has not said who is signed in', () => {
    afterEach(() => {
      vi.useRealTimers()
    })

    it('shows "Loading…" once the check has taken longer than 300 ms', async () => {
      fakeClock()
      answer({ '/api/auth/me': new Promise<Reply>(() => {}) })
      renderWithQueries(<RequireAccount>My games</RequireAccount>)

      await passTime(LOADING_DELAY_MS - 1)
      expect(screen.queryByText('Loading…')).toBeNull()
      await passTime(1)
      expect(screen.getByText('Loading…')).toBeInTheDocument()
      expect(screen.queryByText('My games')).toBeNull()
    })

    it('counts the page it shows next as the same load, waiting 300 ms in all', async () => {
      fakeClock()
      let settle!: (reply: Reply) => void
      answer({
        '/api/auth/me': new Promise<Reply>(resolve => (settle = resolve)),
      })
      // The page then waits for data of its own.
      renderWithQueries(
        <RequireAccount>
          <Loading />
        </RequireAccount>
      )

      await passTime(200)
      settle(signedInAs('a@example.com'))
      await passTime(LOADING_DELAY_MS - 201)
      expect(screen.queryByText('Loading…')).toBeNull()
      await passTime(1)
      expect(screen.getByText('Loading…')).toBeInTheDocument()
    })

    it('shows nothing first when the check answers sooner', async () => {
      fakeClock()
      let settle!: (reply: Reply) => void
      answer({
        '/api/auth/me': new Promise<Reply>(resolve => (settle = resolve)),
      })
      renderWithQueries(<RequireAccount>My games</RequireAccount>)

      await passTime(LOADING_DELAY_MS - 1)
      settle(signedInAs('a@example.com'))
      await passTime(0)
      expect(screen.getByText('My games')).toBeInTheDocument()
      await passTime(LOADING_DELAY_MS)
      expect(screen.queryByText('Loading…')).toBeNull()
    })
  })

  describe('when the session check fails', () => {
    // The query cache reports each failure to the console.
    beforeEach(() => {
      vi.spyOn(console, 'error').mockImplementation(() => {})
    })
    afterEach(() => {
      vi.mocked(console.error).mockRestore()
      vi.useRealTimers()
    })

    it.each([
      ['the API cannot be reached', unreachable],
      ['the API fails', () => problem(500)],
    ])(
      'says the server could not be reached, at once, when %s',
      async (_, reply) => {
        const sent = answer({ '/api/auth/me': reply() })
        renderWithQueries(<RequireAccount>My games</RequireAccount>)

        const alert = await screen.findByRole('alert')
        expect(alert).toHaveTextContent('Could not reach the server')
        expect(alert).toHaveTextContent(
          'Check your connection, then try again.'
        )
        expect(calls(sent)).toEqual(['GET /api/auth/me'])
        expect(screen.queryByText('My games')).toBeNull()
        expect(replace).not.toHaveBeenCalled()
      }
    )

    it('asks again on "Try again", and shows the page', async () => {
      answer({ '/api/auth/me': unreachable() })
      renderWithQueries(<RequireAccount>My games</RequireAccount>)
      await screen.findByRole('alert')

      const sent = answer({ '/api/auth/me': signedInAs('a@example.com') })
      fireEvent.click(screen.getByRole('button', { name: 'Try again' }))

      expect(await screen.findByText('My games')).toBeInTheDocument()
      expect(calls(sent)).toEqual(['GET /api/auth/me'])
      expect(screen.queryByRole('alert')).toBeNull()
    })

    it('shows "Loading…" while "Try again" asks, by the same rule as a first check', async () => {
      answer({ '/api/auth/me': unreachable() })
      renderWithQueries(<RequireAccount>My games</RequireAccount>)
      await screen.findByRole('alert')
      fakeClock()

      answer({ '/api/auth/me': new Promise<Reply>(() => {}) })
      fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
      await passTime(0)
      expect(screen.queryByRole('alert')).toBeNull()
      await passTime(LOADING_DELAY_MS - 1)
      expect(screen.queryByText('Loading…')).toBeNull()
      await passTime(1)
      expect(screen.getByText('Loading…')).toBeInTheDocument()
    })

    it('keeps the page when a later check fails', async () => {
      answer({ '/api/auth/me': signedInAs('a@example.com') })
      const { queryClient } = renderWithQueries(
        <RequireAccount>My games</RequireAccount>
      )
      await screen.findByText('My games')

      answer({ '/api/auth/me': unreachable() })
      await act(() => queryClient.refetchQueries())
      await rendered()

      expect(screen.getByText('My games')).toBeInTheDocument()
      expect(screen.queryByRole('alert')).toBeNull()
    })
  })
})
