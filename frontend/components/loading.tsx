'use client'

import { useLayoutEffect, useState } from 'react'

import { cn } from '@/lib/utils'

// How long a load runs before "Loading…" shows. A load that finishes sooner
// shows nothing first, so a fast page does not flash the word.
export const LOADING_DELAY_MS = 300

// When the wait of a "Loading…" that has just left the page began, for one
// that takes its place in the same render.
let handedOn: number | undefined

// "Loading…", in the style of the game screen's "Thinking…", shown once its
// load has run for LOADING_DELAY_MS. A screen renders it for as long as a
// load runs and removes it when the load ends; each new load, such as
// "Try again", renders it afresh and so waits again.
//
// One load can follow another in the same render, as when a page that waits
// for the session check then waits for its own data, and the second
// "Loading…" replaces the first. The second then counts its wait from when
// the first's began, so the word does not go and come back, and a page that
// is slow only in total still shows it. The hand-on lasts only until the
// render's code has finished (a microtask), so a later load waits afresh.
export function Loading({ className }: { className?: string }) {
  const [shown, setShown] = useState(false)
  // A layout effect, so a hand-on that is already past the delay shows the
  // word before the browser paints, with no blank frame.
  useLayoutEffect(() => {
    const since = handedOn ?? Date.now()
    handedOn = undefined
    const remaining = since + LOADING_DELAY_MS - Date.now()
    // Set here rather than from the timer, which would leave one frame
    // without the word between the two.
    // eslint-disable-next-line react-hooks/set-state-in-effect -- before paint, on purpose
    if (remaining <= 0) setShown(true)
    const timer = setTimeout(() => setShown(true), Math.max(remaining, 0))
    return () => {
      clearTimeout(timer)
      handedOn = since
      queueMicrotask(() => {
        if (handedOn === since) handedOn = undefined
      })
    }
  }, [])
  if (!shown) return null
  return (
    <p className={cn('text-body-s text-muted-foreground', className)}>
      Loading…
    </p>
  )
}
