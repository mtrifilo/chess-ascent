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
      capture: boolean
      square: string
      promotion: PieceLetter | undefined
    }

// The piece letter, the file or square that tells two such pieces apart,
// the capture mark, the square the piece arrives on, and the piece a pawn
// becomes.
const MOVE = /^([KQRBN])?([a-h]?[1-8]?)(x)?([a-h][1-8])(?:=([QRBN]))?$/

// A move with its check or mate mark taken off.
export function withoutMark(san: string): string {
  return san.replace(/[+#]+$/, '')
}

// Reads `text` as a move in standard algebraic notation, with or without a
// check or mate mark, or gives undefined when it is not written as one. With
// `ignoreCase`, letters may be in either case.
export function parseSan(
  text: string,
  ignoreCase = false
): SanMove | undefined {
  const san = withoutMark(text)
  const castling = ignoreCase ? san.toUpperCase() : san
  if (castling === 'O-O') return { castling: 'kingside' }
  if (castling === 'O-O-O') return { castling: 'queenside' }

  const parts = (ignoreCase ? new RegExp(MOVE.source, 'i') : MOVE).exec(san)
  if (!parts) return undefined
  const [, piece, from, capture, square, promotion] = parts
  // Only a pawn promotes, and a pawn is told apart by its file alone, which
  // it is written with only when it captures.
  const writtenAsPawn = from === '' || (/^[a-h]$/i.test(from) && !!capture)
  if (piece ? promotion : !writtenAsPawn) return undefined
  return {
    piece: piece?.toUpperCase() as PieceLetter | undefined,
    capture: !!capture,
    square: square.toLowerCase(),
    promotion: promotion?.toUpperCase() as PieceLetter | undefined,
  }
}
