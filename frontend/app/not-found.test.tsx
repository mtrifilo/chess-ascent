import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import NotFound from './not-found'

describe('the not-found page', () => {
  it('says there is nothing at this address, and links to Play', () => {
    render(<NotFound />)

    const alert = screen.getByRole('alert')
    expect(alert).toHaveTextContent('Page not found')
    expect(alert).toHaveTextContent('There is nothing at this address.')
    expect(screen.getByRole('link', { name: 'Go to Play' })).toHaveAttribute(
      'href',
      '/play'
    )
  })
})
