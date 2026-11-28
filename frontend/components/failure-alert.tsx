import { CircleAlertIcon } from 'lucide-react'
import Link from 'next/link'

import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import type { FailureMessage } from '@/lib/failure-messages'
import { cn } from '@/lib/utils'

// One error state, as the approved Alert draws it: the title, one line, and
// the message's action as a button under the line, large on phones and
// medium from `md` up. The text is set on 20px lines, as drawn. The title
// wraps rather than being cut short, so every word of it shows even in a
// narrow place such as the account menu.
//
// The action either runs `onAction` or, given `actionHref`, goes to that
// address; a caller showing a message that has an action must give one of
// the two. Without an action the alert has no button: the control that
// tries again is already on the screen.
//
// The alert role makes a screen reader announce the alert when it appears.
// With `announced` false it has no role, for a place whose role allows no
// alert inside it, such as a menu; the caller then announces the message
// itself, outside that place (FailureAnnouncement).
export function FailureAlert({
  message,
  onAction,
  actionHref,
  announced = true,
  className,
}: {
  message: FailureMessage
  onAction?: () => void
  actionHref?: string
  announced?: boolean
  className?: string
}) {
  return (
    <Alert
      variant="destructive"
      role={announced ? 'alert' : undefined}
      className={cn('gap-y-2', className)}
    >
      <CircleAlertIcon aria-hidden />
      <AlertTitle className="line-clamp-none tracking-normal">
        {message.title}
      </AlertTitle>
      <AlertDescription className="gap-2 [&_p]:leading-5">
        <p>{message.line}</p>
        {message.action && (
          <Button
            asChild={actionHref !== undefined}
            variant="outline"
            className="h-12.75 px-4 text-foreground md:h-8 md:px-2"
            onClick={onAction}
          >
            {actionHref !== undefined ? (
              <Link href={actionHref}>{message.action}</Link>
            ) : (
              message.action
            )}
          </Button>
        )}
      </AlertDescription>
    </Alert>
  )
}

// A failure's title and line, unseen, for a screen reader to announce where
// its FailureAlert is drawn without its role. Each `id` is one failure: the
// same words failing again are announced again.
export function FailureAnnouncement({
  message,
  id,
}: {
  message: FailureMessage
  id: number
}) {
  return (
    <div key={id} role="alert" className="sr-only">
      {message.title}. {message.line}
    </div>
  )
}

// The width of an alert that stands in for a page or a list: no wider than
// the widest card the designs draw (New game's, 480px from `md` up).
export const STAND_IN_WIDTH_CLASS = 'w-full md:max-w-120'
