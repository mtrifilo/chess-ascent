import type { Game } from './game-state'

// Games as the API answers them, for tests. Imported only by tests.

export const GAME_ID = '3f2b1c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d'

export const START_FEN =
  'rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1'

// A move as the API lists it. The position after it is left empty unless
// given: the game screen never reads it, and the tests of what the replay
// shows use a game the API played (features/replay/test-replay-game.ts).
export function move(
  halfMoveNumber: number,
  uci: string,
  san: string,
  fen = ''
) {
  return { halfMoveNumber, uci, san, fen }
}

// A both-sides game at the starting position, with some of White's legal
// moves; `overrides` replaces any field.
export function game(overrides: Partial<Game> = {}): Game {
  return {
    id: GAME_ID,
    playerSide: 'white',
    opponent: { kind: 'none', strength: null },
    fen: START_FEN,
    sideToMove: 'white',
    status: 'ongoing',
    result: null,
    endReason: null,
    moves: [],
    legalMoves: { e2: ['e3', 'e4'], g1: ['f3', 'h3'] },
    promotions: [],
    legalMovesWithNotation: [
      { uci: 'e2e3', san: 'e3' },
      { uci: 'e2e4', san: 'e4' },
      { uci: 'g1f3', san: 'Nf3' },
      { uci: 'g1h3', san: 'Nh3' },
    ],
    hintCount: 0,
    lastActivityAt: '2026-11-25T18:30:00+00:00',
    // A game given other legal moves has no notation for them unless it is
    // given too, rather than the starting position's.
    ...(overrides.legalMoves && { legalMovesWithNotation: [] }),
    ...overrides,
  }
}

// The game after 1. e4, Black to move.
export const AFTER_E4 = game({
  fen: 'rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1',
  sideToMove: 'black',
  moves: [move(1, 'e2e4', 'e4')],
  legalMoves: { e7: ['e6', 'e5'] },
  legalMovesWithNotation: [
    { uci: 'e7e5', san: 'e5' },
    { uci: 'e7e6', san: 'e6' },
  ],
})

// The game after 1. e4 e5, White to move: two moves on from the start, as
// after one request that played a move and an opponent's reply, or after
// another tab played twice.
export const AFTER_E4_E5 = game({
  fen: 'rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2',
  moves: [move(1, 'e2e4', 'e4'), move(2, 'e7e5', 'e5')],
  legalMoves: { g1: ['f3', 'h3', 'e2'] },
  legalMovesWithNotation: [
    { uci: 'g1e2', san: 'Ne2' },
    { uci: 'g1f3', san: 'Nf3' },
    { uci: 'g1h3', san: 'Nh3' },
  ],
})

// White's pawn on e7 can promote on e8, as in the designs.
export const PROMOTION_GAME = game({
  fen: '8/4P1k1/8/8/8/8/8/4K3 w - - 0 1',
  legalMoves: { e7: ['e8'], e1: ['d1', 'd2', 'e2', 'f2', 'f1'] },
  promotions: [
    { from: 'e7', to: 'e8', pieces: ['queen', 'rook', 'bishop', 'knight'] },
  ],
  legalMovesWithNotation: [
    { uci: 'e1d1', san: 'Kd1' },
    { uci: 'e1d2', san: 'Kd2' },
    { uci: 'e1e2', san: 'Ke2' },
    { uci: 'e1f1', san: 'Kf1' },
    { uci: 'e1f2', san: 'Kf2' },
    { uci: 'e7e8b', san: 'e8=B' },
    { uci: 'e7e8n', san: 'e8=N+' },
    { uci: 'e7e8q', san: 'e8=Q' },
    { uci: 'e7e8r', san: 'e8=R' },
  ],
})

// The computer opponent at strength 800, to spread over any game above.
export const MAIA_800: Game['opponent'] = { kind: 'computer', strength: 800 }

// A game against the computer at strength 800, the player as White, at the
// starting position; `overrides` replaces any field.
export function computerGame(overrides: Partial<Game> = {}): Game {
  return game({ opponent: MAIA_800, ...overrides })
}

// The answer to 1. e4 in a game against the computer: the player's move and
// the computer's reply, 1... e5.
export const COMPUTER_REPLIED_E5: Game = { ...AFTER_E4_E5, opponent: MAIA_800 }

// Fool's mate: Black has mated White.
export const FOOLS_MATE = game({
  fen: 'rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3',
  sideToMove: 'white',
  status: 'finished',
  result: 'blackWins',
  endReason: 'checkmate',
  moves: [
    move(1, 'f2f3', 'f3'),
    move(2, 'e7e5', 'e5'),
    move(3, 'g2g4', 'g4'),
    move(4, 'd8h4', 'Qh4#'),
  ],
  legalMoves: {},
  legalMovesWithNotation: [],
})
