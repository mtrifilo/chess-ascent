import type { components } from '@/types/api'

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

// A move as it is written, in standard algebraic notation or in UCI form,
// with any check or mate mark already taken off. Letter case is left to the
// caller, which compares with and without it.
const SAN_PATTERN =
  /^(?:O-O(?:-O)?|[KQRBN][a-h]?[1-8]?x?[a-h][1-8]|[a-h](?:x[a-h])?[1-8](?:=[QRBN])?)$/i
const UCI_PATTERN = /^[a-h][1-8][a-h][1-8][qrbn]?$/i

// The piece letter, any square or file that tells two such pieces apart, and
// the rest of a piece move, such as N, b and d2 in "Nbd2".
const PIECE_MOVE_PARTS = /^([KQRBN])[a-h]?[1-8]?(x?[a-h][1-8])$/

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
  const undistinguished = (match: (written: string) => boolean) =>
    moves.filter(move => {
      const parts = PIECE_MOVE_PARTS.exec(withoutMark(move.san))
      return parts !== null && match(parts[1] + parts[2])
    }).length > 1
  if (
    undistinguished(written => written === text) ||
    undistinguished(written => written.toLowerCase() === lower)
  ) {
    return { kind: 'ambiguous' }
  }

  return SAN_PATTERN.test(text) || UCI_PATTERN.test(text)
    ? { kind: 'notLegal' }
    : { kind: 'notAMove' }
}

function withoutMark(san: string): string {
  return san.replace(/[+#]+$/, '')
}
