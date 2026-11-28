// What the app says when a request fails: the one place that turns a failed
// request into a message, with the words of every error state, the error
// boundary's and the not-found page's. A screen asks `failureMessage` with
// where the failure happened and what was thrown, and shows the answer in a
// FailureAlert (components/failure-alert.tsx); no screen words a failed
// request itself. The answers that are not failures keep their own approved
// wording in their screens: a refused sign-in, an email already in use, and
// the field messages. The API's own `detail` text is never shown: it is
// written for whoever calls the API, not for a player.

// A request the API answered with a status the caller does not handle. It
// keeps the status and the body, which for this API is a ProblemDetails
// document, so the message can depend on both. Its own message names the
// call and the status only, as the query cache writes it to the console
// (query-client.ts): a request body, which may hold a password, never goes
// into it.
export class RequestFailed extends Error {
  constructor(
    call: string,
    readonly status: number,
    readonly problem: unknown
  ) {
    super(`${call} answered ${status}.`)
    this.name = 'RequestFailed'
  }
}

// Where a request failed, one for each row of the approved wording.
export type FailurePlace =
  | 'session'
  | 'sign-in'
  | 'sign-up'
  | 'sign-out'
  | 'new-game'
  | 'game'
  | 'move'
  | 'resign'
  | 'hint'
  | 'game-list'

// The label of the alert's own button, where it has one. Where the approved
// wording names the form's, the confirmation's or the Hint button instead,
// or no action at all, the alert has none: that control is already on the
// screen. The screen that shows a message with an action gives FailureAlert
// what the button does; a place whose message gains an action needs its
// screen to give one too, or the button does nothing.
export type FailureAction = 'Try again' | 'Reload' | 'Go to Play'

export type FailureMessage = {
  title: string
  line: string
  action?: FailureAction
}

const SERVER_NOT_REACHED = 'The server could not be reached. Try again.'
const CHECK_CONNECTION = 'Check your connection, then try again.'

// The message for each place when the server could not be reached or
// answered with a fault: the two read the same, since a player can do the
// same thing about either.
const FAILED: Record<FailurePlace, FailureMessage> = {
  session: {
    title: 'Could not reach the server',
    line: CHECK_CONNECTION,
    action: 'Try again',
  },
  'sign-in': { title: 'You were not signed in', line: SERVER_NOT_REACHED },
  'sign-up': {
    title: 'Your account was not created',
    line: SERVER_NOT_REACHED,
  },
  'sign-out': { title: 'You are still signed in', line: SERVER_NOT_REACHED },
  'new-game': { title: 'The game was not started', line: SERVER_NOT_REACHED },
  game: {
    title: 'This game could not be loaded',
    line: CHECK_CONNECTION,
    action: 'Try again',
  },
  move: {
    title: 'Your move was not sent',
    line: 'The connection to the server was lost. The board shows the position before your move.',
    action: 'Try again',
  },
  resign: { title: 'The game was not resigned', line: SERVER_NOT_REACHED },
  hint: {
    title: 'The hint could not be loaded',
    line: 'Try again in a moment.',
  },
  'game-list': {
    title: 'Your games could not be loaded',
    line: CHECK_CONNECTION,
    action: 'Try again',
  },
}

// The places where a 503 means the computer opponent did not answer, and
// what is said there instead.
const OPPONENT_UNAVAILABLE: Partial<Record<FailurePlace, FailureMessage>> = {
  'new-game': {
    ...FAILED['new-game'],
    line: 'The computer opponent is not available right now. Try again in a moment.',
  },
  move: {
    ...FAILED.move,
    line: 'The computer opponent is not available right now. The board shows the position before your move.',
  },
}

// Answers that are not failures at a place, because its screen acts on them
// itself: sign-in's 400 and sign-up's 400 and 409 have their approved field
// messages, a move's, a resignation's and a hint's 409 load the game again,
// and a game's 404 shows the not-found page. The screens handle these before
// anything is thrown; they are named here so that the mapping never words
// them. A 401 is not a failure anywhere: the API client sends the visitor to
// sign in (lib/api.ts), and sign-in's own 401 is its approved refusal.
const ANSWERS: Partial<Record<FailurePlace, readonly number[]>> = {
  'sign-in': [400],
  'sign-up': [400, 409],
  move: [409],
  resign: [409],
  hint: [409],
  game: [404],
}

// What to say about `failure`, thrown by a request made at `place`, or
// undefined when there is none or it is not a failure there. Anything other
// than an answer from the API, such as fetch failing because the server
// cannot be reached, reads as a failure.
export function failureMessage(
  place: FailurePlace,
  failure: unknown
): FailureMessage | undefined {
  if (failure === null || failure === undefined) return undefined
  if (failure instanceof RequestFailed) {
    if (failure.status === 401) return undefined
    if (ANSWERS[place]?.includes(failure.status)) return undefined
    const unavailable = OPPONENT_UNAVAILABLE[place]
    if (unavailable && isOpponentUnavailable(failure)) return unavailable
  }
  return FAILED[place]
}

// A 503 from the API itself, which answers with a ProblemDetails document
// whose own status is 503. A 503 from something in front of the API, such
// as a proxy's error page, is not about the computer opponent and reads as
// any other fault.
function isOpponentUnavailable(failure: RequestFailed): boolean {
  return (
    failure.status === 503 &&
    typeof failure.problem === 'object' &&
    failure.problem !== null &&
    'status' in failure.problem &&
    failure.problem.status === 503
  )
}

// The error boundary's message, for an unexpected error while a page
// renders (app/error.tsx).
export const PAGE_ERROR_MESSAGE: FailureMessage = {
  title: 'Something went wrong',
  line: 'Reload the page to carry on. Your games are saved.',
  action: 'Reload',
}

// The not-found page's message, for an unknown address and for a game the
// player does not have, alike (app/not-found.tsx).
export const NOT_FOUND_MESSAGE: FailureMessage = {
  title: 'Page not found',
  line: 'There is nothing at this address.',
  action: 'Go to Play',
}
