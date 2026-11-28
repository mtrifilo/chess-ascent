import { describe, expect, it } from 'vitest'

import {
  failureMessage,
  type FailurePlace,
  NOT_FOUND_MESSAGE,
  PAGE_ERROR_MESSAGE,
  RequestFailed,
} from './failure-messages'

// A failure as each kind of request throws it.
const answered = (status: number, problem: unknown = { status }) =>
  new RequestFailed('a call', status, problem)
const unreachable = new TypeError('Failed to fetch')

// Every way a request fails that reads the same: the server could not be
// reached, or it answered with a fault or a status the screen does not
// expect.
const FAILURES: [string, unknown][] = [
  ['the server cannot be reached', unreachable],
  ['the API fails', answered(500)],
  ['the API refuses the request', answered(403)],
  ['something in front of the API answers 503', answered(503, undefined)],
  ['the API answers 503 at a place where that has no row', answered(503)],
]

describe('failureMessage', () => {
  // The approved wording, row by row.
  describe.each<[FailurePlace, string, string, string | undefined]>([
    [
      'session',
      'Could not reach the server',
      'Check your connection, then try again.',
      'Try again',
    ],
    [
      'sign-in',
      'You were not signed in',
      'The server could not be reached. Try again.',
      undefined,
    ],
    [
      'sign-up',
      'Your account was not created',
      'The server could not be reached. Try again.',
      undefined,
    ],
    [
      'sign-out',
      'You are still signed in',
      'The server could not be reached. Try again.',
      undefined,
    ],
    [
      'new-game',
      'The game was not started',
      'The server could not be reached. Try again.',
      undefined,
    ],
    [
      'game',
      'This game could not be loaded',
      'Check your connection, then try again.',
      'Try again',
    ],
    [
      'move',
      'Your move was not sent',
      'The connection to the server was lost. The board shows the position before your move.',
      'Try again',
    ],
    [
      'resign',
      'The game was not resigned',
      'The server could not be reached. Try again.',
      undefined,
    ],
    [
      'hint',
      'The hint could not be loaded',
      'Try again in a moment.',
      undefined,
    ],
    [
      'game-list',
      'Your games could not be loaded',
      'Check your connection, then try again.',
      'Try again',
    ],
  ])('at %s', (place, title, line, action) => {
    it.each(
      FAILURES.filter(
        // A 503 from the API has rows of its own at these two places.
        ([, failure]) =>
          !(
            (place === 'new-game' || place === 'move') &&
            failure instanceof RequestFailed &&
            failure.status === 503 &&
            failure.problem !== undefined
          )
      )
    )('says "%s" alike', (_, failure) => {
      expect(failureMessage(place, failure)).toEqual({ title, line, action })
    })
  })

  describe('when the computer opponent is not available (the API answers 503)', () => {
    it('says the game was not started', () => {
      expect(failureMessage('new-game', answered(503))).toEqual({
        title: 'The game was not started',
        line: 'The computer opponent is not available right now. Try again in a moment.',
      })
    })

    it('says the move was not sent', () => {
      expect(failureMessage('move', answered(503))).toEqual({
        title: 'Your move was not sent',
        line: 'The computer opponent is not available right now. The board shows the position before your move.',
        action: 'Try again',
      })
    })

    it('needs the ProblemDetails to say 503 too', () => {
      expect(failureMessage('move', answered(503, '<html>'))?.line).toBe(
        'The connection to the server was lost. The board shows the position before your move.'
      )
      expect(
        failureMessage('new-game', answered(503, { status: 500 }))?.line
      ).toBe('The server could not be reached. Try again.')
    })
  })

  it('never shows what the API wrote in the ProblemDetails', () => {
    const problem = { status: 503, detail: 'Words for the developer.' }
    for (const place of ['new-game', 'move', 'hint', 'game'] as const) {
      const message = failureMessage(place, answered(503, problem))
      expect(JSON.stringify(message)).not.toContain('Words for the developer.')
    }
  })

  describe('says nothing for an answer that is not a failure', () => {
    it.each<FailurePlace>([
      'session',
      'sign-in',
      'sign-up',
      'sign-out',
      'new-game',
      'game',
      'move',
      'resign',
      'hint',
      'game-list',
    ])('a 401 at %s, which sends the visitor to sign in', place => {
      expect(failureMessage(place, answered(401))).toBeUndefined()
    })

    it.each<[FailurePlace, number, string]>([
      ['sign-in', 400, 'the field messages'],
      ['sign-up', 400, 'the field messages'],
      ['sign-up', 409, 'the duplicate-email message'],
      ['move', 409, 'loading the game again'],
      ['resign', 409, 'loading the game again'],
      ['hint', 409, 'loading the game again'],
      ['game', 404, 'the not-found page'],
    ])('a %s answered %i, which shows %s', (place, status) => {
      expect(failureMessage(place, answered(status))).toBeUndefined()
    })
  })
})

describe('the page-wide messages', () => {
  it('words the error boundary', () => {
    expect(PAGE_ERROR_MESSAGE).toEqual({
      title: 'Something went wrong',
      line: 'Reload the page to carry on. Your games are saved.',
      action: 'Reload',
    })
  })

  it('words the not-found page', () => {
    expect(NOT_FOUND_MESSAGE).toEqual({
      title: 'Page not found',
      line: 'There is nothing at this address.',
      action: 'Go to Play',
    })
  })
})

describe('RequestFailed', () => {
  it('names the call and the status only', () => {
    const failure = new RequestFailed('POST /auth/sign-in', 500, {
      detail: 'secret',
    })
    expect(failure.message).toBe('POST /auth/sign-in answered 500.')
  })
})
