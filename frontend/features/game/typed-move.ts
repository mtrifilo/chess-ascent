import type { components } from '@/types/api'

import { parseSan, withoutMark } from './notation'

// A move typed into the game screen's field, matched against the legal moves
// the API sent with their notation. The API is the only authority on the
// rules: nothing here knows how a piece moves, only how a move is written.

export type NotatedMove = components['schemas']['LegalMoveResponse']

// What the typed text is: one of the listed moves, or why it is none of
// them. `notAMove`: it is not written as a move at all. `notLegal`: it is
// written as a move, but no listed move fits it. `ambiguous`: more than one
// listed move fits it.
export type TypedMove =
  | { kind: 'move'; uci: string }
  | { kind: 'notAMove' }
  | { kind: 'notLegal' }
  | { kind: 'ambiguous' }

// A move in UCI form, in either case.
const UCI_PATTERN = /^[a-h][1-8][a-h][1-8][qrbn]?$/i

// Matches `typed` against `moves`. It forgives only what cannot change which
// move is meant: spaces around the move, a check or mate mark left out (or
// added where the move gives none), zeros for the letter O in castling, and
// letter case where only one listed move fits once case is ignored. So
// "BXC3" fits both the pawn capture bxc3 and the bishop move Bxc3, and is
// ambiguous, while "bxc3" and "Bxc3" are each exactly one of them.
export function matchTypedMove(
  typed: string,
  moves: readonly NotatedMove[]
): TypedMove {
  const text = withoutMark(typed.trim()).replace(/^0-0(-0)?$/, castling =>
    castling.replaceAll('0', 'O')
  )
  if (text === '') return { kind: 'notAMove' }

  const exact = moves.filter(
    move => move.uci === text || withoutMark(move.san) === text
  )
  if (exact.length === 1) return { kind: 'move', uci: exact[0].uci }

  const lower = text.toLowerCase()
  const anyCase = moves.filter(
    move =>
      move.uci.toLowerCase() === lower ||
      withoutMark(move.san).toLowerCase() === lower
  )
  if (anyCase.length === 1) return { kind: 'move', uci: anyCase[0].uci }
  if (anyCase.length > 1) return { kind: 'ambiguous' }

  // A piece move written without the square or file that the notation adds
  // when two pieces of a kind can make it, such as Nd2 for Nbd2 and Nfd2.
  const undistinguished = moves.filter(move => {
    const san = parseSan(move.san)
    if (!san || san.castling || !san.piece) return false
    const written = `${san.piece}${san.capture ? 'x' : ''}${san.square}`
    return written.toLowerCase() === lower
  })
  if (undistinguished.length > 1) return { kind: 'ambiguous' }

  return parseSan(text, true) || UCI_PATTERN.test(text)
    ? { kind: 'notLegal' }
    : { kind: 'notAMove' }
}
