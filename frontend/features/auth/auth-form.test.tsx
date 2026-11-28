import { QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen } from '@testing-library/react'
import { useRouter, useSearchParams } from 'next/navigation'
import { renderToString } from 'react-dom/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { createQueryClient } from '@/lib/query-client'
import { answer, routerWith, SIGNED_OUT } from '@/lib/test-support'

import { SignInForm } from './sign-in-form'
import { SignUpForm } from './sign-up-form'

vi.mock('@/lib/page-load', () => ({ reloadPage: vi.fn(), loadPage: vi.fn() }))
vi.mock('next/navigation', () => ({
  useRouter: vi.fn(),
  useSearchParams: vi.fn(),
}))

beforeEach(() => {
  vi.mocked(useRouter).mockReturnValue(routerWith(vi.fn()))
  vi.mocked(useSearchParams).mockReturnValue(
    new URLSearchParams() as ReturnType<typeof useSearchParams>
  )
})

describe('a sign-in or sign-up form', () => {
  // The page arrives as the server's HTML, which the visitor can type into
  // before the page's script takes the form over (hydration). In development
  // React's Strict Mode then detaches and attaches the form's ref again at
  // once, as a check.
  it.each([
    ['Sign in', SignInForm],
    ['Sign up', SignUpForm],
  ])(
    '%s keeps what was typed before its script took over, under Strict Mode',
    async (_, Form) => {
      answer({ '/api/auth/me': SIGNED_OUT })
      const queryClient = createQueryClient()
      const page = (
        <QueryClientProvider client={queryClient}>
          <Form />
        </QueryClientProvider>
      )
      const container = document.body.appendChild(document.createElement('div'))
      container.innerHTML = renderToString(page)
      field(container, 'email').value = 'player@example.com'
      field(container, 'password').value = 'typed-early' // gitleaks:allow (made up for this test)

      render(page, { container, hydrate: true, reactStrictMode: true })
      await act(async () => {})

      expect(screen.getByLabelText('Email')).toHaveValue('player@example.com')
      expect(screen.getByLabelText('Password')).toHaveValue('typed-early')
    }
  )
})

function field(container: HTMLElement, name: string): HTMLInputElement {
  const input = container.querySelector<HTMLInputElement>(
    `input[name="${name}"]`
  )
  if (!input) throw new Error(`No ${name} field in the server's HTML.`)
  return input
}
