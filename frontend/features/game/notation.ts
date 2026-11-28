// Standard algebraic notation, read as the API writes it: what the move
// field matches typed text against, and what each announcement is built
// from. Only how a move is written is known here, never how a piece moves.

export type PieceLetter = 'K' | 'Q' | 'R' | 'B' | 'N'

export type SanMove =
  | { castling: 'kingside' | 'queenside' }
  | {
      castling?: undefined
      // Absent for a pawn.
      piece: PieceLetter | undefined
      // The file, rank or square written before the destination, as in
      // "Nbd2", "exd5" or "Ng1f3"; empty when there is none.
      from: string
      capture: boolean
      square: string
      promotion: PieceLetter | undefined
    }

// A pawn move: the file it leaves when it captures, the capture mark, the
// square it arrives on and the piece it becomes, as in "exd8=Q".
const PAWN_MOVE = /^(?:([a-h])(x))?([a-h][1-8])(?:=([QRBN]))?$/
// A piece move: its letter, any file, rank or square that tells two such
// pieces apart, the capture mark and the square, as in "Nbxd2".
const PIECE_MOVE = /^([KQRBN])([a-h]?[1-8]?)(x)?([a-h][1-8])$/

// A move with its check or mate mark taken off.
export function withoutMark(san: string): string {
  return san.replace(/[+#]+$/, '')
}

// Reads `text` as a move in standard algebraic notation, with or without a
// check or mate mark, or gives undefined when it is not written as one.
// With `ignoreCase`, letters may be in either case; a text that reads both
// as a pawn move and as a piece move, such as "BXC3", reads as the pawn's.
export function parseSan(
  text: string,
  ignoreCase = false
): SanMove | undefined {
  const san = withoutMark(text)
  const castling = ignoreCase ? san.toUpperCase() : san
  if (castling === 'O-O') return { castling: 'kingside' }
  if (castling === 'O-O-O') return { castling: 'queenside' }

  const flags = ignoreCase ? 'i' : ''
  const pawn = new RegExp(PAWN_MOVE.source, flags).exec(san)
  if (pawn) {
    const [, file, capture, square, promotion] = pawn
    return {
      piece: undefined,
      from: file?.toLowerCase() ?? '',
      capture: !!capture,
      square: square.toLowerCase(),
      promotion: promotion?.toUpperCase() as PieceLetter | undefined,
    }
  }
  const piece = new RegExp(PIECE_MOVE.source, flags).exec(san)
  if (piece) {
    const [, letter, from, capture, square] = piece
    return {
      piece: letter.toUpperCase() as PieceLetter,
      from: from.toLowerCase(),
      capture: !!capture,
      square: square.toLowerCase(),
      promotion: undefined,
    }
  }
  return undefined
}
