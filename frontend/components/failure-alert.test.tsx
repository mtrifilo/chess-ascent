import { fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { FailureAlert } from './failure-alert'

describe('FailureAlert', () => {
  it('shows the title and the line in an alert, which a screen reader announces', () => {
    render(<FailureAlert message={{ title: 'Title', line: 'Line.' }} />)

    const alert = screen.getByRole('alert')
    expect(alert).toHaveTextContent('Title')
    expect(alert).toHaveTextContent('Line.')
  })

  it('has no button when the message has no action', () => {
    render(<FailureAlert message={{ title: 'Title', line: 'Line.' }} />)

    expect(within(screen.getByRole('alert')).queryByRole('button')).toBeNull()
  })

  it('runs the action from its button, 51px tall on phones', () => {
    const onAction = vi.fn()
    render(
      <FailureAlert
        message={{ title: 'Title', line: 'Line.', action: 'Try again' }}
        onAction={onAction}
      />
    )

    const button = screen.getByRole('button', { name: 'Try again' })
    expect(button).toHaveClass('h-12.75', 'md:h-8')
    fireEvent.click(button)
    expect(onAction).toHaveBeenCalledOnce()
  })

  it('goes to an address from its action, given one', () => {
    render(
      <FailureAlert
        message={{ title: 'Title', line: 'Line.', action: 'Go to Play' }}
        actionHref="/play"
      />
    )

    const link = screen.getByRole('link', { name: 'Go to Play' })
    expect(link).toHaveAttribute('href', '/play')
    expect(link).toHaveClass('h-12.75', 'md:h-8')
  })
})
