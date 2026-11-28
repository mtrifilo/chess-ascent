import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'

// A whole game from the keyboard alone, with no pointer event: sign up, open
// My games while it is empty, start a game, ask for a hint, open and cancel
// the resign confirmation, play moves through the move field (castling with
// zeros, a promotion in UCI form), leave for My games and resume, mate, and
// step through the replay. Along the way axe checks each page in each state
// it reaches, signed out and signed in.
//
// The API's computer plays the first legal move in ordinal order of its
// coordinates (playwright.config.ts), so the game is always 1. e4 a5 2. Nf3
// a4 3. Bc4 a3 4. O-O axb2 5. Bxb2 Rxa2 6. h4 Ra1 7. h5 Ra2 8. h6 Ra1
// 9. hxg7 Ra2 10. gxh8=Q Ra1 11. Qxg8 Ra2 12. Bxf7#. There is no hint
// engine here, so the hint's answer is given by the test (see below).

const email = `e2e-keys-${Date.now()}-${Math.random().toString(36).slice(2, 10)}@example.com`
const password = 'Keyboard-test-1' // gitleaks:allow (made up for this test)

// One violation axe reports, as its builder types it.
type Result = Awaited<ReturnType<AxeBuilder['analyze']>>['violations'][number]

// The one serious violation the approved colours cause: the paper label on
// the orange primary button measures 3.71:1, under the 4.5:1 that text of
// its size needs. Changing either colour is the owner's decision.
const PRIMARY_LABEL = { fgColor: '#f4f1ea', bgColor: '#d2541b' }

function isPrimaryLabelContrast(violation: Result): boolean {
  return (
    violation.id === 'color-contrast' &&
    violation.nodes.every(node =>
      node.any.some(
        check =>
          check.data?.fgColor === PRIMARY_LABEL.fgColor &&
          check.data?.bgColor === PRIMARY_LABEL.bgColor
      )
    )
  )
}

// Each route and state is checked by axe. The test fails on any critical or
// serious violation but the primary button's label contrast above, which is
// reported, in the run's output and with the test, with the state it was
// found in and the elements.
async function checkAccessibility(page: Page, state: string) {
  const { violations } = await new AxeBuilder({ page })
    // The development server's own overlay, which a build does not have.
    .exclude('nextjs-portal')
    .analyze()
  const describe = (violation: Result) =>
    `${state}: ${violation.id}, ${violation.help}: ${violation.nodes
      .map(node => node.target.join(' '))
      .join(', ')}`
  for (const violation of violations.filter(isPrimaryLabelContrast)) {
    test.info().annotations.push({
      type: 'known serious accessibility violation',
      description: describe(violation),
    })
    console.log(`Known serious accessibility violation ${describe(violation)}`)
  }
  expect(
    violations
      .filter(
        violation =>
          violation.impact === 'critical' ||
          (violation.impact === 'serious' && !isPrimaryLabelContrast(violation))
      )
      .map(describe),
    `critical or serious violations ${state}`
  ).toEqual([])
}

// Presses Tab (or, `backwards`, Shift+Tab) until the element with focus has
// `name`, as a person would read it; fails after a page's worth of presses.
// Focus is read from the document rather than with `:focus`, which also
// matches the development server's overlay when its button has focus inside
// its shadow root.
async function tabTo(page: Page, name: string | RegExp, backwards = false) {
  for (let presses = 0; presses < 40; presses++) {
    await page.keyboard.press(backwards ? 'Shift+Tab' : 'Tab')
    const label = await page.evaluate(() => {
      const element = document.activeElement
      if (!element) return ''
      return (
        element.getAttribute('aria-label') ??
        (element as HTMLInputElement).labels?.[0]?.textContent ??
        element.textContent ??
        ''
      ).trim()
    })
    if (typeof name === 'string' ? label === name : name.test(label)) return
  }
  throw new Error(`Tab never reached ${name}`)
}

// Everything put into the game screen's announcement region, in order. The
// region (features/game/game-announcements.tsx) is a status region whose
// paragraph is replaced for each announcement, so each paragraph added is
// one announcement.
async function listenToAnnouncements(page: Page) {
  await page.addInitScript(() => {
    const said: string[] = []
    Object.assign(window, { said })
    new MutationObserver(records => {
      for (const record of records) {
        for (const node of record.addedNodes) {
          if (
            node instanceof HTMLParagraphElement &&
            node.parentElement?.getAttribute('role') === 'status'
          ) {
            said.push(node.textContent ?? '')
          }
        }
      }
    }).observe(document, { childList: true, subtree: true })
  })
}

// The announcements since the last call.
async function announced(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const { said } = window as unknown as { said: string[] }
    return said.splice(0)
  })
}

test('a game played from the keyboard alone, every route checked by axe', async ({
  page,
}) => {
  test.setTimeout(240_000)
  await listenToAnnouncements(page)
  // Counts pointer presses that reach the page: there must be none.
  await page.addInitScript(() => {
    let pointer = 0
    for (const type of ['pointerdown', 'mousedown', 'touchstart'])
      window.addEventListener(type, () => pointer++, true)
    Object.assign(window, { pointerPresses: () => pointer })
  })
  // The hint engine is not installed here, so the hint's answer comes from
  // the test: the knight on g1 to f3, a legal move after 1. e4 a5.
  await page.route('**/api/games/*/hints', route =>
    route.fulfill({ json: { from: 'g1', to: 'f3' } })
  )

  // Signed out.
  for (const path of ['/', '/sign-in', '/no-such-page']) {
    await page.goto(path)
    await page.waitForLoadState('networkidle')
    await checkAccessibility(page, `signed out at ${path}`)
  }
  // As in smoke.spec.ts: typing waits until the page has asked who is
  // signed in, by when React has taken over the form, since under `next
  // dev` text typed before then is cleared.
  const sessionChecked = page.waitForResponse(
    response => new URL(response.url()).pathname === '/api/auth/me'
  )
  await page.goto('/sign-up')
  await sessionChecked
  await checkAccessibility(page, 'signed out at /sign-up')

  await tabTo(page, 'Email')
  await page.keyboard.type(email)
  await page.keyboard.press('Tab')
  await page.keyboard.type(password)
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'New game' })).toBeVisible()
  await checkAccessibility(page, 'signed in at /play')

  // My games, empty, and back to a new game from there.
  await tabTo(page, 'My games')
  await page.keyboard.press('Enter')
  await expect(page.getByText('No games yet.')).toBeVisible()
  await checkAccessibility(page, 'in My games with no games')
  await tabTo(page, 'New game')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'New game' })).toBeVisible()
  await tabTo(page, 'Start game')
  await page.keyboard.press('Enter')

  const yourMove = page.getByRole('heading', { name: 'Your move' })
  const field = page.getByRole('textbox', { name: 'Type a move' })
  await expect(yourMove).toBeVisible()
  await checkAccessibility(page, "in a game, on the player's turn")
  await announced(page)

  // A move typed into the field, what is announced until the reply is
  // shown, and the field back with focus for the next move.
  async function play(move: string, ...expected: string[]) {
    await expect(field).toBeFocused()
    await page.keyboard.type(move)
    await page.keyboard.press('Enter')
    const said: string[] = []
    await expect
      .poll(async () => {
        said.push(...(await announced(page)))
        return said
      })
      .toEqual(expected)
    await expect(field).toBeFocused()
    await expect(field).toHaveValue('')
  }

  await tabTo(page, 'Type a move')
  await page.keyboard.type('e5')
  await page.keyboard.press('Enter')
  await expect(page.getByText('That move is not legal here.')).toHaveCount(2)
  await page.keyboard.press('ControlOrMeta+A')
  await page.keyboard.press('Backspace')
  expect(await announced(page)).toEqual(['That move is not legal here.'])
  await play(
    'e4',
    'White: pawn to e4. Maia 800 is thinking.',
    'Black: pawn to a5.'
  )

  // A hint, in two presses, each line announced.
  await tabTo(page, 'Hint')
  await page.keyboard.press('Enter')
  await expect(
    page.getByText('Hint: move the knight on g1.', { exact: true }).first()
  ).toBeVisible()
  await page.keyboard.press('Enter')
  await expect(
    page.getByText('Hint: knight from g1 to f3.', { exact: true }).first()
  ).toBeVisible()
  await checkAccessibility(page, 'in a game, with the hint shown')
  expect(await announced(page)).toEqual([
    'Hint: move the knight on g1.',
    'Hint: knight from g1 to f3.',
  ])

  // The resign confirmation takes focus, and Cancel gives it back.
  await tabTo(page, 'Resign')
  await page.keyboard.press('Enter')
  const cancel = page.getByRole('button', { name: 'Cancel' })
  await expect(cancel).toBeFocused()
  await checkAccessibility(page, 'in a game, in the resign confirmation')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('button', { name: 'Resign' })).toBeFocused()

  await tabTo(page, 'Type a move', true)
  await expect(field).toBeFocused()
  await play(
    'Nf3',
    'White: knight to f3. Maia 800 is thinking.',
    'Black: pawn to a4.'
  )
  await play(
    'bc4',
    'White: bishop to c4. Maia 800 is thinking.',
    'Black: pawn to a3.'
  )
  await play(
    '0-0',
    'White castles kingside. Maia 800 is thinking.',
    'Black: pawn takes on b2.'
  )

  // Back to My games in the top bar, which lists the game, and back to the
  // game by Resume.
  await tabTo(page, 'My games', true)
  await expect(page.getByRole('link', { name: 'My games' })).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Unfinished' })).toBeVisible()
  await checkAccessibility(page, 'in My games with a game')
  await tabTo(page, /^Resume, Maia 800, White, In progress, move 5, /)
  await page.keyboard.press('Enter')
  await expect(yourMove).toBeVisible()
  expect(await announced(page)).toEqual([])

  await tabTo(page, 'Type a move')
  await play(
    'Bxb2',
    'White: bishop takes on b2. Maia 800 is thinking.',
    'Black: rook takes on a2.'
  )
  await play(
    'h4',
    'White: pawn to h4. Maia 800 is thinking.',
    'Black: rook takes on a1.'
  )
  await play(
    'h5',
    'White: pawn to h5. Maia 800 is thinking.',
    'Black: rook to a2.'
  )
  await play(
    'h6',
    'White: pawn to h6. Maia 800 is thinking.',
    'Black: rook to a1.'
  )
  await play(
    'hxg7',
    'White: pawn takes on g7. Maia 800 is thinking.',
    'Black: rook to a2.'
  )
  await play(
    'g7h8q',
    'White: pawn takes on h8, promotes to queen. Maia 800 is thinking.',
    'Black: rook to a1.'
  )
  await play(
    'Qxg8',
    'White: queen takes on g8. Maia 800 is thinking.',
    'Black: rook to a2.'
  )

  // Mate: focus goes to the result, which is announced.
  await page.keyboard.type('Bxf7#')
  await page.keyboard.press('Enter')
  const result = page.getByRole('heading', { name: 'You won' })
  await expect(result).toBeFocused()
  await expect(page.getByText('Checkmate.', { exact: true })).toBeVisible()
  expect(await announced(page)).toEqual([
    'White: bishop takes on f7.',
    'You won. Checkmate.',
  ])
  await expect(field).toHaveCount(0)
  await checkAccessibility(page, 'in a game that is over')

  // The replay, stepped from the keyboard. The count of pointer presses
  // starts again with the page.
  await expectNoPointerPresses(page)
  await page.goto('/')
  await checkAccessibility(page, 'signed in at /')
  await tabTo(page, 'My games')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Finished' })).toBeVisible()
  await tabTo(page, /^Review, Maia 800, White, Won, checkmate, /)
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Replay' })).toBeVisible()
  await checkAccessibility(page, 'in the replay')
  const marked = page.locator('button[aria-current="step"]')
  await expect(marked).toHaveText('Bxf7#')
  await tabTo(page, 'First')
  await page.keyboard.press('Enter')
  await expect(marked).toHaveText('e4')
  await page.keyboard.press('ArrowRight')
  await page.keyboard.press('ArrowRight')
  await expect(marked).toHaveText('Nf3')
  await tabTo(page, '4. White O-O')
  await page.keyboard.press('Enter')
  await expect(marked).toHaveText('O-O')
  await expectNoPointerPresses(page)
})

async function expectNoPointerPresses(page: Page) {
  const presses = await page.evaluate(() =>
    (window as unknown as { pointerPresses: () => number }).pointerPresses()
  )
  expect(presses, 'pointer presses').toBe(0)
}
