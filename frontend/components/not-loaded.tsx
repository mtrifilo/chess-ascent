'use client'

import { FailureAlert, STAND_IN_WIDTH_CLASS } from '@/components/failure-alert'
import { Loading } from '@/components/loading'
import { failureMessage, type FailurePlace } from '@/lib/failure-messages'
import { cn } from '@/lib/utils'

// What a screen shows in place of something it has not loaded: "Loading…"
// while a read runs (after LOADING_DELAY_MS), and once a read has failed,
// the failure's message for `place`, whose "Try again" calls `onTryAgain`.
// Asking again runs a read, so "Loading…" comes back by the same rule.
//
// `error` is the last read's failure, and `reading` whether a read runs now.
// TanStack Query clears the error of a query with no data when it reads it
// again, but where one message stands for several reads (My games' two
// lists), one can have failed while another still runs: the message waits
// until none does.
// `className` places the column both stand in, such as `mx-auto` to centre
// it on the page.
export function NotLoaded({
  place,
  error,
  reading,
  onTryAgain,
  className,
}: {
  place: FailurePlace
  error: unknown
  reading: boolean
  onTryAgain: () => void
  className?: string
}) {
  const columnClass = cn(STAND_IN_WIDTH_CLASS, className)
  if (reading || !error) {
    return (
      <div className={columnClass}>
        <Loading />
      </div>
    )
  }
  const message = failureMessage(place, error)
  if (!message) return null
  return (
    <div className={columnClass}>
      <FailureAlert message={message} onAction={onTryAgain} />
    </div>
  )
}
