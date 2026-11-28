import { fireEvent, render, screen } from '@testing-library/react'
// Next.js's own boundary, which it builds from app/error.tsx. It is not a
// public module: the second test below checks Next.js behaviour this page
// relies on, and an upgrade that moves the module breaks the import here.
import { ErrorBoundary } from 'next/dist/client/components/error-boundary'
import { notFound } from 'next/navigation'
import { Component, type ReactNode } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { reloadPage } from '@/lib/page-load'

import PageError from './error'

vi.mock('@/lib/page-load', () => ({ reloadPage: vi.fn(), loadPage: vi.fn() }))

// A page that fails while it renders.
function Failing({ thrown }: { thrown: () => never }): ReactNode {
  return thrown()
}

// Stands in for the boundaries above the page, such as Next.js's own for
// not-found: records what reaches it.
class Above extends Component<
  { children: ReactNode },
  { caught: unknown; hasCaught: boolean }
> {
  state = { caught: undefined, hasCaught: false }
  static getDerivedStateFromError(caught: unknown) {
    return { caught, hasCaught: true }
  }
  render() {
    return this.state.hasCaught ? <p>Passed on</p> : this.props.children
  }
}

// The page inside the boundary Next.js makes from app/error.tsx.
function renderPage(thrown: () => never) {
  return render(
    <Above>
      <ErrorBoundary errorComponent={PageError}>
        <Failing thrown={thrown} />
      </ErrorBoundary>
    </Above>
  )
}

beforeEach(() => {
  vi.mocked(reloadPage).mockReset()
  // React reports each error a boundary catches to the console.
  vi.spyOn(console, 'error').mockImplementation(() => {})
})

describe('the error boundary', () => {
  it('says something went wrong, and offers to reload the page', () => {
    renderPage(() => {
      throw new Error('A bug.')
    })

    const alert = screen.getByRole('alert')
    expect(alert).toHaveTextContent('Something went wrong')
    expect(alert).toHaveTextContent(
      'Reload the page to carry on. Your games are saved.'
    )
    expect(alert).not.toHaveTextContent('A bug.')
    fireEvent.click(screen.getByRole('button', { name: 'Reload' }))
    expect(reloadPage).toHaveBeenCalledOnce()
  })

  it('passes on the not-found page rather than showing itself for it', () => {
    renderPage(() => notFound())

    expect(screen.getByText('Passed on')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).toBeNull()
  })
})
