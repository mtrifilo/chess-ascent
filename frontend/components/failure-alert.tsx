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
// address. Without an action the alert has no button: the control that
// tries again is already on the screen.
//
// The alert role makes a screen reader announce the alert when it appears.
export function FailureAlert({
  message,
  onAction,
  actionHref,
  className,
}: {
  message: FailureMessage
  onAction?: () => void
  actionHref?: string
  className?: string
}) {
  const actionClass = 'h-12.75 px-4 text-foreground md:h-8 md:px-2'
  return (
    <Alert variant="destructive" className={cn('gap-y-2', className)}>
      <CircleAlertIcon aria-hidden />
      <AlertTitle className="line-clamp-none tracking-normal">
        {message.title}
      </AlertTitle>
      <AlertDescription className="gap-2 [&_p]:leading-5">
        <p>{message.line}</p>
        {message.action &&
          (actionHref !== undefined ? (
            <Button asChild variant="outline" className={actionClass}>
              <Link href={actionHref}>{message.action}</Link>
            </Button>
          ) : (
            <Button
              variant="outline"
              className={actionClass}
              onClick={onAction}
            >
              {message.action}
            </Button>
          ))}
      </AlertDescription>
    </Alert>
  )
}

// The width of an alert that stands in for a page or a list: no wider than
// the widest card the designs draw (New game's, 480px from `md` up).
export const STAND_IN_WIDTH_CLASS = 'w-full md:max-w-120'
