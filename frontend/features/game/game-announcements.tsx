'use client'

import { opposite } from '@lichess-org/chessground/util'
import { useEffect, useState } from 'react'

import type { Side } from '@/components/chess-board/chess-board'

import {
  moveAnnouncement,
  resultAnnouncement,
  thinkingAnnouncement,
} from './announcement-text'
import { playsComputer, type Game } from './game-state'

type Move = Game['moves'][number]

// One announcement: its text, and a number of its own, so that the same
// words said twice are put into the region twice.
type Announcement = { id: number; text: string }

// What has been told so far: how many of the shown moves, whether the game
// was over, the latest hint line with the position it was for, the player's
// own move when it was told as it was sent, and the latest announcement.
type Told = {
  moves: number
  finished: boolean
  hint: { fen: string; text: string } | undefined
  ownMove: { halfMoveNumber: number; uci: string } | undefined
  latest: Announcement | undefined
}

// What the game screen tells a screen reader, through one polite live
// region (AnnouncementRegion), each time something happens: every move by
// either side, with check, the computer starting to think, the result, and
// the hint line when it changes. Each is told once: a hint line hidden and
// shown again in the same position, as the resign confirmation does, is not
// told again. A game that opens has nothing told about its moves so far,
// which the screen itself shows, except one that opens on the computer's
// first move alone, as a new game as Black does: that move is told, as the
// player has heard of no other.
//
// The player's move is told the moment it is sent, from the notation the
// API listed for it, together with the computer starting to think, as the
// board shows the move and the screen the thinking at once; a move that
// mates, which the notation marks, has no thinking after it. A move that
// ends the game in a draw carries no such mark, so it is followed by the
// thinking, as the screen shows it, until the API's answer gives the
// result. When the API then answers, that move is not told again. Every
// other move is told when the screen shows it, with the result when it
// ends the game.
export function useGameAnnouncements({
  game,
  shownMoves,
  finished,
  hint,
}: {
  game: Game
  shownMoves: readonly Move[]
  finished: boolean
  hint: string | undefined
}) {
  const [told, setTold] = useState<Told>({
    moves: shownMoves.length,
    finished,
    hint: undefined,
    ownMove: undefined,
    latest: undefined,
  })

  // Told just after the region is in the page, as a region does not read
  // out what it holds when it first appears, and then forgotten: Next.js
  // keeps a page the player leaves and runs its effects again when it shows
  // it again, which must not tell the move a second time.
  const [firstMove, setFirstMove] = useState(() =>
    playsComputer(game) &&
    game.playerSide === 'black' &&
    shownMoves.length === 1
      ? moveAnnouncement(shownMoves[0].san, 'white')
      : undefined
  )
  useEffect(() => {
    if (!firstMove) return
    const later = setTimeout(() => {
      setFirstMove(undefined)
      setTold(current => announce(current, [firstMove]))
    })
    return () => clearTimeout(later)
  }, [firstMove])

  // Worked out while rendering, so the announcement is in the same commit
  // as what it describes.
  const newHint =
    hint !== undefined &&
    (hint !== told.hint?.text || game.fen !== told.hint.fen)
  if (
    shownMoves.length !== told.moves ||
    finished !== told.finished ||
    newHint
  ) {
    const parts: string[] = []
    let { ownMove } = told
    for (const move of shownMoves.slice(told.moves)) {
      if (
        ownMove?.halfMoveNumber === move.halfMoveNumber &&
        ownMove.uci === move.uci
      ) {
        ownMove = undefined
        continue
      }
      parts.push(moveAnnouncement(move.san, sideOf(move)))
    }
    const result = finished && !told.finished && resultAnnouncement(game)
    if (result) parts.push(result)
    if (newHint) parts.push(hint)
    setTold(
      announce(
        {
          ...told,
          moves: shownMoves.length,
          finished,
          hint: newHint ? { fen: game.fen, text: hint } : told.hint,
          ownMove,
        },
        parts
      )
    )
  }

  return {
    latest: told.latest,
    // The player's move, `uci`, as it is sent as half-move
    // `halfMoveNumber`, and, against the computer, its thinking.
    moveSent(uci: string, halfMoveNumber: number) {
      const san = game.legalMovesWithNotation.find(
        move => move.uci === uci
      )?.san
      const parts: string[] = []
      if (san) parts.push(moveAnnouncement(san, game.sideToMove))
      if (playsComputer(game) && !san?.endsWith('#')) {
        parts.push(thinkingAnnouncement(game, opposite(game.sideToMove)))
      }
      setTold(current =>
        announce(
          {
            ...current,
            ownMove: san ? { halfMoveNumber, uci } : current.ownMove,
          },
          parts
        )
      )
    },
    // Anything else the screen says, such as why a typed move was not sent.
    say(text: string) {
      setTold(current => announce(current, [text]))
    },
  }
}

// `current` with `parts` as its latest announcement, said together; with
// nothing to say, `current` as it was.
function announce(current: Told, parts: string[]): Told {
  return parts.length === 0
    ? current
    : {
        ...current,
        latest: { id: (current.latest?.id ?? 0) + 1, text: parts.join(' ') },
      }
}

// The side that made `move`. Every game starts from the standard starting
// position, so White makes the odd-numbered half-moves.
function sideOf(move: Move): Side {
  return move.halfMoveNumber % 2 === 1 ? 'white' : 'black'
}

// The region a screen reader reads each announcement from, unseen. It is in
// the page from the start, as a live region must be before its content
// changes; each announcement replaces the one before.
export function AnnouncementRegion({
  latest,
}: {
  latest: Announcement | undefined
}) {
  return (
    <div role="status" className="sr-only">
      {latest && <p key={latest.id}>{latest.text}</p>}
    </div>
  )
}
