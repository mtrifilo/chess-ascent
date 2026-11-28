'use client'

import { colors } from '@lichess-org/chessground/types'
import { useRouter } from 'next/navigation'
import { useId, useLayoutEffect, useRef, useState, useTransition } from 'react'

import type { Side } from '@/components/chess-board/chess-board'
import { FailureAlert } from '@/components/failure-alert'
import { PageHeading } from '@/components/layout/page-heading'
import { Button, buttonVariants } from '@/components/ui/button'
import { failureMessage } from '@/lib/failure-messages'
import { cn } from '@/lib/utils'

import { useCreateGame } from './game-api'
import {
  DEFAULT_OPPONENT_STRENGTH,
  OPPONENT_STRENGTHS,
  sideLabel,
  type OpponentStrength,
} from './game-state'

// The choices for a game against the computer, and "Start game", which
// creates the game and opens it: a card from `md` up, and the bare form on
// phones, as drawn.
//
// "Start game" and the choices stay disabled from the press until the new
// game's page has replaced this one, so a second press cannot start a
// second game, nor can the choices change from those sent: the
// navigation runs as a transition, which is pending until it commits. Should
// the API not answer with a game, the form stays as it was, choices
// included, and says why under its heading; "Start game" tries again.
export function NewGameForm() {
  const router = useRouter()
  const createGame = useCreateGame()
  const [opening, startOpening] = useTransition()
  const [playerSide, setPlayerSide] = useState<Side>('white')
  const [strength, setStrength] = useState<OpponentStrength>(
    DEFAULT_OPPONENT_STRENGTH
  )
  const strengthHintId = useId()
  const starting = createGame.isPending || opening
  const failure = failureMessage('new-game', createGame.error)
  // Next.js keeps this page, hidden, when the player leaves it and shows it
  // again as it was. A failure already shown when the page is hidden is
  // forgotten then, so it does not stand over the form on the player's
  // return. A game still being started is left alone: if it is answered
  // after the player comes back, the form shows it pending until then and
  // opens the game; if it is answered while the page is hidden, the game is
  // not opened (it is in My games) and the form is ready again, and a
  // failure answered then is shown on return, as it is what happened.
  const failed = useRef(false)
  useLayoutEffect(() => {
    failed.current = createGame.isError
  })
  const { reset } = createGame
  useLayoutEffect(
    () => () => {
      if (failed.current) reset()
    },
    [reset]
  )

  function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault()
    // The new attempt replaces the last failure at once, so hiding the page
    // before React renders it pending does not reset the attempt.
    failed.current = false
    createGame.mutate(
      { playerSide, strength },
      {
        onSuccess: game => startOpening(() => router.push(`/games/${game.id}`)),
      }
    )
  }

  return (
    <form
      onSubmit={onSubmit}
      className="mx-auto flex flex-col gap-6 md:w-120 md:rounded-md md:border md:bg-card md:p-6"
    >
      <PageHeading className="text-display-s">New game</PageHeading>
      {failure && <FailureAlert message={failure} />}
      <Choices
        legend="Play as"
        options={colors}
        label={sideLabel}
        value={playerSide}
        onChange={setPlayerSide}
        disabled={starting}
        className="grid-cols-2"
      />
      <div className="flex flex-col gap-2">
        <Choices
          legend="Opponent strength"
          options={OPPONENT_STRENGTHS}
          label={String}
          value={strength}
          onChange={setStrength}
          describedBy={strengthHintId}
          disabled={starting}
          className="grid-cols-3 md:grid-cols-5"
        />
        <p id={strengthHintId} className="text-body-s text-muted-foreground">
          Higher numbers are stronger opponents.
        </p>
      </div>
      <Button
        type="submit"
        disabled={starting}
        className="h-12.75 w-full md:h-8 md:w-auto md:self-start md:px-2"
      >
        Start game
      </Button>
    </form>
  )
}

// One choice among a few options, drawn as a row of buttons with the chosen
// one filled. Each option is a native radio button, hidden, inside the label
// that draws it, so the group is one stop for the Tab key, the arrow keys
// move the choice, and a screen reader announces a radio group under its
// legend.
function Choices<Option extends string | number>({
  legend,
  options,
  label,
  value,
  onChange,
  describedBy,
  disabled,
  className,
}: {
  legend: string
  options: readonly Option[]
  label: (option: Option) => string
  value: Option
  onChange: (option: Option) => void
  describedBy?: string
  disabled: boolean
  className: string
}) {
  const name = useId()
  return (
    <fieldset aria-describedby={describedBy} disabled={disabled}>
      <legend className="mb-2 text-sm font-medium">{legend}</legend>
      <div className={cn('grid gap-2', className)}>
        {options.map(option => {
          const chosen = option === value
          return (
            <label
              key={option}
              className={cn(
                buttonVariants({ variant: chosen ? 'default' : 'outline' }),
                // In light mode the outline is drawn without a fill, so the
                // card shows through.
                !chosen && 'bg-transparent',
                // The focus ring stands 2px clear of the option, as on a
                // filled button (components/ui/button.tsx), since the
                // chosen option is filled.
                'h-12.75 cursor-pointer has-focus-visible:outline-solid has-focus-visible:outline-[3px] has-focus-visible:outline-offset-2 has-focus-visible:outline-ring md:h-8'
              )}
            >
              <input
                type="radio"
                name={name}
                value={option}
                checked={chosen}
                onChange={() => onChange(option)}
                className="sr-only"
              />
              {label(option)}
            </label>
          )
        })}
      </div>
    </fieldset>
  )
}
