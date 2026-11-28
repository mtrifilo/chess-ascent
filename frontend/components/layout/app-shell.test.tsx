import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { usePathname } from 'next/navigation'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { reloadPage } from '@/lib/page-load'
import {
  answer,
  calls,
  problem,
  renderWithQueries,
  type Reply,
  SIGNED_OUT,
  signedInAs,
  unreachable,
} from '@/lib/test-support'

import { AppShell } from './app-shell'

vi.mock('next/navigation', () => ({ usePathname: vi.fn() }))
vi.mock('@/lib/page-load', () => ({ reloadPage: vi.fn(), loadPage: vi.fn() }))

const EMAIL = 'player@example.com'

const signedIn = { '/api/auth/me': signedInAs(EMAIL) }
const signedOut = { '/api/auth/me': SIGNED_OUT }

beforeEach(() => {
  vi.mocked(usePathname).mockReturnValue('/play')
  vi.mocked(reloadPage).mockReset()
})

async function renderSignedIn() {
  answer(signedIn)
  renderWithQueries(<AppShell>Page</AppShell>)
  return screen.findByRole('button', { name: EMAIL })
}

describe('AppShell', () => {
  it('shows only the product name when signed out', async () => {
    const sent = answer(signedOut)
    renderWithQueries(<AppShell>Page</AppShell>)

    await waitFor(() => expect(calls(sent)).toContain('GET /api/auth/me'))
    const banner = screen.getByRole('banner')
    expect(banner).toHaveTextContent(/^Chess Ascent$/)
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('renders the page inside the main landmark', () => {
    answer(signedOut)
    renderWithQueries(<AppShell>Page</AppShell>)

    expect(screen.getByRole('main')).toHaveTextContent('Page')
  })

  it('links to Play and My games when signed in', async () => {
    await renderSignedIn()

    const nav = within(screen.getByRole('navigation'))
    expect(nav.getByRole('link', { name: 'Play' })).toHaveAttribute(
      'href',
      '/play'
    )
    expect(nav.getByRole('link', { name: 'My games' })).toHaveAttribute(
      'href',
      '/games'
    )
  })

  it('marks the link to the current page', async () => {
    vi.mocked(usePathname).mockReturnValue('/games')
    await renderSignedIn()

    expect(screen.getByRole('link', { name: 'My games' })).toHaveAttribute(
      'aria-current',
      'page'
    )
    expect(screen.getByRole('link', { name: 'Play' })).not.toHaveAttribute(
      'aria-current'
    )
  })

  it('names the account menu trigger with the email at every width', async () => {
    const trigger = await renderSignedIn()

    expect(trigger).toHaveAttribute('aria-haspopup', 'menu')
  })

  it('opens the account menu with the email and Sign out', async () => {
    const trigger = await renderSignedIn()

    fireEvent.keyDown(trigger, { key: 'Enter' })

    const menu = within(screen.getByRole('menu'))
    expect(menu.getByText(EMAIL)).toBeInTheDocument()
    expect(menu.getByRole('menuitem', { name: 'Sign out' })).toBeInTheDocument()
  })

  it('moves between items with the arrow keys, and closes on Escape, giving focus back to its trigger', async () => {
    const trigger = await renderSignedIn()
    trigger.focus()

    fireEvent.keyDown(trigger, { key: 'Enter' })
    const signOut = await screen.findByRole('menuitem', { name: 'Sign out' })
    await waitFor(() => expect(signOut).toHaveFocus())
    // The menu handles the arrow keys (it prevents their default, which
    // would scroll the page behind it), and with one item they stay on it.
    expect(fireEvent.keyDown(signOut, { key: 'ArrowDown' })).toBe(false)
    expect(signOut).toHaveFocus()
    expect(fireEvent.keyDown(signOut, { key: 'ArrowUp' })).toBe(false)
    expect(signOut).toHaveFocus()

    fireEvent.keyDown(signOut, { key: 'Escape' })

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull())
    expect(trigger).toHaveFocus()
  })

  it('leaves the rest of the page to assistive technology while open, and closes on a press outside it', async () => {
    const trigger = await renderSignedIn()
    fireEvent.keyDown(trigger, { key: 'Enter' })
    await screen.findByRole('menu')

    expect(document.querySelector('[aria-hidden="true"] main')).toBeNull()
    expect(screen.getByRole('main')).not.toHaveAttribute('aria-hidden')
    expect(screen.getByRole('banner')).not.toHaveAttribute('aria-hidden')

    fireEvent.pointerDown(screen.getByRole('main'))

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull())
  })

  it('signs out from the account menu, then loads the page afresh', async () => {
    const trigger = await renderSignedIn()
    const sent = answer({
      ...signedIn,
      '/api/auth/sign-out': { status: 204 },
    })

    fireEvent.keyDown(trigger, { key: 'Enter' })
    fireEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }))

    await waitFor(() => expect(reloadPage).toHaveBeenCalledOnce())
    expect(calls(sent)).toContain('POST /api/auth/sign-out')
  })

  describe('when signing out fails', () => {
    // The query cache reports each failure to the console.
    beforeEach(() => {
      vi.spyOn(console, 'error').mockImplementation(() => {})
    })
    afterEach(() => {
      vi.mocked(console.error).mockRestore()
    })

    async function signOutWith(reply: Reply | Promise<Reply>) {
      const trigger = await renderSignedIn()
      const sent = answer({ ...signedIn, '/api/auth/sign-out': reply })
      fireEvent.keyDown(trigger, { key: 'Enter' })
      fireEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }))
      return { trigger, sent }
    }

    it.each([
      ['the API refuses it', () => problem(403)],
      ['the API cannot be reached', unreachable],
    ])(
      'stays signed in and says so in the menu, with no button, when %s',
      async (_, reply) => {
        const { sent } = await signOutWith(reply())

        await screen.findByRole('alert')
        const menu = screen.getByRole('menu')
        expect(menu).toHaveTextContent('You are still signed in')
        expect(menu).toHaveTextContent(
          'The server could not be reached. Try again.'
        )
        expect(within(menu).queryByRole('button')).toBeNull()
        expect(calls(sent)).toContain('POST /api/auth/sign-out')
        expect(reloadPage).not.toHaveBeenCalled()
        expect(console.error).toHaveBeenCalled()
      }
    )

    it('holds only what a menu may hold, and announces the failure once, outside the menu', async () => {
      await signOutWith(unreachable())

      const alert = await screen.findByRole('alert')
      const menu = screen.getByRole('menu')
      // A menu may own menu items, separators and groups of them; the
      // message in it has no role of its own.
      const roles = [...menu.querySelectorAll('[role]')].map(element =>
        element.getAttribute('role')
      )
      expect(roles).toEqual(['separator', 'menuitem'])
      expect(screen.getAllByRole('alert')).toEqual([alert])
      expect(menu.contains(alert)).toBe(false)
      expect(alert).toHaveTextContent(
        'You are still signed in. The server could not be reached. Try again.'
      )
      // As drawn: the title, then the line, under Sign out.
      expect(within(menu).getByText('You are still signed in')).toBeVisible()
      expect(
        within(menu).getByText('The server could not be reached. Try again.')
      ).toBeVisible()
    })

    it('announces a second failure afresh', async () => {
      await signOutWith(problem(500))
      const first = await screen.findByRole('alert')

      answer({ ...signedIn, '/api/auth/sign-out': problem(500) })
      fireEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }))

      await waitFor(() => expect(screen.getByRole('alert')).not.toBe(first))
      expect(screen.getAllByRole('alert')).toHaveLength(1)
    })

    it('signs out when Sign out is chosen again and succeeds', async () => {
      await signOutWith(problem(500))
      await screen.findByRole('alert')

      answer({ ...signedIn, '/api/auth/sign-out': { status: 204 } })
      fireEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }))

      await waitFor(() => expect(reloadPage).toHaveBeenCalledOnce())
    })

    it('does not show a failure that arrived after the menu closed', async () => {
      let settle!: (reply: Reply) => void
      const { trigger, sent } = await signOutWith(
        new Promise<Reply>(resolve => (settle = resolve))
      )
      await waitFor(() =>
        expect(calls(sent)).toContain('POST /api/auth/sign-out')
      )
      fireEvent.keyDown(screen.getByRole('menu'), { key: 'Escape' })
      await waitFor(() => expect(screen.queryByRole('menu')).toBeNull())

      settle(problem(500))
      await waitFor(() => expect(console.error).toHaveBeenCalled())
      // Nor is it announced while the menu is closed.
      expect(screen.queryByRole('alert')).toBeNull()
      fireEvent.keyDown(trigger, { key: 'Enter' })

      await screen.findByRole('menu')
      expect(screen.queryByRole('alert')).toBeNull()
    })

    it('forgets the failure when the menu closes', async () => {
      const { trigger } = await signOutWith(problem(500))
      await screen.findByRole('alert')

      fireEvent.keyDown(screen.getByRole('menu'), { key: 'Escape' })
      await waitFor(() => expect(screen.queryByRole('menu')).toBeNull())
      fireEvent.keyDown(trigger, { key: 'Enter' })

      await screen.findByRole('menu')
      expect(screen.queryByRole('alert')).toBeNull()
    })
  })
})
