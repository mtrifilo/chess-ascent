import { expect, test, type Page, type Route } from '@playwright/test'

import {
  announced,
  checkAccessibility,
  listenToAnnouncements,
  tabTo,
} from './keyboard-support'

// The error states and the loading state, reached from the keyboard alone:
// each is checked by axe, and where it has an action, Tab reaches it and
// shows the focus ring. Each place's failure message is reached once, for a
// server that cannot be reached. Not reached here, as each shows an alert or
// a "Loading…" already checked, in another place or with another line: a
// failure of My games' second page, one list failing while the other loads,
// "Loading…" while the session check or a game loads, and the computer
// opponent being unavailable (a 503 when starting a game or sending a
// move). A failure is made by the test, which answers the request as a
// server that cannot be reached would, or with a body the game screen
// cannot draw. The computer plays the first legal move in ordinal
// order of its coordinates (playwright.config.ts), so its reply to 1. e4 is
// 1... a5, and with no hint engine here a hint fails on its own.

const email = `e2e-errors-${Date.now()}-${Math.random().toString(36).slice(2, 10)}@example.com`
const password = 'Error-states-1' // gitleaks:allow (made up for this test)

// The ring token (globals.css), as the browser writes a 3px focus ring.
const FOCUS_RING = 'rgb(206, 82, 26) 0px 0px 0px 3px'

// Answers `method` requests to the API path `path` (a string, or a pattern
// for the path) with `answer`, and lets every other request through.
async function failing(
  page: Page,
  method: string,
  path: string | RegExp,
  answer: (route: Route) => Promise<void>
) {
  const matches = (url: URL) =>
    typeof path === 'string' ? url.pathname === path : path.test(url.pathname)
  await page.route(matches, route =>
    route.request().method() === method ? answer(route) : route.fallback()
  )
  return () => page.unroute(matches)
}

const unreachable = (route: Route) => route.abort('failed')

// The app's alert that says `text`. Next.js's route announcer has the alert
// role too, so alerts are told apart by what they say.
function alertSaying(page: Page, text: string) {
  return page.getByRole('alert').filter({ hasText: text })
}

// Moves focus to the control named `name` and checks its ring shows.
async function focusAction(page: Page, name: string) {
  await tabTo(page, name)
  await expect
    .poll(() =>
      page.evaluate(() => getComputedStyle(document.activeElement!).boxShadow)
    )
    .toContain(FOCUS_RING)
}

test('each error message and "Loading…", from the keyboard, checked by axe', async ({
  page,
}) => {
  test.setTimeout(240_000)
  await listenToAnnouncements(page)

  // Sign in, when the server cannot be reached.
  let restore = await failing(page, 'POST', '/api/auth/sign-in', unreachable)
  const sessionChecked = page.waitForResponse(
    response => new URL(response.url()).pathname === '/api/auth/me'
  )
  await page.goto('/sign-in')
  await sessionChecked
  await tabTo(page, 'Email')
  await page.keyboard.type(email)
  await page.keyboard.press('Tab')
  await page.keyboard.type(password)
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'You were not signed in')).toBeVisible()
  await checkAccessibility(page, 'in Sign in, not signed in')
  await restore()

  // Sign up, when the server cannot be reached, then as a new player.
  restore = await failing(page, 'POST', '/api/auth/register', unreachable)
  const signUpChecked = page.waitForResponse(
    response => new URL(response.url()).pathname === '/api/auth/me'
  )
  await page.goto('/sign-up')
  await signUpChecked
  await tabTo(page, 'Email')
  await page.keyboard.type(email)
  await page.keyboard.press('Tab')
  await page.keyboard.type(password)
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'Your account was not created')).toBeVisible()
  await checkAccessibility(page, 'in Sign up, not created')
  await restore()
  await tabTo(page, 'Sign up')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'New game' })).toBeVisible()

  // A page that needs an account, when the session check fails.
  restore = await failing(page, 'GET', '/api/auth/me', unreachable)
  await page.goto('/games')
  await expect(alertSaying(page, 'Could not reach the server')).toBeVisible()
  await checkAccessibility(page, 'when the session check fails')
  await focusAction(page, 'Try again')
  await restore()
  await page.keyboard.press('Enter')
  await expect(page.getByText('No games yet.')).toBeVisible()

  // My games, when a list cannot be loaded.
  restore = await failing(page, 'GET', '/api/games', unreachable)
  await page.goto('/games')
  await expect(
    alertSaying(page, 'Your games could not be loaded')
  ).toBeVisible()
  await checkAccessibility(page, 'in My games, not loaded')
  await focusAction(page, 'Try again')
  await restore()
  await page.keyboard.press('Enter')
  await expect(page.getByText('No games yet.')).toBeVisible()

  // "Loading…", while My games' lists are held until the check is done. The
  // check waits for a list to be asked for, as the session check before it
  // shows a "Loading…" of its own.
  let release!: () => void
  const held = new Promise<void>(resolve => (release = resolve))
  let asked!: () => void
  const requested = new Promise<void>(resolve => (asked = resolve))
  restore = await failing(page, 'GET', '/api/games', async route => {
    asked()
    await held
    await route.continue()
  })
  await page.goto('/games')
  await requested
  await expect(page.getByRole('heading', { name: 'My games' })).toBeVisible()
  await expect(page.getByText('Loading…')).toBeVisible()
  await checkAccessibility(page, 'while My games loads')
  await expect(page.getByText('Loading…')).toBeVisible()
  release()
  await expect(page.getByText('No games yet.')).toBeVisible()
  await restore()

  // New game, when the game is not started.
  restore = await failing(page, 'POST', '/api/games', unreachable)
  await page.goto('/play')
  await tabTo(page, 'Start game')
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'The game was not started')).toBeVisible()
  await checkAccessibility(page, 'in New game, not started')
  await restore()
  await tabTo(page, 'Start game')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Your move' })).toBeVisible()
  const gamePath = new URL(page.url()).pathname
  const gameApiPath = `/api${gamePath}`

  // A hint, which fails here on its own, as there is no hint engine.
  await tabTo(page, 'Hint')
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'The hint could not be loaded')).toBeVisible()
  await checkAccessibility(page, 'in a game, when a hint cannot be given')

  // A move typed in the field that is not sent: the alert says so, and the
  // announcement region adds nothing to it. "Try again" sends it, and focus
  // goes back to the field for the next move.
  restore = await failing(page, 'POST', `${gameApiPath}/moves`, unreachable)
  await tabTo(page, 'Type a move')
  await announced(page)
  await page.keyboard.type('e4')
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'Your move was not sent')).toBeVisible()
  expect(await announced(page)).toEqual([
    'White: pawn to e4. Maia 800 is thinking.',
  ])
  await checkAccessibility(page, 'in a game, when a move is not sent')
  await focusAction(page, 'Try again')
  await restore()
  await page.keyboard.press('Enter')
  await expect(
    page.getByRole('row', { name: '1. e4 a5', exact: true })
  ).toBeVisible()
  await expect(page.getByRole('textbox', { name: 'Type a move' })).toBeFocused()
  await expect(page.locator('[data-slot="alert"]')).toHaveCount(0)

  // Resigning, when the resignation is not sent.
  restore = await failing(page, 'POST', `${gameApiPath}/resign`, unreachable)
  await tabTo(page, 'Resign')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('button', { name: 'Cancel' })).toBeFocused()
  await page.keyboard.press('Tab')
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'The game was not resigned')).toBeVisible()
  await checkAccessibility(page, 'in a game, when resigning fails')
  await restore()

  // The game, when it cannot be loaded.
  restore = await failing(page, 'GET', gameApiPath, unreachable)
  await page.goto(gamePath)
  await expect(alertSaying(page, 'This game could not be loaded')).toBeVisible()
  await checkAccessibility(page, 'when a game cannot be loaded')
  await focusAction(page, 'Try again')
  await restore()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Your move' })).toBeVisible()

  // Signing out, when the server cannot be reached.
  restore = await failing(page, 'POST', '/api/auth/sign-out', unreachable)
  await tabTo(page, email)
  await page.keyboard.press('Enter')
  await expect(page.getByRole('menuitem', { name: 'Sign out' })).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(alertSaying(page, 'You are still signed in')).toBeVisible()
  // Two known violations, each waiting on the owner. While the menu is
  // open, its library (Radix) hides the rest of the page from assistive
  // technology with aria-hidden, though the page keeps controls that take
  // focus (serious), failure or not. And the failure's alert sits inside
  // the menu, which ARIA allows to hold only menu items (critical): moving
  // it out of the menu changes where the approved message shows.
  await checkAccessibility(page, 'in the account menu, still signed in', [
    { rule: 'aria-hidden-focus', elements: /^<(header|main)\b/ },
    {
      rule: 'aria-required-children',
      elements: /^<div[^>]* role="menu"/,
      because: /not allowed: \[role=alert\]$/m,
    },
  ])
  await page.keyboard.press('Escape')
  await restore()

  // The error boundary, for a game the screen cannot draw.
  restore = await failing(page, 'GET', gameApiPath, route =>
    route.fulfill({ json: {} })
  )
  await page.goto(gamePath)
  await expect(alertSaying(page, 'Something went wrong')).toBeVisible()
  await checkAccessibility(page, 'in the error boundary')
  await focusAction(page, 'Reload')
  await restore()

  // The not-found page, and its way back to Play.
  await page.goto('/no-such-page')
  await expect(alertSaying(page, 'Page not found')).toBeVisible()
  await checkAccessibility(page, 'on the not-found page')
  await focusAction(page, 'Go to Play')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'New game' })).toBeVisible()
})
