'use client'

import { useEffect, useId, useRef, useState } from 'react'

import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

import { TEXT_CONTROL_CLASS } from './controls'
import { matchTypedMove, type NotatedMove, type TypedMove } from './typed-move'

type Refusal = Exclude<TypedMove, { kind: 'move' }>['kind']

export const REFUSAL_TEXT: Record<Refusal, string> = {
  notAMove: 'That is not a move. Try e4, Nf3 or e2e4.',
  notLegal: 'That move is not legal here.',
  ambiguous:
    'More than one piece can make that move. Add the square it starts on, as in e2e4.',
}

// The field in which a move is typed, in standard notation or in UCI form,
// as an alternative to the board. Enter or "Play move" plays a move that
// fits exactly one of `moves`, the legal moves the API sent; anything else
// is not sent, and the field says why, under it and through `onRefused`,
// which the screen reads out.
//
// The screen hides the field while a move is on its way, so it is mounted
// again for the next move, empty. With `takeFocus`, it takes focus as it
// mounts, so that a game can be played from the keyboard without leaving the
// field, unless focus has meanwhile gone to another control.
//
// It is one row of input and button under the label, with the help text
// under them. On phones both are 51px tall, and the input's text is 16px,
// so the browser does not zoom in on it.
export function MoveField({
  moves,
  takeFocus,
  onPlay,
  onRefused,
}: {
  moves: readonly NotatedMove[]
  takeFocus: boolean
  onPlay: (uci: string) => void
  onRefused: (text: string) => void
}) {
  const inputId = useId()
  const helpId = useId()
  const refusalId = useId()
  const input = useRef<HTMLInputElement>(null)
  const [text, setText] = useState('')
  const [refusal, setRefusal] = useState<Refusal>()
  // Read as the field mounts only: it never takes focus back while it shows.
  const [focusOnMount] = useState(takeFocus)

  useEffect(() => {
    const focused = document.activeElement
    if (focusOnMount && (focused === null || focused === document.body)) {
      input.current?.focus()
    }
  }, [focusOnMount])

  function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const typed = matchTypedMove(text, moves)
    if (typed.kind === 'move') {
      setText('')
      setRefusal(undefined)
      onPlay(typed.uci)
      return
    }
    setRefusal(typed.kind)
    onRefused(REFUSAL_TEXT[typed.kind])
  }

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-1.5">
      <Label htmlFor={inputId} className="leading-5">
        Type a move
      </Label>
      <div className="flex gap-2">
        <Input
          ref={input}
          id={inputId}
          value={text}
          onChange={event => {
            setText(event.target.value)
            setRefusal(undefined)
          }}
          aria-invalid={refusal !== undefined || undefined}
          aria-describedby={refusal ? `${helpId} ${refusalId}` : helpId}
          autoComplete="off"
          autoCorrect="off"
          autoCapitalize="none"
          spellCheck={false}
          enterKeyHint="go"
          className="h-12.75 flex-1 px-2 md:h-8"
        />
        <Button type="submit" className={TEXT_CONTROL_CLASS}>
          Play move
        </Button>
      </div>
      <p id={helpId} className="text-body-s text-muted-foreground">
        For example e4, Nf3 or e2e4.
      </p>
      {refusal && (
        <p id={refusalId} className="text-body-s text-destructive">
          {REFUSAL_TEXT[refusal]}
        </p>
      )}
    </form>
  )
}
