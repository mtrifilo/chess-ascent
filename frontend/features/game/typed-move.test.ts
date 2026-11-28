import { describe, expect, it } from 'vitest'

import { matchTypedMove, type NotatedMove } from './typed-move'

// Lists of legal moves as the API sends them. Each holds only the moves a
// test needs; the matching never asks whether a list is a real position's.

// White after 1. e4 e5 2. Nf3 d6 3. d4 Nf6: the bishop gives check from b5,
// and both knights reach d2.
const MIDDLEGAME: NotatedMove[] = [
  { uci: 'b1c3', san: 'Nc3' },
  { uci: 'b1d2', san: 'Nbd2' },
  { uci: 'd4e5', san: 'dxe5' },
  { uci: 'e1e2', san: 'Ke2' },
  { uci: 'f1b5', san: 'Bb5+' },
  { uci: 'f3d2', san: 'Nfd2' },
  { uci: 'h2h4', san: 'h4' },
]

// A pawn on b2 and a bishop on d2 can both take on c3; castling is open on
// both sides.
const PAWN_OR_BISHOP: NotatedMove[] = [
  { uci: 'b2c3', san: 'bxc3' },
  { uci: 'd2c3', san: 'Bxc3' },
  { uci: 'e1c1', san: 'O-O-O' },
  { uci: 'e1g1', san: 'O-O' },
]

// A pawn on e7 that can promote on e8, one choice of which gives check, and
// a queen that can mate.
const PROMOTION: NotatedMove[] = [
  { uci: 'e7e8b', san: 'e8=B' },
  { uci: 'e7e8n', san: 'e8=N+' },
  { uci: 'e7e8q', san: 'e8=Q' },
  { uci: 'e7e8r', san: 'e8=R' },
  { uci: 'h5f7', san: 'Qxf7#' },
]

const played = (uci: string) => ({ kind: 'move', uci })

describe('matchTypedMove', () => {
  it('matches a move written as the API lists it, in standard notation', () => {
    expect(matchTypedMove('Nc3', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('dxe5', MIDDLEGAME)).toEqual(played('d4e5'))
    expect(matchTypedMove('Bb5+', MIDDLEGAME)).toEqual(played('f1b5'))
    expect(matchTypedMove('Nbd2', MIDDLEGAME)).toEqual(played('b1d2'))
    expect(matchTypedMove('e8=Q', PROMOTION)).toEqual(played('e7e8q'))
    expect(matchTypedMove('O-O-O', PAWN_OR_BISHOP)).toEqual(played('e1c1'))
  })

  it('matches a move written in UCI form, a promotion and castling included', () => {
    expect(matchTypedMove('h2h4', MIDDLEGAME)).toEqual(played('h2h4'))
    expect(matchTypedMove('e7e8n', PROMOTION)).toEqual(played('e7e8n'))
    expect(matchTypedMove('e1g1', PAWN_OR_BISHOP)).toEqual(played('e1g1'))
  })

  it('ignores spaces around the move', () => {
    expect(matchTypedMove('  Nc3 ', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('\th2h4\n', MIDDLEGAME)).toEqual(played('h2h4'))
  })

  it('accepts a move without its check or mate mark, and with one it does not give', () => {
    expect(matchTypedMove('Bb5', MIDDLEGAME)).toEqual(played('f1b5'))
    expect(matchTypedMove('e8=N', PROMOTION)).toEqual(played('e7e8n'))
    expect(matchTypedMove('Qxf7', PROMOTION)).toEqual(played('h5f7'))
    expect(matchTypedMove('Qxf7+', PROMOTION)).toEqual(played('h5f7'))
    expect(matchTypedMove('Nc3+', MIDDLEGAME)).toEqual(played('b1c3'))
  })

  it('reads zeros as the letter O in castling', () => {
    expect(matchTypedMove('0-0', PAWN_OR_BISHOP)).toEqual(played('e1g1'))
    expect(matchTypedMove('0-0-0', PAWN_OR_BISHOP)).toEqual(played('e1c1'))
  })

  it('ignores letter case where exactly one move fits', () => {
    expect(matchTypedMove('nc3', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('BB5', MIDDLEGAME)).toEqual(played('f1b5'))
    expect(matchTypedMove('H2H4', MIDDLEGAME)).toEqual(played('h2h4'))
    expect(matchTypedMove('E7E8Q', PROMOTION)).toEqual(played('e7e8q'))
    expect(matchTypedMove('o-o', PAWN_OR_BISHOP)).toEqual(played('e1g1'))
  })

  it('reads a move in UCI form by its squares in any case, from the b-file too', () => {
    expect(matchTypedMove('B1C3', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('B1D2', MIDDLEGAME)).toEqual(played('b1d2'))
    // The b-pawn's move, though a bishop could also reach b4.
    const pawnAndBishop: NotatedMove[] = [
      { uci: 'b2b4', san: 'b4' },
      { uci: 'd2b4', san: 'Bb4' },
    ]
    // In capitals it is also the bishop's from the second rank.
    expect(matchTypedMove('B2B4', pawnAndBishop)).toEqual({
      kind: 'ambiguous',
    })
    expect(matchTypedMove('b2b4', pawnAndBishop)).toEqual(played('b2b4'))
    expect(matchTypedMove('B4', pawnAndBishop)).toEqual(played('b2b4'))
    // A bishop that stands on the b-file.
    expect(matchTypedMove('B2C3', [{ uci: 'b2c3', san: 'Bc3' }])).toEqual(
      played('b2c3')
    )
  })

  it('calls text that reads as two different moves ambiguous, and plays the one that fits', () => {
    const knightOrBishop: NotatedMove[] = [
      { uci: 'b1c3', san: 'Nc3' },
      { uci: 'e1c3', san: 'Bc3' },
    ]
    // The move from b1 in UCI form, or the bishop's from the first rank.
    for (const typed of ['B1c3', 'B1C3']) {
      expect(matchTypedMove(typed, knightOrBishop)).toEqual({
        kind: 'ambiguous',
      })
    }
    expect(matchTypedMove('B1c3', [{ uci: 'e1c3', san: 'Bc3' }])).toEqual(
      played('e1c3')
    )
    expect(matchTypedMove('B1C3', [{ uci: 'b1c3', san: 'Nc3' }])).toEqual(
      played('b1c3')
    )
    // A promotion is a pawn's alone.
    expect(matchTypedMove('BXA8=Q', [{ uci: 'b7a8q', san: 'bxa8=Q' }])).toEqual(
      played('b7a8q')
    )
    // Listed exactly as a bishop's move, it is still the move from b1 too.
    expect(
      matchTypedMove('B1c3', [
        { uci: 'e1c3', san: 'B1c3' },
        { uci: 'e5c3', san: 'B5c3' },
        { uci: 'b1c3', san: 'Nc3' },
      ])
    ).toEqual({ kind: 'ambiguous' })
    // A bishop's capture in capitals is the bishop's, however many can make it.
    const twoBishops: NotatedMove[] = [
      { uci: 'b4c3', san: 'Bbxc3' },
      { uci: 'd2c3', san: 'Bdxc3' },
    ]
    expect(matchTypedMove('BXc3', twoBishops)).toEqual({ kind: 'ambiguous' })
    expect(matchTypedMove('BDXC3', twoBishops)).toEqual(played('d2c3'))
    // A capture mark makes it the bishop's alone.
    expect(matchTypedMove('B2xc3', PAWN_OR_BISHOP)).toEqual(played('d2c3'))
    expect(matchTypedMove('B2xc3', [{ uci: 'd2c3', san: 'Bxc3' }])).toEqual(
      played('d2c3')
    )
  })

  it('tells a pawn capture from a bishop move by the case of its first letter', () => {
    expect(matchTypedMove('bxc3', PAWN_OR_BISHOP)).toEqual(played('b2c3'))
    expect(matchTypedMove('Bxc3', PAWN_OR_BISHOP)).toEqual(played('d2c3'))
    expect(matchTypedMove('BXC3', PAWN_OR_BISHOP)).toEqual(played('d2c3'))
    expect(matchTypedMove('bXC3', PAWN_OR_BISHOP)).toEqual(played('b2c3'))
  })

  it('never lets letter case turn a bishop move into a pawn capture, or back', () => {
    const pawnOnly = PAWN_OR_BISHOP.filter(move => move.uci === 'b2c3')
    const bishopOnly = PAWN_OR_BISHOP.filter(move => move.uci === 'd2c3')

    for (const typed of ['Bxc3', 'BxC3', 'BXC3']) {
      expect(matchTypedMove(typed, pawnOnly)).toEqual({ kind: 'notLegal' })
    }
    for (const typed of ['bxc3', 'bxC3', 'b2xc3', 'b2c3']) {
      expect(matchTypedMove(typed, bishopOnly)).toEqual({ kind: 'notLegal' })
    }
    // With both listed, the pawn's capture written in long form is not
    // taken for the bishop's.
    expect(matchTypedMove('b2xc3', PAWN_OR_BISHOP)).toEqual({
      kind: 'notLegal',
    })
    // A small b before a file is not the b-file, so it may be the bishop.
    expect(matchTypedMove('bc4', [{ uci: 'f1c4', san: 'Bc4' }])).toEqual(
      played('f1c4')
    )
  })

  it('accepts a piece move written with more of its starting square than it needs', () => {
    expect(matchTypedMove('Nbc3', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('Nb1c3', MIDDLEGAME)).toEqual(played('b1c3'))
    expect(matchTypedMove('Nf3d2', MIDDLEGAME)).toEqual(played('f3d2'))
    expect(matchTypedMove('Bf1b5+', MIDDLEGAME)).toEqual(played('f1b5'))
    expect(matchTypedMove('nb1c3', MIDDLEGAME)).toEqual(played('b1c3'))
    // A starting square no such piece stands on is no listed move.
    expect(matchTypedMove('Ngc3', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
    expect(matchTypedMove('Nb1xc3', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
  })

  it('calls a move ambiguous when it leaves out the square that tells two pieces apart', () => {
    expect(matchTypedMove('Nd2', MIDDLEGAME)).toEqual({ kind: 'ambiguous' })
    expect(matchTypedMove('nd2', MIDDLEGAME)).toEqual({ kind: 'ambiguous' })
  })

  it('calls a move written as a move but not listed not legal', () => {
    expect(matchTypedMove('e5', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
    expect(matchTypedMove('Qd8', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
    expect(matchTypedMove('e2e4', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
    expect(matchTypedMove('O-O', MIDDLEGAME)).toEqual({ kind: 'notLegal' })
    // A promotion needs its piece.
    expect(matchTypedMove('e8', PROMOTION)).toEqual({ kind: 'notLegal' })
    expect(matchTypedMove('e7e8', PROMOTION)).toEqual({ kind: 'notLegal' })
  })

  it('calls anything else not a move', () => {
    for (const typed of [
      '',
      '   ',
      'hello',
      'Ke9',
      'Nf',
      'e4 e5',
      'Px4',
      'Ne8=Q',
      'e2xd3',
    ]) {
      expect(matchTypedMove(typed, MIDDLEGAME)).toEqual({ kind: 'notAMove' })
    }
  })

  it('finds nothing in a game that is over, whose list is empty', () => {
    expect(matchTypedMove('e4', [])).toEqual({ kind: 'notLegal' })
  })
})
