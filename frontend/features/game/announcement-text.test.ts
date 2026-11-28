import { describe, expect, it } from 'vitest'

import {
  moveAnnouncement,
  resultAnnouncement,
  thinkingAnnouncement,
} from './announcement-text'
import { computerGame, game } from './test-games'

describe('moveAnnouncement', () => {
  it('names the side, the piece and the square it moves to', () => {
    expect(moveAnnouncement('Nf3', 'white')).toBe('White: knight to f3.')
    expect(moveAnnouncement('e4', 'white')).toBe('White: pawn to e4.')
    expect(moveAnnouncement('Bc4', 'white')).toBe('White: bishop to c4.')
    expect(moveAnnouncement('Rd8', 'black')).toBe('Black: rook to d8.')
    expect(moveAnnouncement('Qh4', 'black')).toBe('Black: queen to h4.')
    expect(moveAnnouncement('Ke7', 'black')).toBe('Black: king to e7.')
  })

  it('says "takes on" for a capture, by any piece', () => {
    expect(moveAnnouncement('exd5', 'black')).toBe('Black: pawn takes on d5.')
    expect(moveAnnouncement('Nxe5', 'white')).toBe('White: knight takes on e5.')
    expect(moveAnnouncement('Bxf7', 'white')).toBe('White: bishop takes on f7.')
    expect(moveAnnouncement('Rxa2', 'black')).toBe('Black: rook takes on a2.')
    expect(moveAnnouncement('Qxg8', 'white')).toBe('White: queen takes on g8.')
    expect(moveAnnouncement('Kxf7', 'black')).toBe('Black: king takes on f7.')
  })

  it('leaves out the square or file that tells two pieces apart', () => {
    expect(moveAnnouncement('Nbd2', 'white')).toBe('White: knight to d2.')
    expect(moveAnnouncement('R1a3', 'white')).toBe('White: rook to a3.')
    expect(moveAnnouncement('Qa1xb2', 'black')).toBe(
      'Black: queen takes on b2.'
    )
  })

  it('says which side castles, and on which side of the board', () => {
    expect(moveAnnouncement('O-O', 'white')).toBe('White castles kingside.')
    expect(moveAnnouncement('O-O-O', 'black')).toBe('Black castles queenside.')
  })

  it('names the piece a pawn promotes to, each of the four', () => {
    expect(moveAnnouncement('e8=Q', 'white')).toBe(
      'White: pawn to e8, promotes to queen.'
    )
    expect(moveAnnouncement('e8=R', 'white')).toBe(
      'White: pawn to e8, promotes to rook.'
    )
    expect(moveAnnouncement('b1=B', 'black')).toBe(
      'Black: pawn to b1, promotes to bishop.'
    )
    expect(moveAnnouncement('bxa1=N', 'black')).toBe(
      'Black: pawn takes on a1, promotes to knight.'
    )
  })

  it('adds "Check." to a move that gives check, castling and promotion included', () => {
    expect(moveAnnouncement('Bb5+', 'white')).toBe(
      'White: bishop to b5. Check.'
    )
    expect(moveAnnouncement('O-O+', 'white')).toBe(
      'White castles kingside. Check.'
    )
    expect(moveAnnouncement('e8=N+', 'white')).toBe(
      'White: pawn to e8, promotes to knight. Check.'
    )
  })

  it('adds nothing to a move that mates, as the result follows it', () => {
    expect(moveAnnouncement('Qxf7#', 'white')).toBe('White: queen takes on f7.')
    expect(moveAnnouncement('O-O-O#', 'black')).toBe('Black castles queenside.')
  })
})

describe('thinkingAnnouncement', () => {
  it('names the computer by its strength', () => {
    expect(thinkingAnnouncement(computerGame(), 'black')).toBe(
      'Maia 800 is thinking.'
    )
    expect(
      thinkingAnnouncement(
        computerGame({
          playerSide: 'black',
          opponent: { kind: 'computer', strength: 1400 },
        }),
        'white'
      )
    ).toBe('Maia 1400 is thinking.')
  })
})

describe('resultAnnouncement', () => {
  const over = (overrides: Parameters<typeof computerGame>[0]) =>
    resultAnnouncement(computerGame({ status: 'finished', ...overrides }))

  it('reads the result panel: the heading, then the reason', () => {
    expect(over({ result: 'whiteWins', endReason: 'checkmate' })).toBe(
      'You won. Checkmate.'
    )
    expect(over({ result: 'blackWins', endReason: 'resignation' })).toBe(
      'Maia 800 won. You resigned.'
    )
    expect(over({ result: 'draw', endReason: 'stalemate' })).toBe(
      'Draw. Stalemate.'
    )
    expect(over({ result: 'draw', endReason: 'threefoldRepetition' })).toBe(
      'Draw. Threefold repetition.'
    )
    expect(over({ result: 'draw', endReason: 'fiftyMoveRule' })).toBe(
      'Draw. Fifty-move rule.'
    )
    expect(over({ result: 'draw', endReason: 'deadPosition' })).toBe(
      'Draw. Neither side can checkmate.'
    )
  })

  it('has nothing to say while the game is being played', () => {
    expect(resultAnnouncement(game())).toBeUndefined()
  })
})
