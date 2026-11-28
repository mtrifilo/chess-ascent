import type { Side } from '@/components/chess-board/chess-board'

import {
  END_REASON_TEXT,
  playerName,
  resultTitle,
  sideLabel,
  type Game,
} from './game-state'

// What the game screen tells a screen reader, in words rather than notation,
// which a screen reader spells out letter by letter. Each move is described
// from its own standard notation as the API gives it: the piece letter, the
// capture mark, castling, the promoted piece and the check mark. Nothing
// here looks at the board.

const PIECE_WORDS: Record<string, string> = {
  K: 'king',
  Q: 'queen',
  R: 'rook',
  B: 'bishop',
  N: 'knight',
}

// A move in standard algebraic notation: the piece letter (none for a pawn),
// the square or file that tells two such pieces apart, the capture mark, the
// square it arrives on, the piece a pawn becomes, and the check or mate mark.
const SAN_PARTS =
  /^([KQRBN])?[a-h]?[1-8]?(x)?([a-h][1-8])(?:=([QRBN]))?([+#])?$/

// A move by `side`, such as "White: knight to f3.", "Black: pawn takes on
// d5.", "White castles kingside." or "White: pawn to e8, promotes to
// queen.", with "Check." after a move that gives check. A move that gives
// mate has no "Check.": the result that follows it says "Checkmate.".
export function moveAnnouncement(san: string, side: Side): string {
  const who = sideLabel(side)
  const check = san.endsWith('+') ? ' Check.' : ''
  const castling = san.replace(/[+#]$/, '')
  if (castling === 'O-O') return `${who} castles kingside.${check}`
  if (castling === 'O-O-O') return `${who} castles queenside.${check}`

  const parts = SAN_PARTS.exec(san)
  // Every move the API sends matches; anything else is read as it is written.
  if (!parts) return `${who}: ${san}.`
  const [, piece, capture, square, promotion] = parts
  const moved = piece ? PIECE_WORDS[piece] : 'pawn'
  const where = capture ? `takes on ${square}` : `to ${square}`
  const promotes = promotion ? `, promotes to ${PIECE_WORDS[promotion]}` : ''
  return `${who}: ${moved} ${where}${promotes}.${check}`
}

// The computer starting on its reply, such as "Maia 800 is thinking.".
export function thinkingAnnouncement(game: Game, side: Side): string {
  return `${playerName(game, side)} is thinking.`
}

// The result panel's heading and line, read together, such as "You won.
// Checkmate." or "Maia 800 won. You resigned.".
export function resultAnnouncement(game: Game): string | undefined {
  if (!game.result || !game.endReason) return undefined
  return `${resultTitle(game, game.result)}. ${END_REASON_TEXT[game.endReason]}`
}
