'use client'

import { FailureAlert, STAND_IN_WIDTH_CLASS } from '@/components/failure-alert'
import { PAGE_ERROR_MESSAGE } from '@/lib/failure-messages'
import { reloadPage } from '@/lib/page-load'
import { cn } from '@/lib/utils'

// What shows in place of a page that fails while it renders. Next.js puts
// it inside the root layout, so the app shell around it still works, and
// passes on the errors it uses to show the not-found page or to redirect
// rather than showing this for them. Next.js reports the error to the
// console itself. "Reload" loads the whole page again, as the message says,
// rather than rendering the failed part again.
export default function PageError() {
  return (
    <FailureAlert
      message={PAGE_ERROR_MESSAGE}
      onAction={reloadPage}
      className={cn(STAND_IN_WIDTH_CLASS, 'mx-auto')}
    />
  )
}
