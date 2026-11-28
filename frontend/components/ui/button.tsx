import * as React from 'react'
import { Slot } from '@radix-ui/react-slot'
import { cva, type VariantProps } from 'class-variance-authority'

import { cn } from '@/lib/utils'

// The focus ring of a filled button, whose fill is as dark as the ring or
// is the ring's own colour: an outline 2px clear of the button, so the
// surface behind it, whatever it is, shows between fill and ring. A ring
// drawn against the fill would read only as the button growing.
const FILLED_FOCUS =
  'focus-visible:ring-0 focus-visible:outline-solid focus-visible:outline-[3px] focus-visible:outline-offset-2 focus-visible:outline-ring'

// Button labels use Semi Bold to match the design-system Button. Schibsted Grotesk
// (the body font) ships a real 600, so `font-semibold` is genuine here.
const buttonVariants = cva(
  "inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-md text-sm font-semibold transition-all disabled:pointer-events-none disabled:opacity-50 [&_svg]:pointer-events-none [&_svg:not([class*='size-'])]:size-4 shrink-0 [&_svg]:shrink-0 outline-none focus-visible:border-ring focus-visible:ring-ring focus-visible:ring-[3px] aria-invalid:ring-destructive aria-invalid:border-destructive",
  {
    variants: {
      variant: {
        default: `bg-primary text-primary-foreground hover:bg-primary/90 ${FILLED_FOCUS}`,
        destructive:
          // Dark mode thins the fill to 60% over a near-black page, so the
          // label takes the light foreground there rather than the dark
          // destructive-foreground, which would sink into it.
          `bg-destructive text-destructive-foreground hover:bg-destructive/90 dark:bg-destructive/60 dark:text-foreground ${FILLED_FOCUS}`,
        outline:
          // Dark-mode hover darkens the background (dark:hover:bg-input/50),
          // where the light-mode hover text (near-black accent-foreground)
          // would be unreadable, so the dark hover text is the cream
          // foreground.
          'border bg-background hover:bg-accent hover:text-accent-foreground dark:bg-input/30 dark:border-input dark:hover:bg-input/50 dark:hover:text-foreground',
        secondary:
          'bg-secondary text-secondary-foreground hover:bg-secondary/80',
        success: 'bg-success text-success-foreground hover:bg-success/90',
        pending: 'bg-pending text-pending-foreground hover:bg-pending/90',
        ghost:
          'hover:bg-accent hover:text-accent-foreground dark:hover:bg-accent/50',
        link: 'text-link underline-offset-4 hover:underline',
      },
      size: {
        default: 'h-9 px-4 py-2 has-[>svg]:px-3',
        sm: 'h-8 rounded-md gap-1.5 px-3 has-[>svg]:px-2.5',
        lg: 'h-10 rounded-md px-6 has-[>svg]:px-4',
        icon: 'size-9',
        'icon-sm': 'size-8',
        'icon-lg': 'size-10',
      },
    },
    defaultVariants: {
      variant: 'default',
      size: 'default',
    },
  }
)

function Button({
  className,
  variant,
  size,
  asChild = false,
  ...props
}: React.ComponentProps<'button'> &
  VariantProps<typeof buttonVariants> & {
    asChild?: boolean
  }) {
  const Comp = asChild ? Slot : 'button'

  return (
    <Comp
      data-slot="button"
      className={cn(buttonVariants({ variant, size, className }))}
      {...props}
    />
  )
}

export { Button, buttonVariants }
