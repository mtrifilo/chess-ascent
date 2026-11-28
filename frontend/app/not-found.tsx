import { FailureAlert, STAND_IN_WIDTH_CLASS } from '@/components/failure-alert'
import { NOT_FOUND_MESSAGE } from '@/lib/failure-messages'
import { cn } from '@/lib/utils'

// The page for an address the app does not have, and for a game the player
// does not have, which game-screen.tsx sends here with notFound(): the two
// look the same, so the page does not tell whether a game exists. It shows
// inside the app shell, from the root layout.
export default function NotFound() {
  return (
    <FailureAlert
      message={NOT_FOUND_MESSAGE}
      actionHref="/play"
      className={cn(STAND_IN_WIDTH_CLASS, 'mx-auto')}
    />
  )
}
