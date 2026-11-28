import { act, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { Loading, LOADING_DELAY_MS } from './loading'

describe('Loading', () => {
  beforeEach(() => {
    vi.useFakeTimers()
  })
  afterEach(() => {
    vi.useRealTimers()
  })

  it('waits 300 ms', () => {
    expect(LOADING_DELAY_MS).toBe(300)
  })

  it('shows nothing until it has been on the page for LOADING_DELAY_MS', () => {
    render(<Loading />)

    act(() => vi.advanceTimersByTime(LOADING_DELAY_MS - 1))
    expect(screen.queryByText('Loading…')).toBeNull()
    act(() => vi.advanceTimersByTime(1))
    expect(screen.getByText('Loading…')).toBeInTheDocument()
  })

  it('never shows when the load ends sooner', () => {
    const { unmount } = render(<Loading />)

    act(() => vi.advanceTimersByTime(LOADING_DELAY_MS - 1))
    unmount()
    act(() => vi.advanceTimersByTime(LOADING_DELAY_MS))

    expect(screen.queryByText('Loading…')).toBeNull()
  })
})
