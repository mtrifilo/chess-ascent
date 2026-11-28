import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'

// What the end-to-end tests that drive the app from the keyboard share: the
// accessibility check each state passes, moving focus by name, and reading
// what the game screen announces.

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

// Each route and state is checked by axe, once anything animating, such as
// a menu fading in, has finished. The test fails on any critical or serious
// violation but the primary button's label contrast above, and the rules in
// `known`, each of which a state names with the reason; those are reported,
// in the run's output and with the test, with the state they were found in
// and the elements.
export async function checkAccessibility(
  page: Page,
  state: string,
  known: string[] = []
) {
  await page.evaluate(() =>
    Promise.all(document.getAnimations().map(animation => animation.finished))
  )
  const isKnown = (violation: Result) =>
    isPrimaryLabelContrast(violation) || known.includes(violation.id)
  const { violations } = await new AxeBuilder({ page })
    // The development server's own overlay, which a build does not have.
    .exclude('nextjs-portal')
    .analyze()
  const describe = (violation: Result) =>
    `${state}: ${violation.id}, ${violation.help}: ${violation.nodes
      .map(node => node.target.join(' '))
      .join(', ')}`
  for (const violation of violations.filter(isKnown)) {
    test.info().annotations.push({
      type: 'known accessibility violation',
      description: describe(violation),
    })
    console.log(
      `Known ${violation.impact} accessibility violation ${describe(violation)}`
    )
  }
  expect(
    violations
      .filter(
        violation =>
          (violation.impact === 'critical' || violation.impact === 'serious') &&
          !isKnown(violation)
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
export async function tabTo(
  page: Page,
  name: string | RegExp,
  backwards = false
) {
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
export async function listenToAnnouncements(page: Page) {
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
export async function announced(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const { said } = window as unknown as { said: string[] }
    return said.splice(0)
  })
}
