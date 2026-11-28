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
// added where the move gives none), zeros for the letter O in castling, a
// piece move written with more of its starting square than it needs (Ngf3,
// Ng1f3 for Nf3), and letter case where only one listed move fits once case
// is ignored. Case never turns a bishop into a pawn or back, as B and b are
// the only letters whose case can change the move: a text that starts with
// a capital B is a bishop's move ("Bxc3", "BXC3"), and one that starts with
// a small b and then a rank or a capture mark is a move from the b-file
// ("bxc3", "b4", "b2c3"), each refused when no such move is listed.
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

  const bishop = bishopWritten(text)
  const samePiece = (move: NotatedMove) =>
    bishop === undefined || (pieceOf(move) === 'B') === bishop
  const lower = text.toLowerCase()
  const anyCase = moves.filter(
    move =>
      (move.uci.toLowerCase() === lower ||
        withoutMark(move.san).toLowerCase() === lower) &&
      samePiece(move)
  )
  if (anyCase.length === 1) return { kind: 'move', uci: anyCase[0].uci }
  if (anyCase.length > 1) return { kind: 'ambiguous' }

  // A piece move, matched by its piece, capture and square, and by as much
  // of its starting square as was written: none (Nd2, ambiguous when both
  // knights can go there), a file or rank (Ngf3), or all of it (Ng1f3).
  const reading = parseSan(text) ?? parseSan(text, true)
  if (reading && !reading.castling && reading.piece) {
    const fits = moves.filter(move => {
      const listed = parseSan(move.san)
      return (
        samePiece(move) &&
        listed !== undefined &&
        !listed.castling &&
        listed.piece === reading.piece &&
        listed.capture === reading.capture &&
        listed.square === reading.square &&
        startsFrom(move.uci, reading.from)
      )
    })
    if (fits.length === 1) return { kind: 'move', uci: fits[0].uci }
    if (fits.length > 1) return { kind: 'ambiguous' }
  }

  return reading || UCI_PATTERN.test(text)
    ? { kind: 'notLegal' }
    : { kind: 'notAMove' }
}

// Whether `text` names a bishop (true), a move from the b-file (false), or
// says nothing either way, from its first letter as typed.
function bishopWritten(text: string): boolean | undefined {
  if (text.startsWith('B')) return true
  if (/^b[1-8x]/i.test(text)) return false
  return undefined
}

// The piece letter of a listed move, or undefined for a pawn or castling.
function pieceOf(move: NotatedMove) {
  const listed = parseSan(move.san)
  return listed && !listed.castling ? listed.piece : undefined
}

// Whether the move `uci` leaves a square that `from` describes: any square
// when it is empty, else the file, the rank or the whole square written.
function startsFrom(uci: string, from: string): boolean {
  return [...from].every(part => uci.slice(0, 2).includes(part))
}
