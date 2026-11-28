import type { Role } from '@lichess-org/chessground/types'

import type { Side } from '@/components/chess-board/chess-board'

import {
  END_REASON_TEXT,
  resultTitle,
  sideLabel,
  thinkingText,
  type Game,
} from './game-state'
import { parseSan, type PieceLetter } from './notation'

// What the game screen tells a screen reader, in words rather than notation,
// which a screen reader spells out letter by letter. Each move is described
// from its own standard notation as the API gives it: the piece letter, the
// capture mark, castling, the promoted piece and the check mark. Nothing
// here looks at the board.

// Each piece's name, as the hint line names it (chessground's roles).
const PIECE_WORDS: Record<PieceLetter, Role> = {
  K: 'king',
  Q: 'queen',
  R: 'rook',
  B: 'bishop',
  N: 'knight',
}

// A move by `side`, such as "White: knight to f3.", "Black: pawn takes on
// d5.", "White castles kingside." or "White: pawn to e8, promotes to
// queen.", with "Check." after a move that gives check. A move that gives
// mate has no "Check.": the result that follows it says "Checkmate.".
export function moveAnnouncement(san: string, side: Side): string {
  const who = sideLabel(side)
  const check = san.endsWith('+') ? ' Check.' : ''
  const move = parseSan(san)
  // Every move the API sends is read; anything else is said as it is written.
  if (!move) return `${who}: ${san}.`
  if (move.castling) return `${who} castles ${move.castling}.${check}`

  const { piece, capture, square, promotion } = move
  const moved = piece ? PIECE_WORDS[piece] : 'pawn'
  const where = capture ? `takes on ${square}` : `to ${square}`
  const promotes = promotion ? `, promotes to ${PIECE_WORDS[promotion]}` : ''
  return `${who}: ${moved} ${where}${promotes}.${check}`
}

// The computer starting on its reply, such as "Maia 800 is thinking.".
export function thinkingAnnouncement(game: Game, side: Side): string {
  return `${thinkingText(game, side)}.`
}

// The result panel's heading and line, read together, such as "You won.
// Checkmate." or "Maia 800 won. You resigned.".
export function resultAnnouncement(game: Game): string | undefined {
  if (!game.result || !game.endReason) return undefined
  return `${resultTitle(game, game.result)}. ${END_REASON_TEXT[game.endReason]}`
}
