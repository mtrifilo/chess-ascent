'use client'

import { useEffect, useState } from 'react'

import { cn } from '@/lib/utils'

// How long a load runs before "Loading…" shows. A load that finishes sooner
// shows nothing first, so a fast page does not flash the word.
export const LOADING_DELAY_MS = 300

// "Loading…", in the style of the game screen's "Thinking…", shown once it
// has been on the page for LOADING_DELAY_MS. A screen renders it for as long
// as a load runs and removes it when the load ends; each new load, such as
// "Try again", renders it afresh and so waits again.
export function Loading({ className }: { className?: string }) {
  const [shown, setShown] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setShown(true), LOADING_DELAY_MS)
    return () => clearTimeout(timer)
  }, [])
  if (!shown) return null
  return (
    <p className={cn('text-body-s text-muted-foreground', className)}>
      Loading…
    </p>
  )
}
