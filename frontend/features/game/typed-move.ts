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
// is ignored.
//
// Text that can be read more than one way is matched in every way it can be
// read, and is ambiguous when the readings find different moves: "B1c3" is
// both the move from b1 in UCI form and a bishop's from the first rank. Case
// never turns a bishop into a pawn or back, as B and b are the only letters
// whose case can change the move: a capital B is a bishop ("Bxc3", "BXC3",
// "B2xc3"), unless only a rank follows it or the move promotes, as in a
// b-pawn's move ("B4", "B8=Q", "BXA8=Q"); a small b before a rank or a
// capture mark is the b-file ("b4", "bxc3"). A move in UCI form names only
// squares, so its case never matters.
export function matchTypedMove(
  typed: string,
  moves: readonly NotatedMove[]
): TypedMove {
  const text = withoutMark(typed.trim()).replace(/^0-0(-0)?$/, castling =>
    castling.replaceAll('0', 'O')
  )
  if (text === '') return { kind: 'notAMove' }

  const bishop = bishopWritten(text)
  const samePiece = (move: NotatedMove) =>
    bishop === undefined || (pieceOf(move) === 'B') === bishop
  const lower = text.toLowerCase()
  // Every move the text fits in some reading, each once, starting with any
  // it matches exactly, as listed.
  const fits = new Set<NotatedMove>(
    moves.filter(move => move.uci === text || withoutMark(move.san) === text)
  )

  // UCI form, by its squares alone, and notation as listed, held to the
  // piece the first letter names.
  for (const move of moves) {
    if (
      move.uci.toLowerCase() === lower ||
      (withoutMark(move.san).toLowerCase() === lower && samePiece(move))
    ) {
      fits.add(move)
    }
  }

  // A piece move, matched by its piece, capture and square, and by as much
  // of its starting square as was written: none (Nd2, ambiguous when both
  // knights can go there), a file or rank (Ngf3), or all of it (Ng1f3).
  // After a capital B, the bishop's reading, which ignoring case would read
  // as the b-pawn's ("BXc3").
  const reading =
    bishop === true
      ? parseSan(`B${text.slice(1).toLowerCase()}`)
      : (parseSan(text) ?? parseSan(text, true))
  if (reading && !reading.castling && reading.piece) {
    for (const move of moves) {
      const listed = parseSan(move.san)
      if (
        samePiece(move) &&
        listed !== undefined &&
        !listed.castling &&
        listed.piece === reading.piece &&
        listed.capture === reading.capture &&
        listed.square === reading.square &&
        startsFrom(move.uci, reading.from)
      ) {
        fits.add(move)
      }
    }
  }

  const [first, ...others] = fits
  if (first && others.length === 0) return { kind: 'move', uci: first.uci }
  if (first) return { kind: 'ambiguous' }
  return reading || UCI_PATTERN.test(text)
    ? { kind: 'notLegal' }
    : { kind: 'notAMove' }
}

// Whether `text` names a bishop (true), a move from the b-file (false), or
// says nothing either way, from its first letter as typed.
function bishopWritten(text: string): boolean | undefined {
  // A b-pawn's move written with a capital: a rank alone (b4), or any move
  // that promotes, which only a pawn does (b8=Q, bxa8=Q).
  if (/^B[1-8]$|^B(x[a-h])?[18]=[QRBN]$/i.test(text)) return false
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
