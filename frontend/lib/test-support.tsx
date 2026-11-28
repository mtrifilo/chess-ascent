import { QueryClientProvider } from '@tanstack/react-query'
import { act, fireEvent, render, screen } from '@testing-library/react'
import type { useRouter } from 'next/navigation'
import type { Middleware } from 'openapi-fetch'
import { afterEach, vi } from 'vitest'

import { usePageNavItem } from '@/components/layout/page-nav-item'
import { api } from '@/lib/api'
import { createQueryClient } from '@/lib/query-client'

// Helpers for component tests that call the API. Imported only by tests.

export type Reply = { status: number; body?: unknown }

// A request the client sent: "METHOD /path", with "?query" after the path
// when it has one, and its JSON body.
export type Sent = { call: string; body: unknown }

export const SIGNED_OUT: Reply = { status: 401, body: { status: 401 } }

// An answer with `status` and the API's problem body for it.
export const problem = (status: number): Reply => ({ status, body: { status } })

export function signedInAs(email: string): Reply {
  return { status: 200, body: { email } }
}

let answerMiddleware: Middleware | undefined

// A reply, or a function that picks one from the request, for a path whose
// answers depend on its method or query.
type ReplyFor =
  Reply | Promise<Reply> | ((request: Request) => Reply | Promise<Reply>)

// Answers each request from `replies`, by path, instead of sending it:
// openapi-fetch hands every request to its middleware first, and a Response
// returned there is used as the server's answer. A reply given as a promise
// is held until the test settles it, and fails as fetch does if the request
// is aborted first. Each call replaces the previous replies. Returns the
// requests sent from then on.
export function answer(replies: Record<string, ReplyFor>): Sent[] {
  if (answerMiddleware) api.eject(answerMiddleware)
  const sent: Sent[] = []
  answerMiddleware = {
    onRequest: async ({ request }) => {
      const url = new URL(request.url)
      const path = url.pathname
      const text = await request.clone().text()
      sent.push({
        call: `${request.method} ${path}${url.search}`,
        body: text ? JSON.parse(text) : undefined,
      })
      if (!(path in replies)) throw new Error(`unexpected request to ${path}`)
      const replyFor = replies[path]
      const reply = await unlessAborted(
        typeof replyFor === 'function' ? replyFor(request) : replyFor,
        request.signal
      )
      return new Response(
        reply.body === undefined ? null : JSON.stringify(reply.body),
        {
          status: reply.status,
          headers: { 'Content-Type': 'application/json' },
        }
      )
    },
  }
  api.use(answerMiddleware)
  return sent
}

function unlessAborted<T>(value: T | Promise<T>, signal: AbortSignal) {
  return new Promise<T>((resolve, reject) => {
    if (signal.aborted) return reject(signal.reason)
    signal.addEventListener('abort', () => reject(signal.reason), {
      once: true,
    })
    Promise.resolve(value).then(resolve, reject)
  })
}

// The answer of a server that cannot be reached: fetch fails. The failure is
// marked handled at once, since the test hands it over before any request.
export function unreachable(): Promise<Reply> {
  const failure = Promise.reject(new TypeError('Failed to fetch'))
  failure.catch(() => {})
  return failure
}

export function calls(sent: Sent[]) {
  return sent.map(request => request.call)
}

afterEach(() => {
  if (answerMiddleware) api.eject(answerMiddleware)
  answerMiddleware = undefined
})

// Renders with a query cache of its own, so no test sees another's session.
// It is made as the app makes its own, with the same settings.
export function renderWithQueries(
  ui: React.ReactElement,
  queryClient = createQueryClient()
) {
  const result = render(ui, {
    wrapper: ({ children }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    ),
  })
  return { ...result, queryClient }
}

// A stand-in for useRouter's result, for a test that mocks next/navigation.
export function routerWith(replace: () => void) {
  return { replace } as unknown as ReturnType<typeof useRouter>
}

// Types an email and a password and presses the form's submit button.
export function fillIn(email: string, password: string, submit: string) {
  fireEvent.change(screen.getByLabelText('Email'), {
    target: { value: email },
  })
  fireEvent.change(screen.getByLabelText('Password'), {
    target: { value: password },
  })
  fireEvent.click(screen.getByRole('button', { name: submit }))
}

// Shows the navigation item the page names, as the top bar would, under the
// name "Highlighted"; "none" when no page names one.
export function NamedNavItem() {
  return <output aria-label="Highlighted">{usePageNavItem() ?? 'none'}</output>
}

// Fakes the clock that timers and Date read, and nothing else: promises and
// microtasks run as they do in the browser, so requests still settle.
export function fakeClock() {
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] })
}

// Moves the faked clock on by `ms`, and lets React render what that changes.
export function passTime(ms: number) {
  return act(() => vi.advanceTimersByTimeAsync(ms))
}
